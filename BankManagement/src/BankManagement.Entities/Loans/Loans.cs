using BankManagement.Entities.Enums;
using BankManagement.Entities.Exceptions;

namespace BankManagement.Entities;

/// <summary>Kredi ürün tanımı (ihtiyaç, taşıt, konut...).</summary>
public class LoanType : AuditableEntity
{
    public string Name { get; set; } = null!;
    public decimal MinAmount { get; set; }
    public decimal MaxAmount { get; set; }
    public int MinTermMonths { get; set; }
    public int MaxTermMonths { get; set; }

    /// <summary>Aylık faiz oranı (%).</summary>
    public decimal MonthlyInterestRate { get; set; }

    public bool IsActive { get; set; } = true;

    public bool Accepts(decimal amount, int termMonths) =>
        IsActive &&
        amount >= MinAmount && amount <= MaxAmount &&
        termMonths >= MinTermMonths && termMonths <= MaxTermMonths;

    public override string ToString() => Name;
}

/// <summary>
/// Kredi başvurusu / kullandırılan kredi.
/// Durum makinesi: Pending → (Rejected | Active) ; Active → Closed.
/// </summary>
public class Loan : AuditableEntity
{
    /// <summary>Veritabanı sırasından otomatik üretilir (L500001...).</summary>
    public string LoanNo { get; set; } = null!;

    public long CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;

    public long LoanTypeId { get; set; }
    public LoanType LoanType { get; set; } = null!;

    public long DisbursementAccountId { get; set; }
    public Account DisbursementAccount { get; set; } = null!;

    public decimal PrincipalAmount { get; set; }

    /// <summary>Başvuru anında ürün tanımından kopyalanan aylık faiz oranı (%).</summary>
    public decimal MonthlyInterestRate { get; set; }

    public int TermMonths { get; set; }
    public decimal MonthlyPayment { get; set; }
    public decimal TotalRepayment { get; set; }
    public LoanStatus Status { get; private set; } = LoanStatus.Pending;
    public string? RejectionReason { get; private set; }

    public long CreatedByUserId { get; set; }
    public User CreatedBy { get; set; } = null!;

    public long? DecidedByUserId { get; private set; }
    public User? DecidedBy { get; private set; }

    public DateTime? DecidedAt { get; private set; }
    public DateTime? DisbursedAt { get; private set; }
    public DateTime? ClosedAt { get; private set; }

    /// <summary>Ödeme planı (composition).</summary>
    public ICollection<LoanInstallment> Installments { get; set; } = new List<LoanInstallment>();

    /// <summary>Yapay zeka risk değerlendirmeleri (composition).</summary>
    public ICollection<LoanRiskAssessment> RiskAssessments { get; set; } = new List<LoanRiskAssessment>();

    /// <summary>Ödenmemiş taksitlerin toplamı.</summary>
    public decimal RemainingDebt => Installments.Where(i => !i.IsPaid).Sum(i => i.TotalAmount);

    /// <summary>Krediyi onaylar, ödeme planını bağlar ve kullandırılmış olarak işaretler.</summary>
    public void Approve(User decidedBy, IEnumerable<LoanInstallment> schedule)
    {
        ArgumentNullException.ThrowIfNull(decidedBy);
        EnsureStatus(LoanStatus.Pending, "Yalnızca bekleyen başvurular onaylanabilir.");

        var items = schedule.OrderBy(i => i.InstallmentNo).ToList();
        if (items.Count != TermMonths)
            throw new InvalidStateException(Status.ToString(),
                $"Ödeme planı {TermMonths} taksit içermeli; {items.Count} taksit verildi.");

        var now = DateTime.UtcNow;
        foreach (var item in items)
        {
            item.Loan = this;
            Installments.Add(item);
        }

        Status = LoanStatus.Active;
        DecidedBy = decidedBy;
        DecidedByUserId = decidedBy.Id;
        DecidedAt = now;
        DisbursedAt = now;
        RejectionReason = null;
    }

