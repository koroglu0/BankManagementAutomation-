using System.Text.Json;
using System.Text.Json.Serialization;
using BankManagement.Entities;
using BankManagement.Entities.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace BankManagement.DataAccess.Context;

/// <summary>
/// O anda oturum açmış kullanıcının kimliğini veri erişim katmanına taşır
/// (otomatik denetim kaydı için). İş katmanı SessionContext üzerinden uygular.
/// </summary>
public interface ICurrentUserAccessor
{
    long? UserId { get; }
}

/// <summary>
/// EF Core veritabanı bağlamı. Şema veritabanında banka_schema.sql ile oluşturulur
/// (EF migration kullanılmaz); buradaki eşleme o şemayla birebir uyumludur.
/// </summary>
public class BankDbContext : DbContext
{
    public const string Schema = "bank";

    private static readonly JsonSerializerOptions AuditJsonOptions = new()
    {
        Converters = { new JsonStringEnumConverter() },
        WriteIndented = false
    };

    /// <summary>Denetim kaydına yazılmayacak hassas alanlar.</summary>
    private static readonly HashSet<string> SensitiveProperties = new(StringComparer.Ordinal)
    {
        nameof(User.PasswordHash)
    };

    /// <summary>
    /// Otomatik denetim kaydı tutulmayan tipler: zaten kendisi kayıt niteliğinde olanlar
    /// (işlem, hareket, denetim) veya çok sayıda satır üretenler (taksit, AI mesajı).
    /// </summary>
    private static readonly HashSet<Type> NotAuditedTypes = new()
    {
        typeof(AuditLog), typeof(Transaction), typeof(AccountMovement), typeof(LoanInstallment),
        typeof(LoanRiskAssessment), typeof(AiConversation), typeof(AiMessage)
    };

    /// <summary>
    /// Güncellemede denetime yazılmayan alanlar: bakiye yalnızca işlem katmanında değişir ve
    /// her değişiklik zaten account_movements tablosunda (balance_after ile) kayıtlıdır;
    /// giriş sayaçları ise Login / LoginFailed denetim kayıtlarıyla izlenir.
    /// </summary>
    private static readonly HashSet<string> LedgerManagedProperties = new(StringComparer.Ordinal)
    {
        nameof(Account.Balance), nameof(User.FailedLoginCount), nameof(User.LastLoginAt)
    };

    private readonly ICurrentUserAccessor? _currentUser;

    public BankDbContext(DbContextOptions<BankDbContext> options, ICurrentUserAccessor? currentUser = null)
        : base(options)
    {
        _currentUser = currentUser;
    }

    // ---------- Organizasyon ve güvenlik ----------
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<User> Users => Set<User>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    // ---------- Müşteri ----------
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<CustomerOverview> CustomerOverviews => Set<CustomerOverview>();

    // ---------- Hesap ve işlem ----------
    public DbSet<Currency> Currencies => Set<Currency>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Transaction> Transactions => Set<Transaction>();
    public DbSet<AccountMovement> AccountMovements => Set<AccountMovement>();
    public DbSet<Card> Cards => Set<Card>();

    // ---------- Kredi ----------
    public DbSet<LoanType> LoanTypes => Set<LoanType>();
    public DbSet<Loan> Loans => Set<Loan>();
    public DbSet<LoanInstallment> LoanInstallments => Set<LoanInstallment>();

    // ---------- Yapay zeka ----------
    public DbSet<LoanRiskAssessment> LoanRiskAssessments => Set<LoanRiskAssessment>();
    public DbSet<AiConversation> AiConversations => Set<AiConversation>();
    public DbSet<AiMessage> AiMessages => Set<AiMessage>();

    /// <summary>Npgsql + snake_case adlandırma ile seçenekleri yapılandırır.</summary>
    public static void ConfigureOptions(DbContextOptionsBuilder builder, string connectionString)
    {
        builder.UseNpgsql(connectionString)
               .UseSnakeCaseNamingConvention();
    }

