using BankManagement.Entities;
using BankManagement.Entities.Interfaces;

namespace BankManagement.DataAccess.Context;

/// <summary>
/// İlk çalıştırmada temel verileri ve ilk Admin kullanıcısını oluşturur.
/// Parola koda / repoya yazılmaz: parametreyle veya BANK_ADMIN_PASSWORD ortam değişkeniyle verilir.
/// Şema (tablolar, rol / para birimi / kredi türü verileri) banka_schema.sql ile önceden kurulmuş olmalıdır.
/// </summary>
public static class DbInitializer
{
    public const string AdminPasswordEnvironmentVariable = "BANK_ADMIN_PASSWORD";
    public const string AdminUsername = "admin";

    public static void Seed(BankDbContext context, IPasswordHasher hasher, string? initialAdminPassword = null)
    {
        EnsureReferenceData(context);

        if (context.Users.Any())
            return;

        var password = initialAdminPassword ?? Environment.GetEnvironmentVariable(AdminPasswordEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(password) || password.Length < 8)
            throw new InvalidOperationException(
                $"Veritabanında hiç kullanıcı yok. İlk Admin hesabı için en az 8 karakterlik parolayı " +
                $"{AdminPasswordEnvironmentVariable} ortam değişkeniyle verin.");

        var branch = context.Branches.FirstOrDefault(b => b.BranchCode == "0001")
                     ?? context.Branches.Add(new Branch
                     {
                         BranchCode = "0001",
                         Name = "Genel Müdürlük",
                         City = "İstanbul",
                         IsActive = true
                     }).Entity;

        var adminRole = context.Roles.First(r => r.Name == "Admin");

        var employee = new Employee
        {
            Branch = branch,
            NationalId = "10000000146", // geçerli algoritmaya sahip örnek TCKN
            FirstName = "Sistem",
            LastName = "Yöneticisi",
            Email = "admin@banka.local",
            Title = "Sistem Yöneticisi",
            HireDate = DateOnly.FromDateTime(DateTime.Today)
        };

        context.Users.Add(new User
        {
            Employee = employee,
            Role = adminRole,
            Username = AdminUsername,
            PasswordHash = hasher.Hash(password),
            IsActive = true
        });

        context.SaveChanges();
    }

    /// <summary>SQL betiği referans verilerini zaten ekler; eksikse tamamlar.</summary>
    private static void EnsureReferenceData(BankDbContext context)
    {
        var roles = new (string Name, string Description)[]
        {
            ("Admin", "Sistem yöneticisi: kullanıcı, şube ve tanım yönetimi"),
            ("BranchManager", "Şube müdürü: kredi onayı, işlem iptali, raporlar"),
            ("Teller", "Gişe görevlisi: para yatırma, çekme, havale"),
            ("CustomerRep", "Müşteri temsilcisi: müşteri, hesap, kart ve kredi başvurusu")
        };
        foreach (var (name, description) in roles)
        {
            if (!context.Roles.Any(r => r.Name == name))
                context.Roles.Add(new Role { Name = name, Description = description });
        }

        var currencies = new (string Code, string Name, string Symbol)[]
        {
            ("TRY", "Türk Lirası", "₺"), ("USD", "ABD Doları", "$"),
            ("EUR", "Euro", "€"), ("GBP", "İngiliz Sterlini", "£")
        };
        foreach (var (code, name, symbol) in currencies)
        {
            if (!context.Currencies.Any(c => c.Code == code))
                context.Currencies.Add(new Currency { Code = code, Name = name, Symbol = symbol });
        }

        if (context.ChangeTracker.HasChanges())
            context.SaveChanges();
    }
}
