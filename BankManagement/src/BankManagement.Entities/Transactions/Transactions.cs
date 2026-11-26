using BankManagement.Entities.Enums;
using BankManagement.Entities.Exceptions;

namespace BankManagement.Entities;

/// <summary>
/// Finansal işlem başlığı ("ne oldu?"). Silinmez, yalnızca durumu Reversed yapılabilir;
/// iptal ters kayıtla (<see cref="TransactionType.Reversal"/>) gerçekleşir.
/// </summary>
public class Transaction : BaseEntity
{
    /// <summary>Veritabanında otomatik üretilir (TXyyyyMMdd########).</summary>
    public string ReferenceNo { get; set; } = null!;

    public TransactionType TransactionType { get; set; }
    public decimal Amount { get; set; }
    public string CurrencyCode { get; set; } = null!;
    public string? Description { get; set; }
    public TransactionChannel Channel { get; set; } = TransactionChannel.Branch;
    public TransactionStatus Status { get; set; } = TransactionStatus.Completed;

    public long? ReversalOfTransactionId { get; set; }
    public Transaction? ReversalOf { get; set; }

    public long PerformedByUserId { get; set; }
    public User PerformedBy { get; set; } = null!;

    /// <summary>Hesaplara yansıyan hareketler (1..2; havale = 1 Debit + 1 Credit).</summary>
    public ICollection<AccountMovement> Movements { get; set; } = new List<AccountMovement>();

    /// <summary>Yalnızca tamamlanmış yatırma, çekme, havale ve faiz işlemleri iptal edilebilir.</summary>
    public bool IsReversible =>
        Status == TransactionStatus.Completed &&
        TransactionType is TransactionType.Deposit or TransactionType.Withdrawal
                        or TransactionType.Transfer or TransactionType.Interest;

    /// <summary>
    /// Hesaba hareketi uygular (bakiyeyi değiştirir) ve hareket satırını ekler.
    /// Debit: hesaptan çıkış, Credit: hesaba giriş.
    /// </summary>
    public AccountMovement AddMovement(Account account, MovementDirection direction, decimal amount)
    {
        ArgumentNullException.ThrowIfNull(account);
        if (Movements.Any(m => ReferenceEquals(m.Account, account) || (account.Id != 0 && m.AccountId == account.Id)))
            throw new InvalidStateException(Status.ToString(), "Bir işlem aynı hesaba yalnızca bir kez dokunabilir.");

        if (direction == MovementDirection.Credit)
            account.Deposit(amount);
        else
            account.Withdraw(amount);

        var movement = new AccountMovement
        {
            Transaction = this,
            Account = account,
            AccountId = account.Id,
            Direction = direction,
            Amount = amount,
            BalanceAfter = account.Balance,
            CreatedAt = DateTime.UtcNow
        };
        Movements.Add(movement);
        return movement;
    }

    public void MarkReversed()
    {
        if (!IsReversible)
            throw new InvalidStateException(Status.ToString(),
                $"{ReferenceNo} numaralı işlem iptal edilemez (tip: {TransactionType}, durum: {Status}).");
        Status = TransactionStatus.Reversed;
    }

    public override string ToString() => $"{ReferenceNo} {TransactionType} {Amount:N2} {CurrencyCode}";
}

/// <summary>Hesap hareketi / ekstre satırı. Append-only.</summary>
public class AccountMovement : BaseEntity
{
    public long TransactionId { get; set; }
    public Transaction Transaction { get; set; } = null!;

    public long AccountId { get; set; }
    public Account Account { get; set; } = null!;

    public MovementDirection Direction { get; set; }
    public decimal Amount { get; set; }
    public decimal BalanceAfter { get; set; }

    /// <summary>Credit için +, Debit için − tutar.</summary>
    public decimal SignedAmount => Direction == MovementDirection.Credit ? Amount : -Amount;
}
