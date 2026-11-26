using BankManagement.Entities.Enums;
using BankManagement.Entities.Exceptions;

namespace BankManagement.Entities;

/// <summary>
/// Kart (soyut). Table-Per-Hierarchy: card_type = Debit | Credit.
/// Güvenlik gereği CVV / PIN saklanmaz.
/// </summary>
public abstract class Card : AuditableEntity
{
    public string CardNo { get; set; } = null!;

    public long CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;

    public string HolderName { get; set; } = null!;
    public DateOnly ExpiryDate { get; set; }
    public CardStatus Status { get; set; } = CardStatus.Active;

    /// <summary>Ekranda gösterilecek maskeli numara: 4543 **** **** 1234.</summary>
    public string MaskedNumber =>
        string.IsNullOrEmpty(CardNo) || CardNo.Length < 16
            ? CardNo
            : $"{CardNo[..4]} **** **** {CardNo[12..]}";

    public bool IsExpired => DateOnly.FromDateTime(DateTime.Today) > ExpiryDate;

    public void Block()
    {
        if (Status is CardStatus.Cancelled or CardStatus.Expired)
            throw new InvalidStateException(Status.ToString(), "İptal edilmiş / süresi dolmuş kart bloke edilemez.");
        Status = CardStatus.Blocked;
    }

    public void Activate()
    {
        if (Status == CardStatus.Cancelled)
            throw new InvalidStateException(Status.ToString(), "İptal edilmiş kart yeniden aktifleştirilemez.");
        if (IsExpired)
        {
            Status = CardStatus.Expired;
            throw new InvalidStateException(Status.ToString(), "Süresi dolmuş kart aktifleştirilemez.");
        }
        Status = CardStatus.Active;
    }

    public virtual void Cancel()
    {
        if (Status == CardStatus.Cancelled)
            throw new InvalidStateException(Status.ToString(), "Kart zaten iptal edilmiş.");
        Status = CardStatus.Cancelled;
    }

    /// <summary>Kartla verilen tutarda harcama yapılabilir mi?</summary>
    public abstract bool CanSpend(decimal amount);

    protected bool IsUsable => Status == CardStatus.Active && !IsExpired;
}

/// <summary>Banka kartı: bir hesaba bağlıdır, günlük harcama limiti vardır.</summary>
public class DebitCard : Card
{
    public long AccountId { get; set; }
    public Account Account { get; set; } = null!;

    public decimal DailyLimit { get; set; }

    public override bool CanSpend(decimal amount) =>
        IsUsable && amount > 0 && amount <= DailyLimit &&
        Account is not null && Account.Status == AccountStatus.Active && amount <= Account.AvailableBalance;
}

/// <summary>Kredi kartı: limit ve güncel borç.</summary>
public class CreditCard : Card
{
    public decimal CreditLimit { get; set; }
    public decimal CurrentDebt { get; set; }

    public decimal AvailableLimit => CreditLimit - CurrentDebt;

    public override bool CanSpend(decimal amount) => IsUsable && amount > 0 && amount <= AvailableLimit;

    public void ChangeLimit(decimal limit)
    {
        if (limit <= 0)
            throw new ValidationException("Kart limiti sıfırdan büyük olmalıdır.");
        if (limit < CurrentDebt)
            throw new LimitExceededException(limit, CurrentDebt,
                $"Yeni limit ({limit:N2}) mevcut borçtan ({CurrentDebt:N2}) küçük olamaz.");
        CreditLimit = limit;
    }

    public override void Cancel()
    {
        if (CurrentDebt > 0)
            throw new InvalidStateException(Status.ToString(),
                $"Borcu olan kredi kartı iptal edilemez (borç: {CurrentDebt:N2}).");
        base.Cancel();
    }
}
