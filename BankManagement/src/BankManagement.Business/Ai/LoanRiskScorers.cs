using System.Globalization;
using System.Text;
using System.Text.Json;
using BankManagement.Entities;
using BankManagement.Entities.Enums;
using BankManagement.Entities.Exceptions;

namespace BankManagement.Business.Ai;

/// <summary>Kredi başvurusu için risk değerlendirmesi üretir. Nihai karar yetkili personeldedir.</summary>
public interface ILoanRiskScorer
{
    /// <param name="loan">Değerlendirilecek başvuru.</param>
    /// <param name="customer">Müşteri; diğer kredileri (taksitleriyle) yüklenmiş olmalıdır.</param>
    Task<LoanRiskAssessment> Assess(Loan loan, Customer customer);
}

/// <summary>
/// Puanlamada kullanılan, kişisel kimlik bilgisi içermeyen girdiler.
/// Ad, TCKN, vergi no, telefon gibi alanlar bilinçli olarak dışarıda bırakılır.
/// </summary>
public sealed record LoanRiskFeatures(
    string LoanType,
    decimal PrincipalAmount,
    int TermMonths,
    decimal MonthlyInterestRate,
    decimal MonthlyPayment,
    string CustomerType,
    int? Age,
    decimal? MonthlyIncome,
    string? Occupation,
    int CustomerSinceMonths,
    int OtherActiveLoanCount,
    decimal OtherLoansMonthlyPayment,
    int OverdueInstallmentCount,
    int MaxDaysOverdue,
    decimal? DebtToIncomeRatio)
{
    public static LoanRiskFeatures Build(Loan loan, Customer customer)
    {
        var others = customer.Loans.Where(l => l.Id != loan.Id && l.Status == LoanStatus.Active).ToList();
        var otherPayments = others.Sum(l => l.MonthlyPayment);
        var overdue = others.SelectMany(l => l.Installments).Where(i => i.IsOverdue).ToList();

        int? age = null;
        decimal? income = null;
        string? occupation = null;
        if (customer is IndividualCustomer ind)
        {
            age = ind.Age;
            income = ind.MonthlyIncome;
            occupation = ind.Occupation;
        }

        decimal? dti = income is > 0 ? decimal.Round((loan.MonthlyPayment + otherPayments) / income.Value, 3) : null;
        var since = customer.CreatedAt == default ? 0
            : (int)((DateTime.UtcNow - customer.CreatedAt).TotalDays / 30.4);

        return new LoanRiskFeatures(
            loan.LoanType?.Name ?? "?",
            loan.PrincipalAmount,
            loan.TermMonths,
            loan.MonthlyInterestRate,
            loan.MonthlyPayment,
            customer.CustomerType.ToString(),
            age,
            income,
            occupation,
            Math.Max(0, since),
            others.Count,
            otherPayments,
            overdue.Count,
            overdue.Count == 0 ? 0 : overdue.Max(i => i.DaysOverdue),
            dti);
    }

    public string ToJson() => JsonSerializer.Serialize(this);
}

/// <summary>Yedek puanlayıcı: gelir / taksit oranı ve ödeme geçmişine dayalı basit kurallar.</summary>
public sealed class RuleBasedLoanRiskScorer : ILoanRiskScorer
{
    public const string Name = "RuleBased/v1";

    public Task<LoanRiskAssessment> Assess(Loan loan, Customer customer)
    {
        var f = LoanRiskFeatures.Build(loan, customer);
        var score = 20m;
        var reasons = new List<string>();

        if (f.DebtToIncomeRatio is { } dti)
        {
            var (points, text) = dti switch
            {
                > 0.60m => (45m, "toplam taksit gelirin %60'ını aşıyor"),
                > 0.45m => (30m, "toplam taksit gelirin %45'ini aşıyor"),
                > 0.30m => (15m, "toplam taksit gelirin %30'unu aşıyor"),
                _ => (-10m, "taksit / gelir oranı sağlıklı")
            };
            score += points;
            reasons.Add($"{text} (oran: %{dti * 100:0.#})");
        }
        else if (f.CustomerType == nameof(CustomerType.Individual))
        {
            score += 20;
            reasons.Add("aylık gelir bilgisi yok");
        }
        else
        {
            score += 10;
            reasons.Add("kurumsal müşteri: mali tablolar ayrıca incelenmeli");
        }

        if (f.OverdueInstallmentCount > 0)
        {
            score += Math.Min(30, f.OverdueInstallmentCount * 10);
            reasons.Add($"{f.OverdueInstallmentCount} gecikmiş taksit (en uzun {f.MaxDaysOverdue} gün)");
        }

        if (f.OtherActiveLoanCount >= 3)
        {
            score += 10;
            reasons.Add($"{f.OtherActiveLoanCount} aktif kredi");
        }

        if (f.Age is < 23 or > 65)
        {
            score += 10;
            reasons.Add($"yaş: {f.Age}");
        }

        if (f.TermMonths > 60)
        {
            score += 5;
            reasons.Add("uzun vade");
        }

        if (f.CustomerSinceMonths >= 24)
        {
            score -= 5;
            reasons.Add("2 yılı aşkın müşteri ilişkisi");
        }

        score = Math.Clamp(score, 0, 100);
        var level = score < 35 ? RiskLevel.Low : score < 65 ? RiskLevel.Medium : RiskLevel.High;
        var recommendation = level switch
        {
            RiskLevel.Low => AiRecommendation.Approve,
            RiskLevel.Medium => AiRecommendation.Review,
            _ => AiRecommendation.Reject
        };

        return Task.FromResult(new LoanRiskAssessment
        {
            LoanId = loan.Id,
            RiskScore = score,
            RiskLevel = level,
            Recommendation = recommendation,
            Explanation = "Kural tabanlı değerlendirme: " + string.Join("; ", reasons) + ".",
            ModelName = Name,
            InputSnapshot = f.ToJson()
        });
    }
}

