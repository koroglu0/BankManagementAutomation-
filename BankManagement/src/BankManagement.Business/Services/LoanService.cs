using BankManagement.Business.Ai;
using BankManagement.Business.Calculators;
using BankManagement.Business.Security;
using BankManagement.DataAccess;
using BankManagement.Entities;
using BankManagement.Entities.Enums;
using BankManagement.Entities.Exceptions;

namespace BankManagement.Business.Services;

/// <summary>
/// Kredi yaşam döngüsü: başvuru → (AI risk değerlendirmesi) → onay + kullandırım / ret → taksit ödemeleri → kapanış.
/// </summary>
public class LoanService
{
    private readonly IUnitOfWork _uow;
    private readonly TransactionService _transactions;
    private readonly IInstallmentCalculator _calculator;
    private readonly ILoanRiskScorer _riskScorer;
    private readonly AuditService _audit;

    public LoanService(IUnitOfWork uow, TransactionService transactions, IInstallmentCalculator calculator,
                       ILoanRiskScorer riskScorer, AuditService audit)
    {
        _uow = uow;
        _transactions = transactions;
        _calculator = calculator;
        _riskScorer = riskScorer;
        _audit = audit;
    }

    /// <summary>Kredi başvurusu oluşturur (durum: Pending). Faiz oranı ürün tanımından kopyalanır.</summary>
    public Loan Apply(long customerId, long loanTypeId, long accountId, decimal amount, int termMonths)
    {
        SessionContext.EnsureRole(RoleNames.CustomerRep, RoleNames.BranchManager);

        var customer = _uow.Customers.GetById(customerId) ?? throw new EntityNotFoundException("Müşteri", customerId);
        customer.EnsureCanTransact();

        var loanType = _uow.Repository<LoanType>().GetById(loanTypeId) ?? throw new EntityNotFoundException("Kredi türü", loanTypeId);
        if (!loanType.IsActive)
            throw new InvalidStateException("Passive", $"'{loanType.Name}' ürünü satışa kapalı.");
        if (decimal.Round(amount, 2) != amount)
            throw new ValidationException("Tutar en fazla 2 ondalık basamak içerebilir.");
        if (!loanType.Accepts(amount, termMonths))
            throw new ValidationException(
                $"{loanType.Name} için tutar {loanType.MinAmount:N2}-{loanType.MaxAmount:N2} TL, " +
                $"vade {loanType.MinTermMonths}-{loanType.MaxTermMonths} ay aralığında olmalıdır.");

        var account = _uow.Accounts.GetById(accountId) ?? throw new EntityNotFoundException("Hesap", accountId);
        if (account.CustomerId != customer.Id)
            throw new ValidationException("Kullandırım hesabı başvuru sahibine ait olmalıdır.");
        if (account.CurrencyCode != BankSettings.DefaultCurrency)
            throw new CurrencyMismatchException(BankSettings.DefaultCurrency, account.CurrencyCode);
        account.EnsureActive();

        var schedule = PreviewScheduleInternal(amount, loanType.MonthlyInterestRate, termMonths);

        var loan = new Loan
        {
            CustomerId = customer.Id,
            LoanTypeId = loanType.Id,
            DisbursementAccountId = account.Id,
            PrincipalAmount = amount,
            MonthlyInterestRate = loanType.MonthlyInterestRate,
            TermMonths = termMonths,
            MonthlyPayment = schedule[0].TotalAmount,
            TotalRepayment = schedule.Sum(i => i.TotalAmount),
            CreatedByUserId = SessionContext.RequireUser().Id
        };

        _uow.Loans.Add(loan);
        _uow.SaveChanges();
        return loan;
    }

    /// <summary>Başvuru öncesi ödeme planı önizlemesi (kaydedilmez).</summary>
    public IReadOnlyList<LoanInstallment> PreviewSchedule(decimal amount, decimal monthlyRate, int termMonths)
    {
        SessionContext.RequireUser();
        return PreviewScheduleInternal(amount, monthlyRate, termMonths);
    }

