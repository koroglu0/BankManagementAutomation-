using BankManagement.Entities.Enums;
using BankManagement.Entities.Exceptions;
using BankManagement.Entities.Interfaces;

namespace BankManagement.Entities;

public class Currency
{
    /// <summary>ISO 4217 kodu (doğal anahtar), ör. "TRY".</summary>
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string Symbol { get; set; } = null!;
    public bool IsActive { get; set; } = true;

    public override string ToString() => $"{Code} ({Symbol})";
}

/// <summary>
/// Banka hesabı (soyut). Table-Per-Hierarchy: account_type = Checking | Savings.
/// Bakiye yalnızca <see cref="Deposit"/> / <see cref="Withdraw"/> ile değişir;
/// bunlar da işlem katmanında <see cref="Transaction.AddMovement"/> üzerinden çağrılır.
/// </summary>
public abstract class Account : AuditableEntity
{
    public string AccountNo { get; set; } = null!;
    public string Iban { get; set; } = null!;

    public long CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;

    public long BranchId { get; set; }
    public Branch Branch { get; set; } = null!;

    public string CurrencyCode { get; set; } = "TRY";
    public Currency Currency { get; set; } = null!;

    public decimal Balance { get; protected set; }

    public AccountStatus Status { get; set; } = AccountStatus.Active;

    public long OpenedByUserId { get; set; }
    public User OpenedBy { get; set; } = null!;

    public DateTime? ClosedAt { get; set; }

    public ICollection<AccountMovement> Movements { get; set; } = new List<AccountMovement>();

    /// <summary>Şu an çekilebilecek azami tutar.</summary>
    public abstract decimal AvailableBalance { get; }

    public void Deposit(decimal amount)
    {
        EnsurePositive(amount);
        EnsureActive();
        Balance += amount;
    }

    public void Withdraw(decimal amount)
    {
        EnsurePositive(amount);
        EnsureActive();
        EnsureCanWithdraw(amount);
        Balance -= amount;
    }

    protected abstract bool CanWithdraw(decimal amount);

    /// <summary>Çekim yapılamıyorsa uygun iş kuralı istisnasını fırlatır.</summary>
    protected virtual void EnsureCanWithdraw(decimal amount)
    {
        if (!CanWithdraw(amount))
            throw new InsufficientFundsException(amount, AvailableBalance);
    }

    public void Freeze()
    {
        if (Status != AccountStatus.Active)
            throw new InvalidStateException(Status.ToString(), "Yalnızca aktif hesaplar dondurulabilir.");
        Status = AccountStatus.Frozen;
    }

    public void Unfreeze()
    {
        if (Status != AccountStatus.Frozen)
            throw new InvalidStateException(Status.ToString(), "Yalnızca dondurulmuş hesaplar çözülebilir.");
        Status = AccountStatus.Active;
    }

    public void Close()
    {
        if (Status == AccountStatus.Closed)
            throw new InvalidStateException(Status.ToString(), "Hesap zaten kapalı.");
        if (Balance != 0)
            throw new InvalidStateException(Status.ToString(),
                $"Bakiyesi sıfır olmayan hesap kapatılamaz (bakiye: {Balance:N2} {CurrencyCode}).");
        Status = AccountStatus.Closed;
        ClosedAt = DateTime.UtcNow;
    }

    public void EnsureActive()
    {
        if (Status != AccountStatus.Active)
            throw new AccountNotActiveException(Iban, Status);
    }

    private static void EnsurePositive(decimal amount)
    {
        if (amount <= 0)
            throw new ValidationException("Tutar sıfırdan büyük olmalıdır.");
        if (decimal.Round(amount, 2) != amount)
            throw new ValidationException("Tutar en fazla 2 ondalık basamak içerebilir.");
    }

    public override string ToString() => $"{Iban} ({CurrencyCode})";
}

/// <summary>Vadesiz hesap: ek hesap (overdraft) limiti kadar eksiye düşebilir.</summary>
public class CheckingAccount : Account
{
    public decimal OverdraftLimit { get; private set; }

    public override decimal AvailableBalance => Balance + OverdraftLimit;

    protected override bool CanWithdraw(decimal amount) => amount <= AvailableBalance;

    public void SetOverdraftLimit(decimal limit)
    {
        if (limit < 0)
            throw new ValidationException("Ek hesap limiti negatif olamaz.");
        if (Balance < -limit)
            throw new InvalidStateException(Status.ToString(),
                $"Mevcut eksi bakiye ({Balance:N2}) yeni limitten büyük; limit düşürülemez.");
        OverdraftLimit = limit;
    }
}

/// <summary>Vadeli hesap: vade dolmadan para çekilemez; vade sonunda faiz ödenir.</summary>
public class SavingsAccount : Account, IInterestBearing
{
    /// <summary>Yıllık faiz oranı (%).</summary>
    public decimal InterestRate { get; set; }

    public DateOnly MaturityDate { get; set; }

    public bool IsMatured => DateOnly.FromDateTime(DateTime.Today) >= MaturityDate;

    public override decimal AvailableBalance => IsMatured ? Balance : 0m;

    protected override bool CanWithdraw(decimal amount) => IsMatured && amount <= Balance;

    protected override void EnsureCanWithdraw(decimal amount)
    {
        if (!IsMatured)
            throw new MaturityNotReachedException(MaturityDate);
        base.EnsureCanWithdraw(amount);
    }

    /// <summary>
    /// Basit faiz: anapara × yıllık oran × gün / 365.
    /// Gün sayısı hesabın açılışından vade tarihine (veya daha erkense <paramref name="asOf"/>'a) kadardır.
    /// </summary>
    public decimal CalculateInterest(DateOnly asOf)
    {
        var opened = DateOnly.FromDateTime(CreatedAt == default ? DateTime.Today : CreatedAt.ToLocalTime());
        var end = asOf < MaturityDate ? asOf : MaturityDate;
        var days = end.DayNumber - opened.DayNumber;
        if (days <= 0 || Balance <= 0 || InterestRate <= 0) return 0m;

        var interest = Balance * (InterestRate / 100m) * days / 365m;
        return decimal.Round(interest, 2, MidpointRounding.AwayFromZero);
    }
}