/// <summary>
/// Büyük dil modeliyle risk skoru ve gerekçe üretir. Model yanıt veremezse veya yanıt
/// ayrıştırılamazsa (varsa) yedek puanlayıcıya düşer.
/// </summary>
public sealed class LlmLoanRiskScorer : ILoanRiskScorer
{
    private const string SystemPrompt =
        "Sen bir Türk bankasının kredi tahsis biriminde çalışan deneyimli bir risk analistisin. " +
        "Sana anonimleştirilmiş bir kredi başvurusunun özelliklerini JSON olarak vereceğim. " +
        "Başvurunun geri ödenmeme riskini 0 (çok düşük) ile 100 (çok yüksek) arasında puanla. " +
        "Gelir/taksit oranını, mevcut borçları, gecikmeleri, vadeyi ve müşteri ilişkisinin süresini dikkate al. " +
        "Eksik bilgileri riski artıran belirsizlik olarak değerlendir; veri uydurma. " +
        "Kişisel özellikler (yaş dışında) üzerinden ayrımcılık yapma. " +
        "Yanıtını YALNIZCA şu JSON nesnesi olarak ver, başka metin ekleme:\n" +
        "{\"riskScore\": <0-100 sayı>, \"riskLevel\": \"Low|Medium|High\", " +
        "\"recommendation\": \"Approve|Review|Reject\", \"explanation\": \"<en fazla 5 cümlelik Türkçe gerekçe>\"}";

    private readonly IAiClient _client;
    private readonly ILoanRiskScorer? _fallback;

    public LlmLoanRiskScorer(IAiClient client, ILoanRiskScorer? fallback = null)
    {
        _client = client;
        _fallback = fallback;
    }

    public async Task<LoanRiskAssessment> Assess(Loan loan, Customer customer)
    {
        var features = LoanRiskFeatures.Build(loan, customer);
        try
        {
            var prompt = BuildPrompt(loan, customer);
            var reply = await _client.Complete(SystemPrompt,
                new[] { new AiMessage { Role = AiMessageRole.User, Content = prompt } }).ConfigureAwait(false);

            var assessment = Parse(reply);
            assessment.LoanId = loan.Id;
            assessment.ModelName = Truncate($"{_client.ProviderName}/{_client.ModelName}", 100);
            assessment.InputSnapshot = features.ToJson();
            return assessment;
        }
        catch (Exception ex) when (_fallback is not null && ex is AiServiceException or JsonException or FormatException)
        {
            var result = await _fallback.Assess(loan, customer).ConfigureAwait(false);
            result.Explanation = $"(Yapay zeka değerlendirmesi alınamadı: {ex.Message}) {result.Explanation}";
            return result;
        }
    }

    private static string BuildPrompt(Loan loan, Customer customer)
    {
        var f = LoanRiskFeatures.Build(loan, customer);
        var sb = new StringBuilder();
        sb.AppendLine("Kredi başvurusu (tutarlar TL):");
        sb.AppendLine(JsonSerializer.Serialize(f, new JsonSerializerOptions { WriteIndented = true }));
        sb.Append("Açıklama: DebtToIncomeRatio = (bu kredinin taksiti + diğer aktif kredilerin taksitleri) / aylık gelir; ");
        sb.Append("null ise gelir bilinmiyor. MonthlyInterestRate aylık yüzde orandır.");
        return sb.ToString();
    }

    private LoanRiskAssessment Parse(string reply)
    {
        var start = reply.IndexOf('{');
        var end = reply.LastIndexOf('}');
        if (start < 0 || end <= start)
            throw new AiServiceException(_client.ProviderName, "Model JSON biçiminde yanıt vermedi.");

        using var doc = JsonDocument.Parse(reply[start..(end + 1)]);
        var root = doc.RootElement;

        var scoreElement = root.GetProperty("riskScore");
        var score = scoreElement.ValueKind == JsonValueKind.String
            ? decimal.Parse(scoreElement.GetString()!, CultureInfo.InvariantCulture)
            : scoreElement.GetDecimal();
        score = decimal.Round(Math.Clamp(score, 0, 100), 2);

        var level = Enum.TryParse<RiskLevel>(root.GetProperty("riskLevel").GetString(), true, out var l)
            ? l
            : score < 35 ? RiskLevel.Low : score < 65 ? RiskLevel.Medium : RiskLevel.High;

        var recommendation = Enum.TryParse<AiRecommendation>(root.GetProperty("recommendation").GetString(), true, out var r)
            ? r
            : AiRecommendation.Review;

        var explanation = root.TryGetProperty("explanation", out var e) ? e.GetString() : null;

        return new LoanRiskAssessment
        {
            RiskScore = score,
            RiskLevel = level,
            Recommendation = recommendation,
            Explanation = explanation
        };
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}
