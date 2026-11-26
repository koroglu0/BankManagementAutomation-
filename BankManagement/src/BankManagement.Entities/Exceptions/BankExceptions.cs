using BankManagement.Entities.Enums;

namespace BankManagement.Entities.Exceptions;

/// <summary>
/// Uygulamanın tüm beklenen hatalarının atası. UI katmanı (BaseForm) yalnızca bu tipi
/// yakalayıp <see cref="UserMessage"/>'ı kullanıcıya gösterir; diğer hatalar loglanır.
/// </summary>
public abstract class BankException : Exception
{
    protected BankException(string errorCode, string userMessage, Exception? inner = null)
        : base(userMessage, inner)
    {
        ErrorCode = errorCode;
        UserMessage = userMessage;
    }

    /// <summary>Makine-okur hata kodu (ör. "INSUFFICIENT_FUNDS").</summary>
    public string ErrorCode { get; }

    /// <summary>Kullanıcıya gösterilecek Türkçe mesaj.</summary>
    public string UserMessage { get; }
}

// =====================================================================
// Doğrudan BankException alt sınıfları
// =====================================================================

public class ValidationException : BankException
{
    public ValidationException(IEnumerable<string> errors)
        : this(errors.ToList()) { }

    private ValidationException(List<string> errors)
        : base("VALIDATION", "Doğrulama hatası:" + Environment.NewLine + string.Join(Environment.NewLine, errors.Select(e => "• " + e)))
    {
        Errors = errors.AsReadOnly();
    }

    public ValidationException(string error) : this(new List<string> { error }) { }

    public IReadOnlyList<string> Errors { get; }
}

public class EntityNotFoundException : BankException
{
    public EntityNotFoundException(string entityName, object key)
        : base("NOT_FOUND", $"{entityName} kaydı bulunamadı (anahtar: {key}).")
    {
        EntityName = entityName;
        Key = key;
    }

    public string EntityName { get; }
    public object Key { get; }
}

public class DuplicateRecordException : BankException
{
    public DuplicateRecordException(string fieldName, string? message = null, Exception? inner = null)
        : base("DUPLICATE", message ?? $"Bu {fieldName} değeriyle kayıtlı başka bir kayıt zaten var.", inner)
    {
        FieldName = fieldName;
    }

    public string FieldName { get; }
}

public class AuthenticationException : BankException
{
    public AuthenticationException(string? message = null)
        : base("AUTHENTICATION", message ?? "Kullanıcı adı veya parola hatalı.") { }

    protected AuthenticationException(string errorCode, string message)
        : base(errorCode, message) { }
}

public class AuthorizationException : BankException
{
    public AuthorizationException(string requiredRole)
        : base("AUTHORIZATION", $"Bu işlem için yetkiniz yok. Gerekli rol: {requiredRole}.")
    {
        RequiredRole = requiredRole;
    }

    public string RequiredRole { get; }
}

public class ConcurrencyConflictException : BankException
{
    public ConcurrencyConflictException(Exception? inner = null)
        : base("CONCURRENCY", "Kayıt siz düzenlerken başka bir kullanıcı tarafından değiştirildi. Lütfen ekranı yenileyip tekrar deneyin.", inner) { }
}

public class AiServiceException : BankException
{
    public AiServiceException(string provider, string message, Exception? inner = null)
        : base("AI_SERVICE", $"Yapay zeka servisi ({provider}) hatası: {message}", inner)
    {
        Provider = provider;
    }

    public string Provider { get; }
}

// =====================================================================
// İş kuralı ihlalleri
// =====================================================================

public abstract class BusinessRuleException : BankException
{
    protected BusinessRuleException(string errorCode, string userMessage)
        : base(errorCode, userMessage) { }
}

public class InsufficientFundsException : BusinessRuleException
{
    public InsufficientFundsException(decimal requested, decimal available)
        : base("INSUFFICIENT_FUNDS", $"Yetersiz bakiye. İstenen: {requested:N2}, kullanılabilir: {available:N2}.")
    {
        Requested = requested;
        Available = available;
    }

    public decimal Requested { get; }
    public decimal Available { get; }
}

public class AccountNotActiveException : BusinessRuleException
{
    public AccountNotActiveException(string iban, AccountStatus status)
        : base("ACCOUNT_NOT_ACTIVE", $"{iban} numaralı hesap işleme kapalı (durum: {status}).")
    {
        Iban = iban;
        Status = status;
    }

    public string Iban { get; }
    public AccountStatus Status { get; }
}

public class LimitExceededException : BusinessRuleException
{
    public LimitExceededException(decimal limit, decimal attempted, string? message = null)
        : base("LIMIT_EXCEEDED", message ?? $"Limit aşıldı. Limit: {limit:N2}, denenen: {attempted:N2}.")
    {
        Limit = limit;
        Attempted = attempted;
    }

    public decimal Limit { get; }
    public decimal Attempted { get; }
}

public class CurrencyMismatchException : BusinessRuleException
{
    public CurrencyMismatchException(string expected, string actual)
        : base("CURRENCY_MISMATCH", $"Para birimleri uyuşmuyor ({expected} / {actual}).") { }
}

public class MaturityNotReachedException : BusinessRuleException
{
    public MaturityNotReachedException(DateOnly maturityDate)
        : base("MATURITY_NOT_REACHED", $"Vade tarihi ({maturityDate:dd.MM.yyyy}) henüz gelmedi.")
    {
        MaturityDate = maturityDate;
    }

    public DateOnly MaturityDate { get; }
}

/// <summary>Durum makinesine aykırı geçiş (ör. kapalı krediyi onaylama).</summary>
public class InvalidStateException : BusinessRuleException
{
    public InvalidStateException(string currentState, string message)
        : base("INVALID_STATE", message)
    {
        CurrentState = currentState;
    }

    public string CurrentState { get; }
}

/// <summary>Çok sayıda hatalı giriş denemesi nedeniyle kilitlenmiş kullanıcı.</summary>
public class AccountLockedException : AuthenticationException
{
    public AccountLockedException(DateTime lockedUntil)
        : base("ACCOUNT_LOCKED", $"Hesabınız çok sayıda hatalı giriş nedeniyle {lockedUntil.ToLocalTime():dd.MM.yyyy HH:mm} saatine kadar kilitlendi.")
    {
        LockedUntil = lockedUntil;
    }

    public DateTime LockedUntil { get; }
}
