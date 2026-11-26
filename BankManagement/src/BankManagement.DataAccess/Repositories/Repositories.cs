using BankManagement.DataAccess.Context;
using BankManagement.Entities;
using BankManagement.Entities.Enums;
using Microsoft.EntityFrameworkCore;

namespace BankManagement.DataAccess.Repositories;

public class UserRepository : Repository<User>, IUserRepository
{
    public UserRepository(BankDbContext context) : base(context) { }

    public User? GetByUsername(string username)
    {
        var normalized = username.Trim().ToLower();
        return Set.Include(u => u.Role)
                  .Include(u => u.Employee).ThenInclude(e => e.Branch)
                  .FirstOrDefault(u => u.Username.ToLower() == normalized);
    }

    public override User? GetById(long id) =>
        Set.Include(u => u.Role)
           .Include(u => u.Employee).ThenInclude(e => e.Branch)
           .FirstOrDefault(u => u.Id == id);

    public override IReadOnlyList<User> GetAll() =>
        Set.Include(u => u.Role)
           .Include(u => u.Employee).ThenInclude(e => e.Branch)
           .OrderBy(u => u.Username)
           .ToList();
}

public class CustomerRepository : Repository<Customer>, ICustomerRepository
{
    public CustomerRepository(BankDbContext context) : base(context) { }

    public override Customer? GetById(long id) =>
        Set.Include(c => c.Branch).FirstOrDefault(c => c.Id == id);

    public Customer? GetByCustomerNo(string customerNo) =>
        Set.Include(c => c.Branch).FirstOrDefault(c => c.CustomerNo == customerNo.Trim());

    public Customer? GetByIdentityNumber(string no)
    {
        no = no.Trim();
        return (Customer?)Set.OfType<IndividualCustomer>().FirstOrDefault(c => c.NationalId == no)
               ?? Set.OfType<CorporateCustomer>().FirstOrDefault(c => c.TaxNo == no);
    }

    public IReadOnlyList<Customer> Search(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return Set.Include(c => c.Branch).OrderByDescending(c => c.Id).Take(200).ToList();

        var p = LikePattern(text);
        return Set.Include(c => c.Branch)
                  .Where(c => EF.Functions.ILike(c.CustomerNo, p, "\\")
                              || EF.Functions.ILike(c.Phone, p, "\\")
                              || (c.Email != null && EF.Functions.ILike(c.Email, p, "\\"))
                              || (c is IndividualCustomer &&
                                  (EF.Functions.ILike(((IndividualCustomer)c).NationalId, p, "\\")
                                   || EF.Functions.ILike(((IndividualCustomer)c).FirstName + " " + ((IndividualCustomer)c).LastName, p, "\\")))
                              || (c is CorporateCustomer &&
                                  (EF.Functions.ILike(((CorporateCustomer)c).TaxNo, p, "\\")
                                   || EF.Functions.ILike(((CorporateCustomer)c).CompanyName, p, "\\"))))
                  .OrderBy(c => c.CustomerNo)
                  .Take(200)
                  .ToList();
    }

    public Customer? GetWithAccounts(long id) =>
        Set.Include(c => c.Branch)
           .Include(c => c.Accounts).ThenInclude(a => a.Currency)
           .AsSplitQuery()
           .FirstOrDefault(c => c.Id == id);

    public IReadOnlyList<CustomerOverview> GetOverview() =>
        Context.CustomerOverviews.AsNoTracking().OrderBy(c => c.DisplayName).ToList();
}

public class AccountRepository : Repository<Account>, IAccountRepository
{
    public AccountRepository(BankDbContext context) : base(context) { }

    public override Account? GetById(long id) =>
        Set.Include(a => a.Customer).Include(a => a.Currency).FirstOrDefault(a => a.Id == id);

    public Account? GetByIban(string iban)
    {
        var normalized = iban.Replace(" ", string.Empty).ToUpperInvariant();
        return Set.Include(a => a.Customer).FirstOrDefault(a => a.Iban == normalized);
    }

    public IReadOnlyList<Account> GetByCustomer(long customerId) =>
        Set.Include(a => a.Currency)
           .Where(a => a.CustomerId == customerId)
           .OrderBy(a => a.Status).ThenBy(a => a.Id)
           .ToList();

