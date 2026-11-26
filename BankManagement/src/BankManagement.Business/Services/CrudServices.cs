using BankManagement.Business.Security;
using BankManagement.Business.Validation;
using BankManagement.DataAccess;
using BankManagement.DataAccess.Repositories;
using BankManagement.Entities;
using BankManagement.Entities.Enums;
using BankManagement.Entities.Exceptions;

namespace BankManagement.Business.Services;

public interface ICrudService<T> where T : BaseEntity
{
    IReadOnlyList<T> GetAll();
    T GetById(long id);
    T Create(T entity);
    void Update(T entity);
    void Delete(long id);
}

/// <summary>
/// Genel CRUD servisi: yetki → kanca → doğrulama → kayıt akışını tek yerde toplar.
/// Ekleme / güncelleme / silme denetim kayıtları BankDbContext tarafından otomatik yazılır.
/// </summary>
public abstract class CrudService<T> : ICrudService<T> where T : BaseEntity
{
    protected CrudService(IUnitOfWork uow, IValidator<T> validator, AuditService audit)
    {
        Uow = uow;
        Validator = validator;
        Audit = audit;
    }

    protected IUnitOfWork Uow { get; }
    protected IValidator<T> Validator { get; }
    protected AuditService Audit { get; }

    protected IRepository<T> Repository => Uow.Repository<T>();

    /// <summary>Hata mesajlarında kullanılacak Türkçe varlık adı.</summary>
    protected abstract string EntityDisplayName { get; }

    /// <summary>Kayıt ekleme / güncelleme / silme yetkisi olan roller (Admin her zaman yetkili).</summary>
    protected virtual string[] WriteRoles => new[] { RoleNames.Admin };

    public virtual IReadOnlyList<T> GetAll()
    {
        SessionContext.RequireUser();
        return Repository.GetAll();
    }

    public virtual T GetById(long id)
    {
        SessionContext.RequireUser();
        return Repository.GetById(id) ?? throw new EntityNotFoundException(EntityDisplayName, id);
    }

    public virtual T Create(T entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        SessionContext.EnsureRole(WriteRoles);
        BeforeCreate(entity);
        Validator.Validate(entity).ThrowIfInvalid();
        Repository.Add(entity);
        Uow.SaveChanges();
        return entity;
    }

    public virtual void Update(T entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        SessionContext.EnsureRole(WriteRoles);
        if (entity.Id == 0)
            throw new InvalidStateException("New", $"Kaydedilmemiş {EntityDisplayName} güncellenemez.");
        BeforeUpdate(entity);
        Validator.Validate(entity).ThrowIfInvalid();
        Repository.Update(entity);
        Uow.SaveChanges();
    }

    public virtual void Delete(long id)
    {
        SessionContext.EnsureRole(WriteRoles);
        var entity = GetById(id);
        BeforeDelete(entity);
        Repository.Remove(entity);
        Uow.SaveChanges();
    }

    protected virtual void BeforeCreate(T entity) { }

    protected virtual void BeforeUpdate(T entity) { }

    protected virtual void BeforeDelete(T entity) { }
}

// =====================================================================
// Müşteri
// =====================================================================

public class CustomerService : CrudService<Customer>
{
    public CustomerService(IUnitOfWork uow, IValidator<Customer> validator, AuditService audit)
        : base(uow, validator, audit) { }

    protected override string EntityDisplayName => "Müşteri";

    protected override string[] WriteRoles => new[] { RoleNames.BranchManager, RoleNames.CustomerRep };

    public IReadOnlyList<Customer> Search(string text)
    {
        SessionContext.RequireUser();
        return Uow.Customers.Search(text ?? string.Empty);
    }

    public Customer GetWithAccounts(long id)
    {
        SessionContext.RequireUser();
        return Uow.Customers.GetWithAccounts(id) ?? throw new EntityNotFoundException(EntityDisplayName, id);
    }

    public void Activate(long id)
    {
        SessionContext.EnsureRole(RoleNames.BranchManager);
        var customer = GetById(id);
        customer.Activate();
        Uow.SaveChanges();
    }

    /// <summary>Müşteriyi pasife alır. Açık hesabında bakiye veya aktif kredisi olan müşteri pasife alınamaz.</summary>
    public void Deactivate(long id)
    {
        SessionContext.EnsureRole(WriteRoles);
        var customer = GetById(id);

        if (Uow.Accounts.Any(a => a.CustomerId == id && a.Status != AccountStatus.Closed && a.Balance != 0))
            throw new InvalidStateException(customer.Status.ToString(),
                "Bakiyesi sıfır olmayan açık hesabı bulunan müşteri pasife alınamaz.");
        if (Uow.Loans.Any(l => l.CustomerId == id && (l.Status == LoanStatus.Active || l.Status == LoanStatus.Pending)))
            throw new InvalidStateException(customer.Status.ToString(),
                "Aktif veya bekleyen kredisi bulunan müşteri pasife alınamaz.");

        customer.Deactivate();
        Uow.SaveChanges();
    }

