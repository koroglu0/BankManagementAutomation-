namespace BankManagement.UI.Infrastructure;

/// <summary>Ekranda gösterim biçimleri ve enum'ların Türkçe karşılıkları.</summary>
public static class Fmt
{
    private static readonly Dictionary<Enum, string> Names = new()
    {
        [CustomerType.Individual] = "Bireysel",
        [CustomerType.Corporate] = "Kurumsal",

        [CustomerStatus.Active] = "Aktif",
        [CustomerStatus.Passive] = "Pasif",
        [CustomerStatus.Blocked] = "Bloke",

        [AccountStatus.Active] = "Aktif",
        [AccountStatus.Frozen] = "Dondurulmuş",
        [AccountStatus.Closed] = "Kapalı",

        [TransactionType.Deposit] = "Para Yatırma",
        [TransactionType.Withdrawal] = "Para Çekme",
        [TransactionType.Transfer] = "Havale",
        [TransactionType.LoanDisbursement] = "Kredi Kullandırım",
        [TransactionType.LoanPayment] = "Kredi Taksit Ödemesi",
        [TransactionType.Interest] = "Faiz Ödemesi",
        [TransactionType.Reversal] = "İptal (Ters Kayıt)",

        [TransactionChannel.Branch] = "Şube",
        [TransactionChannel.Atm] = "ATM",
        [TransactionChannel.Online] = "İnternet",
        [TransactionChannel.System] = "Sistem",

        [TransactionStatus.Completed] = "Tamamlandı",
        [TransactionStatus.Reversed] = "İptal Edildi",

        [MovementDirection.Debit] = "Borç",
        [MovementDirection.Credit] = "Alacak",

        [CardStatus.Active] = "Aktif",
        [CardStatus.Blocked] = "Bloke",
        [CardStatus.Expired] = "Süresi Doldu",
        [CardStatus.Cancelled] = "İptal",

        [LoanStatus.Pending] = "Onay Bekliyor",
        [LoanStatus.Rejected] = "Reddedildi",
        [LoanStatus.Active] = "Aktif",
        [LoanStatus.Closed] = "Kapandı",

        [RiskLevel.Low] = "Düşük",
        [RiskLevel.Medium] = "Orta",
        [RiskLevel.High] = "Yüksek",

        [AiRecommendation.Approve] = "Onaylanabilir",
        [AiRecommendation.Review] = "İncelenmeli",
        [AiRecommendation.Reject] = "Reddedilmeli",

        [AuditAction.Login] = "Giriş",
        [AuditAction.LoginFailed] = "Hatalı Giriş",
        [AuditAction.Logout] = "Çıkış",
        [AuditAction.Create] = "Ekleme",
        [AuditAction.Update] = "Güncelleme",
        [AuditAction.Delete] = "Silme",
        [AuditAction.Approve] = "Onay",
        [AuditAction.Reject] = "Ret",
        [AuditAction.Export] = "Dışa Aktarma",
        [AuditAction.AiQuery] = "Yapay Zeka Sorgusu"
    };

    private static readonly Dictionary<string, string> RoleNamesTr = new(StringComparer.OrdinalIgnoreCase)
    {
        [RoleNames.Admin] = "Sistem Yöneticisi",
        [RoleNames.BranchManager] = "Şube Müdürü",
        [RoleNames.Teller] = "Gişe Görevlisi",
        [RoleNames.CustomerRep] = "Müşteri Temsilcisi"
    };

    public static string Tr(this Enum value) => Names.TryGetValue(value, out var text) ? text : value.ToString();

    public static string Role(string? roleName) =>
        roleName is not null && RoleNamesTr.TryGetValue(roleName, out var text) ? text : roleName ?? "-";

    /// <summary>TR00 0012 3000 ... biçiminde 4'lü gruplar.</summary>
    public static string Iban(string? iban)
    {
        if (string.IsNullOrEmpty(iban)) return string.Empty;
        var chunks = Enumerable.Range(0, (iban.Length + 3) / 4)
                               .Select(i => iban.Substring(i * 4, Math.Min(4, iban.Length - i * 4)));
        return string.Join(" ", chunks);
    }

    public static string Money(decimal value, string currency = "TRY") => $"{value:N2} {currency}";

    public static DateTime? Local(DateTime? utc) => utc?.ToLocalTime();

    public static DateTime Day(DateOnly date) => date.ToDateTime(TimeOnly.MinValue);

    public static string YesNo(bool value) => value ? "Evet" : "Hayır";

    public static string AccountKind(Account account) => account is SavingsAccount ? "Vadeli" : "Vadesiz";

    public static string CardKind(Card card) => card is CreditCard ? "Kredi Kartı" : "Banka Kartı";
}
