using BankManagement.DataAccess;
using BankManagement.Entities;
using BankManagement.Entities.Enums;
using BankManagement.Entities.Exceptions;

namespace BankManagement.Business.Operations;

/// <summary>Para yatırma.</summary>
public sealed class DepositOperation : BankOperation
{
    private readonly Account _account;

    public DepositOperation(IUnitOfWork uow, Account account, decimal amount, User performedBy, string? description)
        : base(uow, amount, performedBy, description)
    {
        _account = account;
    }

    protected override TransactionType Type => TransactionType.Deposit;
    protected override string CurrencyCode => _account.CurrencyCode;

    protected override void Validate()
    {
        _account.EnsureActive();
        _account.Customer.EnsureCanTransact();
    }

    protected override void Apply(Transaction tx) => tx.AddMovement(_account, MovementDirection.Credit, Amount);

    protected override string? Describe() => base.Describe() ?? "Para yatırma";
}

/// <summary>Para çekme (günlük limit kontrollü).</summary>
public sealed class WithdrawalOperation : BankOperation
{
    private readonly Account _account;

    public WithdrawalOperation(IUnitOfWork uow, Account account, decimal amount, User performedBy, string? description)
        : base(uow, amount, performedBy, description)
    {
        _account = account;
    }

    protected override TransactionType Type => TransactionType.Withdrawal;
    protected override string CurrencyCode => _account.CurrencyCode;

    protected override void Validate()
    {
        _account.EnsureActive();
        _account.Customer.EnsureCanTransact();

        var today = Uow.Transactions.GetDailyTotal(_account.Id, TransactionType.Withdrawal, DateOnly.FromDateTime(DateTime.Today));
        if (today + Amount > BankSettings.DailyWithdrawalLimit)
            throw new LimitExceededException(BankSettings.DailyWithdrawalLimit, today + Amount,
                $"Günlük para çekme limiti ({BankSettings.DailyWithdrawalLimit:N2} {_account.CurrencyCode}) aşılıyor. Bugün çekilen: {today:N2}.");
        // Bakiye / vade kontrolü Account.Withdraw içinde yapılır.
    }

    protected override void Apply(Transaction tx) => tx.AddMovement(_account, MovementDirection.Debit, Amount);

    protected override string? Describe() => base.Describe() ?? "Para çekme";
}

/// <summary>Havale / EFT (banka içi): kaynaktan Debit, hedefe Credit.</summary>
public sealed class TransferOperation : BankOperation
{
    private readonly Account _source;
    private readonly Account _target;

    public TransferOperation(IUnitOfWork uow, Account source, Account target, decimal amount, User performedBy, string? description)
        : base(uow, amount, performedBy, description)
    {
        _source = source;
        _target = target;
    }

    protected override TransactionType Type => TransactionType.Transfer;
    protected override string CurrencyCode => _source.CurrencyCode;

    protected override void Validate()
    {
        if (_source.Id == _target.Id)
            throw new ValidationException("Kaynak ve hedef hesap aynı olamaz.");
        if (_source.CurrencyCode != _target.CurrencyCode)
            throw new CurrencyMismatchException(_source.CurrencyCode, _target.CurrencyCode);

        _source.EnsureActive();
        _target.EnsureActive();
        _source.Customer.EnsureCanTransact();
        if (_target.Customer.Status == CustomerStatus.Blocked)
            throw new InvalidStateException(_target.Customer.Status.ToString(), "Alıcı müşteri bloke durumda; havale yapılamaz.");

        var today = Uow.Transactions.GetDailyTotal(_source.Id, TransactionType.Transfer, DateOnly.FromDateTime(DateTime.Today));
        if (today + Amount > BankSettings.DailyTransferLimit)
            throw new LimitExceededException(BankSettings.DailyTransferLimit, today + Amount,
                $"Günlük havale limiti ({BankSettings.DailyTransferLimit:N2} {_source.CurrencyCode}) aşılıyor. Bugün gönderilen: {today:N2}.");
    }

    protected override void Apply(Transaction tx)
    {
        tx.AddMovement(_source, MovementDirection.Debit, Amount);
        tx.AddMovement(_target, MovementDirection.Credit, Amount);
    }

    protected override string? Describe() => base.Describe() ?? $"Havale: {_target.Customer.DisplayName}";
}

/// <summary>Kredi kullandırımı: krediyi onaylar ve anaparayı müşterinin hesabına yatırır.</summary>
public sealed class LoanDisbursementOperation : BankOperation
{
    private readonly Loan _loan;
    private readonly Account _account;
    private readonly IReadOnlyList<LoanInstallment> _schedule;

    public LoanDisbursementOperation(IUnitOfWork uow, Loan loan, Account account, IReadOnlyList<LoanInstallment> schedule, User performedBy)
        : base(uow, loan.PrincipalAmount, performedBy, null, TransactionChannel.System)
    {
        _loan = loan;
        _account = account;
        _schedule = schedule;
    }

    protected override TransactionType Type => TransactionType.LoanDisbursement;
    protected override string CurrencyCode => _account.CurrencyCode;

    protected override void Validate()
    {
        if (_loan.Status != LoanStatus.Pending)
            throw new InvalidStateException(_loan.Status.ToString(), "Yalnızca bekleyen başvurular kullandırılabilir.");
        if (_account.Id != _loan.DisbursementAccountId)
            throw new InvalidStateException(_loan.Status.ToString(), "Kullandırım hesabı başvurudaki hesapla uyuşmuyor.");
        if (_account.CurrencyCode != BankSettings.DefaultCurrency)
            throw new CurrencyMismatchException(BankSettings.DefaultCurrency, _account.CurrencyCode);

        _account.EnsureActive();
        _account.Customer.EnsureCanTransact();
    }

