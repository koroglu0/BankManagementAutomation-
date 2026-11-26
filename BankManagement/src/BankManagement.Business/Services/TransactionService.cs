using BankManagement.Business.Operations;
using BankManagement.Business.Security;
using BankManagement.DataAccess;
using BankManagement.Entities;
using BankManagement.Entities.Enums;
using BankManagement.Entities.Exceptions;

namespace BankManagement.Business.Services;

/// <summary>
/// Tüm para hareketlerinin tek giriş noktası. Her işlem:
/// transaction başlat → ilgili hesapları FOR UPDATE ile kilitle → BankOperation.Execute → commit.
/// Hata olursa geri alınır ve bellekteki değişiklikler temizlenir.
/// </summary>
public class TransactionService
{
    private readonly IUnitOfWork _uow;

    public TransactionService(IUnitOfWork uow)
    {
        _uow = uow;
    }

    public Transaction Deposit(long accountId, decimal amount, string? description)
    {
        SessionContext.EnsureRole(RoleNames.Teller, RoleNames.BranchManager);
        return Run(() => new DepositOperation(_uow, Lock(accountId), amount, CurrentUser(), description));
    }

    public Transaction Withdraw(long accountId, decimal amount, string? description)
    {
        SessionContext.EnsureRole(RoleNames.Teller, RoleNames.BranchManager);
        return Run(() => new WithdrawalOperation(_uow, Lock(accountId), amount, CurrentUser(), description));
    }

    public Transaction Transfer(long fromAccountId, string toIban, decimal amount, string? description)
    {
        SessionContext.EnsureRole(RoleNames.Teller, RoleNames.BranchManager);
        if (string.IsNullOrWhiteSpace(toIban))
            throw new ValidationException("Alıcı IBAN zorunludur.");

        var normalized = Validation.IbanHelper.Normalize(toIban);
        if (!Validation.IbanHelper.IsValid(normalized))
            throw new ValidationException("Alıcı IBAN geçersiz.");

        return Run(() =>
        {
            var target = _uow.Accounts.GetByIban(normalized)
                         ?? throw new EntityNotFoundException("Alıcı hesap", normalized);

            // Kilitlenme (deadlock) olmaması için hesaplar her zaman Id sırasıyla kilitlenir.
            var (first, second) = fromAccountId < target.Id ? (fromAccountId, target.Id) : (target.Id, fromAccountId);
            var a = Lock(first);
            var b = first == second ? a : Lock(second);
            var source = a.Id == fromAccountId ? a : b;
            var destination = a.Id == fromAccountId ? b : a;

            return new TransferOperation(_uow, source, destination, amount, CurrentUser(), description);
        });
    }

    /// <summary>İşlemi ters kayıtla iptal eder (yalnızca şube müdürü).</summary>
    public Transaction Reverse(long transactionId, string? reason = null)
    {
        SessionContext.EnsureRole(RoleNames.BranchManager);
        return Run(() =>
        {
            var original = _uow.Transactions.GetById(transactionId)
                           ?? throw new EntityNotFoundException("İşlem", transactionId);

            foreach (var accountId in original.Movements.Select(m => m.AccountId).Distinct().Order())
                Lock(accountId);

            return new ReversalOperation(_uow, original, CurrentUser(), reason);
        });
    }

    /// <summary>Vadesi dolmuş vadeli hesabın faizini öder.</summary>
    public Transaction PayoutInterest(long accountId)
    {
        SessionContext.EnsureRole(RoleNames.Teller, RoleNames.BranchManager);
        return Run(() =>
        {
            if (Lock(accountId) is not SavingsAccount savings)
                throw new InvalidStateException("Checking", "Faiz ödemesi yalnızca vadeli hesaplara yapılır.");
            if (!savings.IsMatured)
                throw new MaturityNotReachedException(savings.MaturityDate);
            if (savings.CalculateInterest(DateOnly.FromDateTime(DateTime.Today)) <= 0)
                throw new InvalidStateException("NoInterest", "Ödenecek faiz tutarı bulunmuyor.");

            return new InterestPayoutOperation(_uow, savings, CurrentUser());
        });
    }

    /// <summary>LoanService tarafından çağrılır: krediyi onaylar ve anaparayı hesaba yatırır.</summary>
    public Transaction DisburseLoan(Loan loan, IReadOnlyList<LoanInstallment> schedule)
    {
        SessionContext.EnsureRole(RoleNames.BranchManager);
        return Run(() => new LoanDisbursementOperation(_uow, loan, Lock(loan.DisbursementAccountId), schedule, CurrentUser()));
    }

    /// <summary>LoanService tarafından çağrılır: taksiti kredinin hesabından tahsil eder.</summary>
    public Transaction PayLoanInstallment(LoanInstallment installment)
    {
        SessionContext.EnsureRole(RoleNames.Teller, RoleNames.BranchManager);
        return Run(() => new LoanPaymentOperation(_uow, installment, Lock(installment.Loan.DisbursementAccountId), CurrentUser()));
    }

    public Transaction GetByReferenceNo(string referenceNo)
    {
        SessionContext.RequireUser();
        return _uow.Transactions.GetByReferenceNo(referenceNo)
               ?? throw new EntityNotFoundException("İşlem", referenceNo);
    }

    public IReadOnlyList<Transaction> GetRecent(DateTime fromUtc, DateTime toUtc, TransactionType? type = null)
    {
        SessionContext.RequireUser();
        var query = _uow.Transactions.Query().Where(t => t.CreatedAt >= fromUtc && t.CreatedAt < toUtc);
        if (type is not null) query = query.Where(t => t.TransactionType == type);
        return query.OrderByDescending(t => t.CreatedAt).Take(1000).ToList();
    }

    /// <summary>Operasyonu tek veritabanı transaction'ı içinde oluşturur ve çalıştırır.</summary>
    private Transaction Run(Func<BankOperation> createOperation)
    {
        _uow.BeginTransaction();
        try
        {
            var operation = createOperation();
            var transaction = operation.Execute();
            _uow.Commit();
            return transaction;
        }
        catch
        {
            _uow.Rollback();
            throw;
        }
    }

    private Account Lock(long accountId) =>
        _uow.Accounts.GetForUpdate(accountId) ?? throw new EntityNotFoundException("Hesap", accountId);

    private User CurrentUser() => SessionContext.CurrentUserIn(_uow);
}