    public Account? GetForUpdate(long id)
    {
        // xmin sistem sütunu SELECT * ile gelmez; eşzamanlılık belirteci için ayrıca seçilir.
        var account = Set.FromSqlInterpolated($"SELECT *, xmin FROM bank.accounts WHERE id = {id} FOR UPDATE")
                         .AsEnumerable()
                         .FirstOrDefault();
        if (account is null) return null;

        // Varlık daha önce izleniyorsa EF eski değerleri korur; kilit alındıktan sonra tazeleriz.
        var entry = Context.Entry(account);
        if (entry.State == EntityState.Unchanged)
            entry.Reload();

        entry.Reference(a => a.Customer).Load();
        return account;
    }

    public string NextAccountNo()
    {
        var next = Context.Database
                          .SqlQueryRaw<long>("SELECT nextval('bank.account_no_seq') AS \"Value\"")
                          .AsEnumerable()
                          .First();
        return next.ToString("D16");
    }

    public Currency? GetCurrency(string code) => Context.Currencies.Find(code);

    public IReadOnlyList<Currency> GetCurrencies(bool onlyActive = true) =>
        Context.Currencies.Where(c => !onlyActive || c.IsActive).OrderBy(c => c.Code).ToList();
}

public class LoanRepository : Repository<Loan>, ILoanRepository
{
    public LoanRepository(BankDbContext context) : base(context) { }

    public override Loan? GetById(long id) =>
        Set.Include(l => l.LoanType).Include(l => l.Customer).FirstOrDefault(l => l.Id == id);

    public Loan? GetWithInstallments(long id) =>
        Set.Include(l => l.LoanType)
           .Include(l => l.Customer)
           .Include(l => l.DisbursementAccount)
           .Include(l => l.Installments)
           .Include(l => l.RiskAssessments)
           .AsSplitQuery()
           .FirstOrDefault(l => l.Id == id);

    public IReadOnlyList<Loan> GetByCustomer(long customerId) =>
        Set.Include(l => l.LoanType)
           .Include(l => l.Installments)
           .AsSplitQuery()
           .Where(l => l.CustomerId == customerId)
           .OrderByDescending(l => l.CreatedAt)
           .ToList();

    public IReadOnlyList<LoanInstallment> GetOverdueInstallments(DateOnly asOf) =>
        Context.LoanInstallments
               .Include(i => i.Loan).ThenInclude(l => l.Customer)
               .Where(i => i.PaidAt == null && i.DueDate < asOf && i.Loan.Status == LoanStatus.Active)
               .OrderBy(i => i.DueDate)
               .ToList();
}

public class TransactionRepository : Repository<Transaction>, ITransactionRepository
{
    public TransactionRepository(BankDbContext context) : base(context) { }

    public override Transaction? GetById(long id) =>
        Set.Include(t => t.Movements).ThenInclude(m => m.Account)
           .Include(t => t.PerformedBy)
           .FirstOrDefault(t => t.Id == id);

    public Transaction? GetByReferenceNo(string referenceNo) =>
        Set.Include(t => t.Movements).ThenInclude(m => m.Account)
           .Include(t => t.PerformedBy)
           .FirstOrDefault(t => t.ReferenceNo == referenceNo.Trim());

    public IReadOnlyList<AccountMovement> GetStatement(long accountId, DateTime from, DateTime to)
    {
        var fromUtc = ToUtc(from);
        var toUtc = ToUtc(to);
        return Context.AccountMovements
                      .AsNoTracking()
                      .Include(m => m.Transaction).ThenInclude(t => t.PerformedBy)
                      .Where(m => m.AccountId == accountId && m.CreatedAt >= fromUtc && m.CreatedAt < toUtc)
                      .OrderBy(m => m.CreatedAt).ThenBy(m => m.Id)
                      .ToList();
    }

    public decimal GetDailyTotal(long accountId, TransactionType type, DateOnly day)
    {
        // Gün sınırları yerel saate göre (Türkiye) belirlenir, veritabanında UTC karşılaştırılır.
        var from = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime();
        var to = day.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime();

        return Context.AccountMovements
                      .Where(m => m.AccountId == accountId
                                  && m.Direction == MovementDirection.Debit
                                  && m.Transaction.TransactionType == type
                                  && m.Transaction.Status == TransactionStatus.Completed
                                  && m.CreatedAt >= from && m.CreatedAt < to)
                      .Sum(m => (decimal?)m.Amount) ?? 0m;
    }

    private static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Local).ToUniversalTime()
    };
}