    protected override void Apply(Transaction tx)
    {
        _loan.Approve(PerformedBy, _schedule);
        tx.AddMovement(_account, MovementDirection.Credit, Amount);
    }

    protected override string? Describe() => $"Kredi kullandırımı: {_loan.LoanNo}";
}

/// <summary>Taksit ödemesi: tutar kullandırım hesabından tahsil edilir; son taksitte kredi kapanır.</summary>
public sealed class LoanPaymentOperation : BankOperation
{
    private readonly LoanInstallment _installment;
    private readonly Account _account;

    public LoanPaymentOperation(IUnitOfWork uow, LoanInstallment installment, Account account, User performedBy)
        : base(uow, installment.TotalAmount, performedBy, null)
    {
        _installment = installment;
        _account = account;
    }

    protected override TransactionType Type => TransactionType.LoanPayment;
    protected override string CurrencyCode => _account.CurrencyCode;

    protected override void Validate()
    {
        var loan = _installment.Loan;
        if (loan.Status != LoanStatus.Active)
            throw new InvalidStateException(loan.Status.ToString(), $"{loan.LoanNo} numaralı kredi aktif değil.");
        if (_installment.IsPaid)
            throw new InvalidStateException("Paid", $"{_installment.InstallmentNo}. taksit zaten ödenmiş.");

        var next = loan.NextUnpaidInstallment();
        if (next is null || next.Id != _installment.Id)
            throw new InvalidStateException("OutOfOrder", $"Taksitler sırayla ödenmelidir. Sıradaki taksit: {next?.InstallmentNo}.");
        if (_account.Id != loan.DisbursementAccountId)
            throw new InvalidStateException(loan.Status.ToString(), "Tahsilat hesabı kredinin bağlı olduğu hesap olmalıdır.");

        _account.EnsureActive();
    }

    protected override void Apply(Transaction tx)
    {
        tx.AddMovement(_account, MovementDirection.Debit, Amount);
        _installment.MarkPaid(tx);
        _installment.Loan.CloseIfFullyPaid();
    }

    protected override string? Describe() => $"Kredi taksit ödemesi: {_installment.Loan.LoanNo} / {_installment.InstallmentNo}. taksit";
}

/// <summary>Vadeli hesap faiz ödemesi (vade sonunda bir kez).</summary>
public sealed class InterestPayoutOperation : BankOperation
{
    private readonly SavingsAccount _account;

    public InterestPayoutOperation(IUnitOfWork uow, SavingsAccount account, User performedBy)
        : base(uow, account.CalculateInterest(DateOnly.FromDateTime(DateTime.Today)), performedBy, null, TransactionChannel.System)
    {
        _account = account;
    }

    protected override TransactionType Type => TransactionType.Interest;
    protected override string CurrencyCode => _account.CurrencyCode;

    protected override void Validate()
    {
        _account.EnsureActive();
        if (!_account.IsMatured)
            throw new MaturityNotReachedException(_account.MaturityDate);

        var alreadyPaid = Uow.Repository<AccountMovement>().Any(m =>
            m.AccountId == _account.Id &&
            m.Transaction.TransactionType == TransactionType.Interest &&
            m.Transaction.Status == TransactionStatus.Completed);
        if (alreadyPaid)
            throw new InvalidStateException("InterestPaid", "Bu vadeli hesabın faizi daha önce ödenmiş.");
    }

    protected override void Apply(Transaction tx) => tx.AddMovement(_account, MovementDirection.Credit, Amount);

    protected override string? Describe() =>
        $"Vade sonu faiz ödemesi (%{_account.InterestRate:0.###}, vade {_account.MaturityDate:dd.MM.yyyy})";
}

/// <summary>İşlem iptali: orijinal işlemin her hareketini ters yönde uygular.</summary>
public sealed class ReversalOperation : BankOperation
{
    private readonly Transaction _original;

    public ReversalOperation(IUnitOfWork uow, Transaction original, User performedBy, string? description)
        : base(uow, original.Amount, performedBy, description)
    {
        _original = original;
    }

    protected override TransactionType Type => TransactionType.Reversal;
    protected override string CurrencyCode => _original.CurrencyCode;

    protected override void Validate()
    {
        if (!_original.IsReversible)
            throw new InvalidStateException(_original.Status.ToString(),
                $"{_original.ReferenceNo} numaralı işlem iptal edilemez (tip: {_original.TransactionType}, durum: {_original.Status}).");
        if (_original.Movements.Count == 0)
            throw new InvalidStateException(_original.Status.ToString(), "İşlemin hesap hareketleri yüklenemedi.");
    }

    protected override void Apply(Transaction tx)
    {
        tx.ReversalOf = _original;
        tx.ReversalOfTransactionId = _original.Id;

        foreach (var movement in _original.Movements.OrderBy(m => m.Direction == MovementDirection.Credit ? 0 : 1))
        {
            // Önce giriş yapılmış hesaplardan geri al (bakiye yetersizliği erken ortaya çıksın).
            var opposite = movement.Direction == MovementDirection.Credit ? MovementDirection.Debit : MovementDirection.Credit;
            tx.AddMovement(movement.Account, opposite, movement.Amount);
        }

        _original.MarkReversed();
    }

    protected override string? Describe() => base.Describe() ?? $"İptal: {_original.ReferenceNo}";
}