    public void Block(long id)
    {
        SessionContext.EnsureRole(RoleNames.BranchManager);
        var customer = GetById(id);
        customer.Block();
        Uow.SaveChanges();
    }

    public IReadOnlyList<CustomerOverview> GetOverview()
    {
        SessionContext.RequireUser();
        return Uow.Customers.GetOverview();
    }

    protected override void BeforeCreate(Customer c)
    {
        var user = SessionContext.RequireUser();
        c.CreatedByUserId = user.Id;
        if (c.BranchId == 0) c.BranchId = SessionContext.CurrentBranchId;
        c.Status = CustomerStatus.Active;
        Normalize(c);
        EnsureUniqueIdentity(c);
    }

    protected override void BeforeUpdate(Customer c)
    {
        Normalize(c);
        EnsureUniqueIdentity(c);
    }

    /// <summary>Müşteriler muhasebe kayıtlarına bağlı olduğu için silinmez.</summary>
    protected override void BeforeDelete(Customer c) =>
        throw new InvalidStateException(c.Status.ToString(), "Müşteri kayıtları silinemez; bunun yerine pasife alın.");

    private void EnsureUniqueIdentity(Customer c)
    {
        var existing = Uow.Customers.GetByIdentityNumber(c.IdentityNumber);
        if (existing is not null && existing.Id != c.Id)
            throw new DuplicateRecordException(c is IndividualCustomer ? "TC kimlik no" : "vergi no",
                $"Bu kimlik numarasıyla kayıtlı müşteri zaten var: {existing.CustomerNo} - {existing.DisplayName}.");
    }

    private static void Normalize(Customer c)
    {
        c.Phone = c.Phone?.Trim()!;
        c.Email = string.IsNullOrWhiteSpace(c.Email) ? null : c.Email.Trim();
        switch (c)
        {
            case IndividualCustomer i:
                i.NationalId = i.NationalId?.Trim()!;
                i.FirstName = i.FirstName?.Trim()!;
                i.LastName = i.LastName?.Trim()!;
                break;
            case CorporateCustomer k:
                k.TaxNo = k.TaxNo?.Trim()!;
                k.CompanyName = k.CompanyName?.Trim()!;
                break;
        }
    }
}

// =====================================================================
// Tanım servisleri (yalnızca Admin yazabilir)
// =====================================================================

public class BranchService : CrudService<Branch>
{
    public BranchService(IUnitOfWork uow, IValidator<Branch> validator, AuditService audit)
        : base(uow, validator, audit) { }

    protected override string EntityDisplayName => "Şube";

    protected override void BeforeDelete(Branch b)
    {
        if (Uow.Repository<Employee>().Any(e => e.BranchId == b.Id) ||
            Uow.Customers.Any(c => c.BranchId == b.Id) ||
            Uow.Accounts.Any(a => a.BranchId == b.Id))
            throw new InvalidStateException("InUse", "Personeli, müşterisi veya hesabı olan şube silinemez; pasife alın.");
    }
}

public class EmployeeService : CrudService<Employee>
{
    public EmployeeService(IUnitOfWork uow, IValidator<Employee> validator, AuditService audit)
        : base(uow, validator, audit) { }

    protected override string EntityDisplayName => "Personel";

    protected override void BeforeDelete(Employee e)
    {
        if (Uow.Users.Any(u => u.EmployeeId == e.Id))
            throw new InvalidStateException("InUse", "Kullanıcı hesabı olan personel silinemez; pasife alın.");
    }
}

public class LoanTypeService : CrudService<LoanType>
{
    public LoanTypeService(IUnitOfWork uow, IValidator<LoanType> validator, AuditService audit)
        : base(uow, validator, audit) { }

    protected override string EntityDisplayName => "Kredi türü";

    public IReadOnlyList<LoanType> GetActive()
    {
        SessionContext.RequireUser();
        return Repository.Find(t => t.IsActive);
    }

    protected override void BeforeDelete(LoanType t)
    {
        if (Uow.Loans.Any(l => l.LoanTypeId == t.Id))
            throw new InvalidStateException("InUse", "Kredisi bulunan kredi türü silinemez; pasife alın.");
    }
}