    /// <summary>DI kullanmayan senaryolar (ör. küçük araçlar, testler) için kısayol.</summary>
    public static BankDbContext Create(string connectionString, ICurrentUserAccessor? currentUser = null)
    {
        var builder = new DbContextOptionsBuilder<BankDbContext>();
        ConfigureOptions(builder, connectionString);
        return new BankDbContext(builder.Options, currentUser);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BankDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyTimestamps();
        var pending = CollectAuditEntries();
        if (pending.Count == 0)
            return base.SaveChanges(acceptAllChangesOnSuccess);

        // Eklenen kayıtların Id'si ancak kaydedildikten sonra bilinir: önce veriyi, sonra
        // denetim satırlarını yazarız. Dış transaction yoksa ikisini tek transaction'da topluyoruz.
        using var ownTransaction = Database.CurrentTransaction is null ? Database.BeginTransaction() : null;
        var affected = base.SaveChanges(acceptAllChangesOnSuccess);
        WriteAuditLogs(pending);
        base.SaveChanges(acceptAllChangesOnSuccess);
        ownTransaction?.Commit();
        return affected;
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ApplyTimestamps();
        var pending = CollectAuditEntries();
        if (pending.Count == 0)
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);

        await using var ownTransaction = Database.CurrentTransaction is null
            ? await Database.BeginTransactionAsync(cancellationToken)
            : null;
        var affected = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        WriteAuditLogs(pending);
        await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        if (ownTransaction is not null)
            await ownTransaction.CommitAsync(cancellationToken);
        return affected;
    }

    /// <summary>CreatedAt / UpdatedAt alanlarını UTC olarak doldurur.</summary>
    private void ApplyTimestamps()
    {
        var now = DateTime.UtcNow;
        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            if (entry.State == EntityState.Added && entry.Entity.CreatedAt == default)
                entry.Entity.CreatedAt = now;

            if (entry.State == EntityState.Modified && entry.Entity is AuditableEntity auditable)
                auditable.UpdatedAt = now;
        }
    }

    private sealed record PendingAudit(EntityEntry Entry, AuditAction Action, string EntityName, string? EntityId, string? OldValues, string? NewValues);

    private List<PendingAudit> CollectAuditEntries()
    {
        var list = new List<PendingAudit>();
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.Entity is not BaseEntity || NotAuditedTypes.Contains(entry.Metadata.ClrType))
                continue;

            var entityName = entry.Metadata.ClrType.Name;
            switch (entry.State)
            {
                case EntityState.Added:
                    // Yeni değerler kayıttan sonra (üretilen alanlarla birlikte) alınır.
                    list.Add(new PendingAudit(entry, AuditAction.Create, entityName, null, null, null));
                    break;

                case EntityState.Modified:
                {
                    var changed = entry.Properties
                        .Where(p => p.IsModified && !p.Metadata.IsShadowProperty() && !SensitiveProperties.Contains(p.Metadata.Name)
                                    && !LedgerManagedProperties.Contains(p.Metadata.Name)
                                    && !Equals(p.OriginalValue, p.CurrentValue)
                                    && p.Metadata.Name != nameof(AuditableEntity.UpdatedAt))
                        .ToList();
                    if (changed.Count == 0) break;

                    var oldValues = changed.ToDictionary(p => p.Metadata.Name, p => p.OriginalValue);
                    var newValues = changed.ToDictionary(p => p.Metadata.Name, p => p.CurrentValue);
                    list.Add(new PendingAudit(entry, AuditAction.Update, entityName, KeyOf(entry), Serialize(oldValues), Serialize(newValues)));
                    break;
                }

                case EntityState.Deleted:
                    list.Add(new PendingAudit(entry, AuditAction.Delete, entityName, KeyOf(entry), Serialize(Snapshot(entry, original: true)), null));
                    break;
            }
        }
        return list;
    }

    private void WriteAuditLogs(List<PendingAudit> pending)
    {
        var userId = _currentUser?.UserId;
        var machine = Environment.MachineName;
        foreach (var p in pending)
        {
            AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = p.Action,
                EntityName = p.EntityName,
                EntityId = p.EntityId ?? KeyOf(p.Entry),
                OldValues = p.OldValues,
                NewValues = p.Action == AuditAction.Create ? Serialize(Snapshot(p.Entry, original: false)) : p.NewValues,
                MachineName = machine,
                CreatedAt = DateTime.UtcNow
            });
        }
    }

    private static string? KeyOf(EntityEntry entry) => (entry.Entity as BaseEntity)?.Id.ToString();

    private static Dictionary<string, object?> Snapshot(EntityEntry entry, bool original) =>
        entry.Properties
             .Where(p => !p.Metadata.IsShadowProperty() && !SensitiveProperties.Contains(p.Metadata.Name))
             .ToDictionary(p => p.Metadata.Name, p => original ? p.OriginalValue : p.CurrentValue);

    private static string Serialize(Dictionary<string, object?> values) => JsonSerializer.Serialize(values, AuditJsonOptions);
}
