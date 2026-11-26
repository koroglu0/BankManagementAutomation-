using BankManagement.DataAccess;
using BankManagement.Entities;
using BankManagement.Entities.Enums;
using BankManagement.Entities.Exceptions;

namespace BankManagement.Business.Operations;

/// <summary>
/// Para hareketi şablonu (Template Method): Validate → Apply → kaydet.
/// Alt sınıflar yalnızca doğrulamayı ve hesaplara yansıtmayı tanımlar; işlem başlığının
/// oluşturulması ve kaydı burada tek yerde yapılır.
/// Not: Execute, çağıran tarafın (TransactionService) açtığı veritabanı transaction'ı içinde
/// ve ilgili hesap satırları FOR UPDATE ile kilitlendikten sonra çağrılmalıdır.
/// </summary>
public abstract class BankOperation
{
    protected BankOperation(IUnitOfWork uow, decimal amount, User performedBy, string? description,
                            TransactionChannel channel = TransactionChannel.Branch)
    {
        Uow = uow;
        Amount = amount;
        PerformedBy = performedBy;
        Description = description;
        Channel = channel;
    }

    protected IUnitOfWork Uow { get; }
    protected decimal Amount { get; }
    protected User PerformedBy { get; }
    protected string? Description { get; }
    protected TransactionChannel Channel { get; }

    protected abstract TransactionType Type { get; }

    /// <summary>İşlemin para birimi.</summary>
    protected abstract string CurrencyCode { get; }

    public Transaction Execute()
    {
        if (Amount <= 0)
            throw new ValidationException("Tutar sıfırdan büyük olmalıdır.");
        if (decimal.Round(Amount, 2) != Amount)
            throw new ValidationException("Tutar en fazla 2 ondalık basamak içerebilir.");

        Validate();

        var tx = new Transaction
        {
            TransactionType = Type,
            Amount = Amount,
            CurrencyCode = CurrencyCode,
            Description = Truncate(Describe(), 250),
            Channel = Channel,
            Status = TransactionStatus.Completed,
            PerformedByUserId = PerformedBy.Id,
            CreatedAt = DateTime.UtcNow
        };

        Apply(tx);

        Uow.Transactions.Add(tx);
        Uow.SaveChanges();
        return tx;
    }

    /// <summary>İş kurallarını denetler; ihlalde BankException fırlatır.</summary>
    protected abstract void Validate();

    /// <summary>Hesap hareketlerini işlem başlığına ekler (bakiyeleri değiştirir).</summary>
    protected abstract void Apply(Transaction tx);

    /// <summary>İşlem açıklaması; kullanıcı açıklama girmediyse varsayılan metin.</summary>
    protected virtual string? Describe() => string.IsNullOrWhiteSpace(Description) ? null : Description.Trim();

    private static string? Truncate(string? value, int max) =>
        value is null || value.Length <= max ? value : value[..max];
}
