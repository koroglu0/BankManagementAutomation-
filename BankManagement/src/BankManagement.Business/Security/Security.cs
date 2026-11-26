using BankManagement.DataAccess;
using BankManagement.DataAccess.Context;
using BankManagement.Entities;
using BankManagement.Entities.Exceptions;
using BankManagement.Entities.Interfaces;

namespace BankManagement.Business.Security;

/// <summary>Veritabanındaki rol adları (bank.roles.name).</summary>
public static class RoleNames
{
    public const string Admin = "Admin";
    public const string BranchManager = "BranchManager";
    public const string Teller = "Teller";
    public const string CustomerRep = "CustomerRep";
}

/// <summary>BCrypt ile parola hash'leme (work factor 12).</summary>
public sealed class BCryptPasswordHasher : IPasswordHasher
{
    private const int WorkFactor = 12;

    public string Hash(string password)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        return BCrypt.Net.BCrypt.HashPassword(password, WorkFactor);
    }

    public bool Verify(string password, string hash)
    {
        if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(hash)) return false;
        try
        {
            return BCrypt.Net.BCrypt.Verify(password, hash);
        }
        catch (BCrypt.Net.SaltParseException)
        {
            return false;
        }
    }
}

/// <summary>
/// Oturum bilgisi (masaüstü uygulaması: tek kullanıcı / tek süreç).
/// Admin rolü tüm yetkilere sahip kabul edilir.
/// </summary>
public static class SessionContext
{
    public static User? CurrentUser { get; internal set; }

    public static bool IsAuthenticated => CurrentUser is not null;

    public static bool IsInRole(params string[] roles)
    {
        var user = CurrentUser;
        if (user is null) return false;
        if (user.IsInRole(RoleNames.Admin)) return true;
        return roles.Length == 0 || roles.Any(user.IsInRole);
    }

    /// <summary>Oturum yoksa AuthenticationException, rol uymuyorsa AuthorizationException fırlatır.</summary>
    public static void EnsureRole(params string[] roles)
    {
        RequireUser();
        if (!IsInRole(roles))
            throw new AuthorizationException(string.Join(" / ", roles));
    }

    public static User RequireUser() =>
        CurrentUser ?? throw new AuthenticationException("Bu işlem için oturum açmanız gerekir.");

    /// <summary>
    /// Oturumdaki kullanıcının verilen iş birimindeki (izlenen) kopyası.
    /// Varlık ilişkilerinde başka bir DbContext'e ait nesneyi kullanmamak için gereklidir.
    /// </summary>
    public static User CurrentUserIn(IUnitOfWork uow)
    {
        var id = RequireUser().Id;
        return uow.Users.GetById(id) ?? throw new EntityNotFoundException("Kullanıcı", id);
    }

    /// <summary>Oturumdaki kullanıcının şubesi.</summary>
    public static long CurrentBranchId => RequireUser().Employee?.BranchId
        ?? throw new InvalidStateException("NoBranch", "Oturumdaki kullanıcının şube bilgisi yüklenemedi.");
}

/// <summary>BankDbContext'in otomatik denetim kaydı için oturumdaki kullanıcıyı sağlar.</summary>
public sealed class SessionCurrentUserAccessor : ICurrentUserAccessor
{
    public long? UserId => SessionContext.CurrentUser?.Id;
}

/// <summary>Parola kuralı: en az 8 karakter, en az bir harf ve bir rakam.</summary>
public static class PasswordPolicy
{
    public static void Validate(string password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < BankSettings.MinPasswordLength)
            throw new ValidationException($"Parola en az {BankSettings.MinPasswordLength} karakter olmalıdır.");
        if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit))
            throw new ValidationException("Parola en az bir harf ve bir rakam içermelidir.");
    }
}