    public void Reject(User decidedBy, string reason)
    {
        ArgumentNullException.ThrowIfNull(decidedBy);
        if (string.IsNullOrWhiteSpace(reason))
            throw new ValidationException("Ret gerekçesi zorunludur.");
        if (reason.Length > 250)
            throw new ValidationException("Ret gerekçesi en fazla 250 karakter olabilir.");
        EnsureStatus(LoanStatus.Pending, "Yalnızca bekleyen başvurular reddedilebilir.");

        Status = LoanStatus.Rejected;
        RejectionReason = reason.Trim();
        DecidedBy = decidedBy;
        DecidedByUserId = decidedBy.Id;
        DecidedAt = DateTime.UtcNow;
    }

    public LoanInstallment? NextUnpaidInstallment() =>
        Installments.Where(i => !i.IsPaid).OrderBy(i => i.InstallmentNo).FirstOrDefault();

    /// <summary>Tüm taksitler ödendiyse krediyi kapatır.</summary>
    public void CloseIfFullyPaid()
    {
        if (Status == LoanStatus.Active && Installments.Count > 0 && Installments.All(i => i.IsPaid))
        {
            Status = LoanStatus.Closed;
            ClosedAt = DateTime.UtcNow;
        }
    }

    private void EnsureStatus(LoanStatus expected, string message)
    {
        if (Status != expected)
            throw new InvalidStateException(Status.ToString(), $"{message} (mevcut durum: {Status})");
    }

    public override string ToString() => $"{LoanNo} - {PrincipalAmount:N2} TL / {TermMonths} ay ({Status})";
}

/// <summary>Ödeme planı satırı. Ödendi / gecikti durumu saklanmaz, hesaplanır.</summary>
public class LoanInstallment : BaseEntity
{
    public long LoanId { get; set; }
    public Loan Loan { get; set; } = null!;

    public int InstallmentNo { get; set; }
    public DateOnly DueDate { get; set; }
    public decimal PrincipalPart { get; set; }
    public decimal InterestPart { get; set; }
    public decimal TotalAmount { get; set; }

    public DateTime? PaidAt { get; private set; }

    public long? PaymentTransactionId { get; private set; }
    public Transaction? PaymentTransaction { get; private set; }

    public bool IsPaid => PaidAt.HasValue;

    public bool IsOverdue => !IsPaid && DueDate < DateOnly.FromDateTime(DateTime.Today);

    public int DaysOverdue => IsOverdue ? DateOnly.FromDateTime(DateTime.Today).DayNumber - DueDate.DayNumber : 0;

    public void MarkPaid(Transaction payment)
    {
        ArgumentNullException.ThrowIfNull(payment);
        if (IsPaid)
            throw new InvalidStateException("Paid", $"{InstallmentNo}. taksit zaten ödenmiş.");
        PaidAt = DateTime.UtcNow;
        PaymentTransaction = payment;
        PaymentTransactionId = payment.Id == 0 ? null : payment.Id;
    }
}

/// <summary>Yapay zekanın (veya kural motorunun) kredi başvurusu için ürettiği risk değerlendirmesi.</summary>
public class LoanRiskAssessment : BaseEntity
{
    public long LoanId { get; set; }
    public Loan Loan { get; set; } = null!;

    /// <summary>0 (risksiz) – 100 (çok riskli).</summary>
    public decimal RiskScore { get; set; }
    public RiskLevel RiskLevel { get; set; }
    public AiRecommendation Recommendation { get; set; }
    public string? Explanation { get; set; }
    public string ModelName { get; set; } = null!;

    /// <summary>Modele verilen girdilerin JSON görüntüsü (jsonb).</summary>
    public string? InputSnapshot { get; set; }

    public long RequestedByUserId { get; set; }
    public User RequestedBy { get; set; } = null!;
}