    /// <summary>Bekleyen başvuru için risk değerlendirmesi üretir ve kaydeder.</summary>
    public async Task<LoanRiskAssessment> AssessRisk(long loanId)
    {
        SessionContext.EnsureRole(RoleNames.CustomerRep, RoleNames.BranchManager);
        var loan = GetWithInstallments(loanId);
        if (loan.Status != LoanStatus.Pending)
            throw new InvalidStateException(loan.Status.ToString(), "Risk değerlendirmesi yalnızca bekleyen başvurular için yapılır.");

        var customer = _uow.Customers.GetById(loan.CustomerId) ?? throw new EntityNotFoundException("Müşteri", loan.CustomerId);
        _ = _uow.Loans.GetByCustomer(customer.Id); // müşterinin diğer kredileri + taksitleri (customer.Loans'a bağlanır)

        var assessment = await _riskScorer.Assess(loan, customer).ConfigureAwait(false);
        assessment.LoanId = loan.Id;
        assessment.RequestedByUserId = SessionContext.RequireUser().Id;
        if (assessment.Explanation is { Length: > 4000 })
            assessment.Explanation = assessment.Explanation[..4000];

        _uow.Repository<LoanRiskAssessment>().Add(assessment);
        _uow.SaveChanges();

        _audit.Log(AuditAction.AiQuery, nameof(Loan), loan.Id.ToString(),
            newValues: new { assessment.ModelName, assessment.RiskScore, assessment.RiskLevel, assessment.Recommendation });
        return assessment;
    }

    /// <summary>Başvuruyu onaylar: ödeme planını oluşturur ve anaparayı hesaba yatırır (tek transaction).</summary>
    public Loan Approve(long loanId)
    {
        SessionContext.EnsureRole(RoleNames.BranchManager);
        var loan = GetWithInstallments(loanId);

        if (loan.Status != LoanStatus.Pending)
            throw new InvalidStateException(loan.Status.ToString(), $"Yalnızca bekleyen başvurular onaylanabilir (durum: {loan.Status}).");

        // Dört göz ilkesi: başvuruyu giren kişi kendi başvurusunu onaylayamaz (Admin hariç).
        var user = SessionContext.RequireUser();
        if (loan.CreatedByUserId == user.Id && !user.IsInRole(RoleNames.Admin))
            throw new InvalidStateException(loan.Status.ToString(), "Kendi girdiğiniz kredi başvurusunu onaylayamazsınız.");

        var schedule = _calculator.Calculate(loan.PrincipalAmount, loan.MonthlyInterestRate, loan.TermMonths,
                                             DateOnly.FromDateTime(DateTime.Today).AddMonths(1));
        var tx = _transactions.DisburseLoan(loan, schedule);

        _audit.Log(AuditAction.Approve, nameof(Loan), loan.Id.ToString(),
            oldValues: new { Status = LoanStatus.Pending },
            newValues: new { loan.Status, Disbursement = tx.ReferenceNo, loan.PrincipalAmount });
        return loan;
    }

    public Loan Reject(long loanId, string reason)
    {
        SessionContext.EnsureRole(RoleNames.BranchManager);
        var loan = GetWithInstallments(loanId);
        loan.Reject(SessionContext.CurrentUserIn(_uow), reason);
        _uow.SaveChanges();

        _audit.Log(AuditAction.Reject, nameof(Loan), loan.Id.ToString(),
            oldValues: new { Status = LoanStatus.Pending },
            newValues: new { loan.Status, loan.RejectionReason });
        return loan;
    }

    /// <summary>Taksidi kredinin bağlı olduğu hesaptan tahsil eder; son taksitte kredi kapanır.</summary>
    public Transaction PayInstallment(long installmentId)
    {
        SessionContext.EnsureRole(RoleNames.Teller, RoleNames.BranchManager);
        var installment = _uow.Repository<LoanInstallment>().GetById(installmentId)
                          ?? throw new EntityNotFoundException("Taksit", installmentId);
        _ = GetWithInstallments(installment.LoanId); // kredi ve tüm taksitleri (sıra kontrolü için)
        return _transactions.PayLoanInstallment(installment);
    }

    public IReadOnlyList<LoanInstallment> GetOverdueInstallments()
    {
        SessionContext.RequireUser();
        return _uow.Loans.GetOverdueInstallments(DateOnly.FromDateTime(DateTime.Today));
    }

    public Loan GetWithInstallments(long loanId)
    {
        SessionContext.RequireUser();
        return _uow.Loans.GetWithInstallments(loanId) ?? throw new EntityNotFoundException("Kredi", loanId);
    }

    public IReadOnlyList<Loan> GetByCustomer(long customerId)
    {
        SessionContext.RequireUser();
        return _uow.Loans.GetByCustomer(customerId);
    }

    public IReadOnlyList<Loan> GetPending()
    {
        SessionContext.RequireUser();
        return _uow.Loans.Find(l => l.Status == LoanStatus.Pending);
    }

    private IReadOnlyList<LoanInstallment> PreviewScheduleInternal(decimal amount, decimal monthlyRate, int termMonths) =>
        _calculator.Calculate(amount, monthlyRate, termMonths, DateOnly.FromDateTime(DateTime.Today).AddMonths(1));
}
