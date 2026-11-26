using BankManagement.DataAccess.Context;
using BankManagement.DataAccess.Repositories;
using BankManagement.Entities;
using BankManagement.Entities.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace BankManagement.DataAccess;

/// <summary>
/// İş birimi: depoları tek bir DbContext etrafında toplar ve tek veritabanı
/// transaction'ı yönetir. Bir form / işlem kapsamı boyunca yaşaması önerilir.
/// </summary>
public interface IUnitOfWork : IDisposable
{
    ICustomerRepository Customers { get; }
    IAccountRepository Accounts { get; }
    ITransactionRepository Transactions { get; }
    ILoanRepository Loans { get; }
    IUserRepository Users { get; }

    IRepository<T> Repository<T>() where T : BaseEntity;

    /// <summary>Değişiklikleri kaydeder; veritabanı hatalarını BankException'a çevirir.</summary>
    int SaveChanges();

    /// <summary>Transaction başlatır. İç içe çağrılarda yalnızca en dıştaki gerçekten commit eder.</summary>
    void BeginTransaction();
    void Commit();
    void Rollback();
}

public sealed class UnitOfWork : IUnitOfWork
{
    private readonly BankDbContext _context;
    private readonly Dictionary<Type, object> _repositories = new();
    private IDbContextTransaction? _transaction;
    private int _transactionDepth;
    private bool _disposed;

    public UnitOfWork(BankDbContext context)
    {
        _context = context;
    }

    public ICustomerRepository Customers => GetOrCreate(() => new CustomerRepository(_context));
    public IAccountRepository Accounts => GetOrCreate(() => new AccountRepository(_context));
    public ITransactionRepository Transactions => GetOrCreate(() => new TransactionRepository(_context));
    public ILoanRepository Loans => GetOrCreate(() => new LoanRepository(_context));
    public IUserRepository Users => GetOrCreate(() => new UserRepository(_context));

    public IRepository<T> Repository<T>() where T : BaseEntity
    {
        // Özel deposu olan tipler için aynı örneği döndür.
        var type = typeof(T);
        if (type == typeof(Customer)) return (IRepository<T>)Customers;
        if (type == typeof(Account)) return (IRepository<T>)Accounts;
        if (type == typeof(Transaction)) return (IRepository<T>)Transactions;
        if (type == typeof(Loan)) return (IRepository<T>)Loans;
        if (type == typeof(User)) return (IRepository<T>)Users;

        if (!_repositories.TryGetValue(type, out var repo))
        {
            repo = new Repository<T>(_context);
            _repositories[type] = repo;
        }
        return (IRepository<T>)repo;
    }

    public int SaveChanges()
    {
        try
        {
            return _context.SaveChanges();
        }
        catch (DbUpdateConcurrencyException ex)
        {
            ResetIfNoTransaction();
            throw new ConcurrencyConflictException(ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg)
        {
            ResetIfNoTransaction();
            throw Translate(pg, ex);
        }
    }

    public void BeginTransaction()
    {
        if (_transactionDepth == 0)
            _transaction = _context.Database.BeginTransaction();
        _transactionDepth++;
    }

    public void Commit()
    {
        if (_transactionDepth == 0 || _transaction is null)
            throw new InvalidOperationException("Commit edilecek açık bir transaction yok.");

        _transactionDepth--;
        if (_transactionDepth > 0) return;

        try
        {
            _transaction.Commit();
        }
        finally
        {
            _transaction.Dispose();
            _transaction = null;
        }
    }

    public void Rollback()
    {
        if (_transaction is not null)
        {
            try { _transaction.Rollback(); }
            finally
            {
                _transaction.Dispose();
                _transaction = null;
                _transactionDepth = 0;
            }
        }

        // Bellekteki (geri alınmış) değişiklikler bir sonraki SaveChanges'te yazılmasın.
        _context.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _transaction?.Dispose();
        _context.Dispose();
        _disposed = true;
    }

    private TRepo GetOrCreate<TRepo>(Func<TRepo> factory) where TRepo : class
    {
        if (!_repositories.TryGetValue(typeof(TRepo), out var repo))
        {
            repo = factory();
            _repositories[typeof(TRepo)] = repo;
        }
        return (TRepo)repo;
    }

    private void ResetIfNoTransaction()
    {
        if (_transaction is null)
            _context.ChangeTracker.Clear();
    }

    private static readonly Dictionary<string, string> UniqueConstraintFields = new(StringComparer.OrdinalIgnoreCase)
    {
        ["uq_branches_branch_code"] = "şube kodu",
        ["uq_roles_name"] = "rol adı",
        ["uq_employees_national_id"] = "TC kimlik no",
        ["uq_employees_email_lower"] = "e-posta",
        ["uq_users_employee_id"] = "personel (zaten bir kullanıcı hesabı var)",
        ["uq_users_username_lower"] = "kullanıcı adı",
        ["uq_customers_customer_no"] = "müşteri no",
        ["uq_individual_customers_national_id"] = "TC kimlik no",
        ["uq_corporate_customers_tax_no"] = "vergi no",
        ["uq_accounts_account_no"] = "hesap no",
        ["uq_accounts_iban"] = "IBAN",
        ["uq_cards_card_no"] = "kart no",
        ["uq_loan_types_name"] = "kredi türü adı",
        ["uq_transactions_reversal_of"] = "iptal işlemi (bu işlem zaten iptal edilmiş)",
        ["uq_loan_installments_payment"] = "taksit ödemesi",
    };

    private static BankException Translate(PostgresException pg, Exception original) => pg.SqlState switch
    {
        PostgresErrorCodes.UniqueViolation =>
            new DuplicateRecordException(
                UniqueConstraintFields.TryGetValue(pg.ConstraintName ?? string.Empty, out var field) ? field : pg.ConstraintName ?? "alan",
                inner: original),

        PostgresErrorCodes.CheckViolation =>
            new ValidationException($"Veritabanı kuralı ihlal edildi ({pg.ConstraintName}). Girilen değerleri kontrol edin."),

        PostgresErrorCodes.ForeignKeyViolation =>
            new InvalidStateException("ForeignKey",
                "Kayıt, ilişkili başka kayıtlar nedeniyle kaydedilemedi veya silinemedi."),

        // Trigger'lardaki RAISE ... ERRCODE = 'restrict_violation'
        PostgresErrorCodes.RestrictViolation =>
            new InvalidStateException("Restricted", pg.MessageText),

        PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected =>
            new ConcurrencyConflictException(original),

        _ => new InvalidStateException(pg.SqlState, $"Veritabanı hatası: {pg.MessageText}")
    };
}
