namespace BankManagement.Business;

/// <summary>Bankaya özgü sabitler ve iş kuralı limitleri.</summary>
public static class BankSettings
{
    /// <summary>IBAN'daki 5 haneli banka kodu (kurgusal).</summary>
    public const string BankCode = "00123";

    public const string DefaultCurrency = "TRY";

    // ---------- Para hareketi limitleri (hesap para birimi cinsinden, günlük) ----------
    public const decimal DailyWithdrawalLimit = 100_000m;
    public const decimal DailyTransferLimit = 250_000m;

    // ---------- Kart ----------
    public const decimal MaxDebitCardDailyLimit = 50_000m;

    /// <summary>Bireysel müşteride kredi kartı limiti aylık gelirin en fazla bu katı olabilir.</summary>
    public const decimal CreditLimitIncomeMultiplier = 3m;

    public const int CardValidityYears = 4;

    /// <summary>Kart numarası öneki (kurgusal BIN).</summary>
    public const string CardBin = "979212";

    // ---------- Giriş güvenliği ----------
    public const int MaxFailedLoginAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);
    public const int MinPasswordLength = 8;

    // ---------- Yapay zeka ----------
    /// <summary>Asistana gönderilen en fazla geçmiş mesaj sayısı.</summary>
    public const int AiHistoryLimit = 20;
}
