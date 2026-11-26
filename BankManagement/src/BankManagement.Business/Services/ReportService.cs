using BankManagement.Business.Security;
using BankManagement.DataAccess;
using BankManagement.Entities;
using BankManagement.Entities.Enums;

namespace BankManagement.Business.Services;

/// <summary>Şube özet raporu satırı.</summary>
public sealed class BranchSummary
{
    public long BranchId { get; init; }
    public string BranchCode { get; init; } = null!;
    public string BranchName { get; init; } = null!;
    public string City { get; init; } = null!;
    public int CustomerCount { get; init; }
    public int OpenAccountCount { get; init; }
    public decimal TotalTryBalance { get; init; }
    public int ActiveLoanCount { get; init; }
    public decimal ActiveLoanPrincipal { get; init; }
    public int PendingLoanCount { get; init; }
}

public class ReportService
{
    private readonly IUnitOfWork _uow;

    public ReportService(IUnitOfWork uow)
    {
        _uow = uow;
    }

    public IReadOnlyList<BranchSummary> GetBranchSummary()
    {
        SessionContext.EnsureRole(RoleNames.BranchManager);

        var customers = _uow.Customers.Query();
        var accounts = _uow.Accounts.Query();
        var loans = _uow.Loans.Query();

        return _uow.Repository<Branch>().Query()
            .OrderBy(b => b.BranchCode)
            .Select(b => new BranchSummary
            {
                BranchId = b.Id,
                BranchCode = b.BranchCode,
                BranchName = b.Name,
                City = b.City,
                CustomerCount = customers.Count(c => c.BranchId == b.Id && c.Status == CustomerStatus.Active),
                OpenAccountCount = accounts.Count(a => a.BranchId == b.Id && a.Status != AccountStatus.Closed),
                TotalTryBalance = accounts.Where(a => a.BranchId == b.Id && a.Status != AccountStatus.Closed && a.CurrencyCode == "TRY")
                                          .Sum(a => (decimal?)a.Balance) ?? 0m,
                ActiveLoanCount = loans.Count(l => l.Customer.BranchId == b.Id && l.Status == LoanStatus.Active),
                ActiveLoanPrincipal = loans.Where(l => l.Customer.BranchId == b.Id && l.Status == LoanStatus.Active)
                                           .Sum(l => (decimal?)l.PrincipalAmount) ?? 0m,
                PendingLoanCount = loans.Count(l => l.Customer.BranchId == b.Id && l.Status == LoanStatus.Pending)
            })
            .ToList();
    }

    /// <summary>
    /// Günlük tamamlanmış TRY işlem hacmi (iptal kayıtları ve iptal edilmiş işlemler hariç).
    /// Gün, yerel saate göre belirlenir; <paramref name="to"/> dahildir.
    /// </summary>
    public Dictionary<DateOnly, decimal> GetDailyTotals(DateOnly from, DateOnly to)
    {
        SessionContext.EnsureRole(RoleNames.BranchManager);

        var fromUtc = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime();
        var toUtc = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime();

        var rows = _uow.Transactions.Query()
            .Where(t => t.CreatedAt >= fromUtc && t.CreatedAt < toUtc
                        && t.Status == TransactionStatus.Completed
                        && t.TransactionType != TransactionType.Reversal
                        && t.CurrencyCode == "TRY")
            .Select(t => new { t.CreatedAt, t.Amount })
            .ToList();

        var result = new Dictionary<DateOnly, decimal>();
        for (var day = from; day <= to; day = day.AddDays(1))
            result[day] = 0m; // grafikte boş günler de görünsün

        foreach (var row in rows)
        {
            var day = DateOnly.FromDateTime(row.CreatedAt.ToLocalTime());
            result[day] = result.GetValueOrDefault(day) + row.Amount;
        }
        return result;
    }

    public IReadOnlyList<CustomerOverview> GetCustomerOverview()
    {
        SessionContext.RequireUser();
        return _uow.Customers.GetOverview();
    }
}
