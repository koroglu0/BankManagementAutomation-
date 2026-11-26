namespace BankManagement.Entities.Interfaces;

/// <summary>Faiz işleyen ürünler (ör. vadeli hesap).</summary>
public interface IInterestBearing
{
    /// <summary>Yıllık faiz oranı (%).</summary>
    decimal InterestRate { get; }

    /// <summary>Verilen tarihe kadar birikmiş faiz tutarı.</summary>
    decimal CalculateInterest(DateOnly asOf);
}
