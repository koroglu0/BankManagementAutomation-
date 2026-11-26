using BankManagement.Entities.Enums;
using BankManagement.Entities.Exceptions;

namespace BankManagement.Entities;

/// <summary>
/// Müşteri (soyut). Kalıtım veritabanında Table-Per-Type ile eşlenir:
/// customers + individual_customers / corporate_customers.
/// Müşteri silinmez; pasife alınır.
/// </summary>
public abstract class Customer : AuditableEntity
{
    protected Customer(CustomerType customerType)
    {
        CustomerType = customerType;
    }

    /// <summary>Veritabanı sırasından (customer_no_seq) otomatik üretilir.</summary>
    public string CustomerNo { get; set; } = null!;

    public CustomerType CustomerType { get; private set; }

    public long BranchId { get; set; }
    public Branch Branch { get; set; } = null!;

    public string Phone { get; set; } = null!;
    public string? Email { get; set; }
    public string? Address { get; set; }
    public string? City { get; set; }
    public CustomerStatus Status { get; set; } = CustomerStatus.Active;

    public long CreatedByUserId { get; set; }
    public User CreatedBy { get; set; } = null!;

    public ICollection<Account> Accounts { get; set; } = new List<Account>();
    public ICollection<Card> Cards { get; set; } = new List<Card>();
    public ICollection<Loan> Loans { get; set; } = new List<Loan>();

    /// <summary>Bireysel: "Ad Soyad", kurumsal: unvan.</summary>
    public abstract string DisplayName { get; }

    /// <summary>Bireysel: TCKN, kurumsal: vergi no.</summary>
    public abstract string IdentityNumber { get; }

    public void Activate() => Status = CustomerStatus.Active;

    public void Deactivate() => Status = CustomerStatus.Passive;

    public void Block() => Status = CustomerStatus.Blocked;

    /// <summary>Yalnızca aktif müşteriler için yeni ürün / işlem yapılabilir.</summary>
    public void EnsureCanTransact()
    {
        if (Status != CustomerStatus.Active)
            throw new InvalidStateException(Status.ToString(),
                $"{DisplayName} ({CustomerNo}) müşterisi aktif değil (durum: {Status}); işlem yapılamaz.");
    }

    public override string ToString() => $"{CustomerNo} - {DisplayName}";
}

public class IndividualCustomer : Customer
{
    public IndividualCustomer() : base(CustomerType.Individual) { }

    public string NationalId { get; set; } = null!;
    public string FirstName { get; set; } = null!;
    public string LastName { get; set; } = null!;
    public DateOnly BirthDate { get; set; }
    public string? Occupation { get; set; }
    public decimal? MonthlyIncome { get; set; }

    public int Age
    {
        get
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var age = today.Year - BirthDate.Year;
            if (BirthDate > today.AddYears(-age)) age--;
            return age;
        }
    }

    public override string DisplayName => $"{FirstName} {LastName}";

    public override string IdentityNumber => NationalId;
}

public class CorporateCustomer : Customer
{
    public CorporateCustomer() : base(CustomerType.Corporate) { }

    public string TaxNo { get; set; } = null!;
    public string CompanyName { get; set; } = null!;
    public string TaxOffice { get; set; } = null!;
    public string? ContactPerson { get; set; }

    public override string DisplayName => CompanyName;

    public override string IdentityNumber => TaxNo;
}
