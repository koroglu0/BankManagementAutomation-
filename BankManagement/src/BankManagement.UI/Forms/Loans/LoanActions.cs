using System.Text;

namespace BankManagement.UI.Forms;

/// <summary>Kredi listesi ve kredi detayı ekranlarının paylaştığı onay / ret / risk diyalogları.</summary>
internal static class LoanActions
{
    public static bool ConfirmApprove(IWin32Window owner, Loan loan, string? customerName) =>
        Msg.Confirm(owner,
            $"{loan.LoanNo} numaralı kredi onaylanacak.{Environment.NewLine}{Environment.NewLine}" +
            $"Müşteri       : {customerName ?? loan.Customer?.DisplayName}{Environment.NewLine}" +
            $"Tutar         : {Fmt.Money(loan.PrincipalAmount)}{Environment.NewLine}" +
            $"Vade          : {loan.TermMonths} ay{Environment.NewLine}" +
            $"Aylık taksit  : {Fmt.Money(loan.MonthlyPayment)}{Environment.NewLine}{Environment.NewLine}" +
            "Ödeme planı oluşturulup anapara kullandırım hesabına yatırılacak. Onaylıyor musunuz?");

    public static string? AskRejectReason(IWin32Window owner, Loan loan) =>
        Prompt.Text(owner, "Kredi Başvurusunu Reddet", "Ret gerekçesi", multiline: true, maxLength: 250,
                    hint: $"{loan.LoanNo} · {Fmt.Money(loan.PrincipalAmount)} · {loan.TermMonths} ay");

    public static void ShowAssessment(IWin32Window owner, LoanRiskAssessment a)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Risk puanı : {a.RiskScore:N0} / 100");
        sb.AppendLine($"Risk düzeyi: {a.RiskLevel.Tr()}");
        sb.AppendLine($"Öneri      : {a.Recommendation.Tr()}");
        sb.AppendLine($"Değerlendiren: {a.ModelName}");
        sb.AppendLine();
        sb.AppendLine(a.Explanation);
        sb.AppendLine();
        sb.AppendLine("Not: Bu değerlendirme karar desteği içindir; nihai kararı yetkili personel verir.");
        Msg.Info(owner, sb.ToString());
    }
}
