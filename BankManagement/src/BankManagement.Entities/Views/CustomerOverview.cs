using BankManagement.Entities.Enums;

namespace BankManagement.Entities;

/// <summary>
/// bank.v_customer_overview görünümünün satırı (anahtarsız, salt-okunur).
/// Müşteri listesi ekranı (GridControl) için hazır veri kaynağı.
/// </summary>
public class CustomerOverview
{
    public long Id { get; set; }
    public string CustomerNo { get; set; } = null!;
    public CustomerType CustomerType { get; set; }
    public string DisplayName { get; set; } = null!;
    public string IdentityNo { get; set; } = null!;
    public string Phone { get; set; } = null!;
    public string? Email { get; set; }
    public string? City { get; set; }
    public CustomerStatus Status { get; set; }
    public string BranchName { get; set; } = null!;
    public long OpenAccountCount { get; set; }
    public decimal TotalTryBalance { get; set; }
    public long ActiveLoanCount { get; set; }
    public DateTime CreatedAt { get; set; }
}
