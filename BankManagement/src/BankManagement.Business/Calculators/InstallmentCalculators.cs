using BankManagement.Entities;
using BankManagement.Entities.Exceptions;

namespace BankManagement.Business.Calculators;

/// <summary>Ödeme planı hesaplama stratejisi (Strategy deseni).</summary>
public interface IInstallmentCalculator
{
    /// <param name="principal">Anapara.</param>
    /// <param name="monthlyRate">Aylık faiz oranı (%), ör. 3.99.</param>
    /// <param name="termMonths">Vade (ay).</param>
    /// <param name="firstDueDate">İlk taksit tarihi; sonrakiler birer ay arayla.</param>
    IReadOnlyList<LoanInstallment> Calculate(decimal principal, decimal monthlyRate, int termMonths, DateOnly firstDueDate);
}

public abstract class InstallmentCalculatorBase : IInstallmentCalculator
{
    public IReadOnlyList<LoanInstallment> Calculate(decimal principal, decimal monthlyRate, int termMonths, DateOnly firstDueDate)
    {
        if (principal <= 0) throw new ValidationException("Anapara sıfırdan büyük olmalıdır.");
        if (termMonths is < 1 or > 360) throw new ValidationException("Vade 1 ile 360 ay arasında olmalıdır.");
        if (monthlyRate < 0) throw new ValidationException("Faiz oranı negatif olamaz.");

        var rate = monthlyRate / 100m;
        var remaining = principal;
        var list = new List<LoanInstallment>(termMonths);

        for (var no = 1; no <= termMonths; no++)
        {
            var interest = Round(remaining * rate);
            var principalPart = no == termMonths
                ? remaining // son taksit yuvarlama farkını kapatır
                : Math.Min(remaining, PrincipalPart(principal, rate, termMonths, interest));

            remaining -= principalPart;
            list.Add(new LoanInstallment
            {
                InstallmentNo = no,
                DueDate = firstDueDate.AddMonths(no - 1),
                PrincipalPart = principalPart,
                InterestPart = interest,
                TotalAmount = principalPart + interest
            });
        }
        return list;
    }

    /// <summary>Bu taksitteki anapara payı (son taksit hariç).</summary>
    protected abstract decimal PrincipalPart(decimal principal, decimal rate, int termMonths, decimal interestPart);

    protected static decimal Round(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
}

/// <summary>Eşit taksitli (annüite) ödeme: her ay aynı toplam tutar.</summary>
public sealed class AnnuityInstallmentCalculator : InstallmentCalculatorBase
{
    protected override decimal PrincipalPart(decimal principal, decimal rate, int termMonths, decimal interestPart) =>
        Payment(principal, rate, termMonths) - interestPart;

    /// <summary>A = P · r / (1 − (1 + r)^−n); r = 0 ise P / n.</summary>
    public static decimal Payment(decimal principal, decimal rate, int termMonths)
    {
        if (rate == 0) return Round(principal / termMonths);

        var factor = 1m;
        for (var i = 0; i < termMonths; i++) factor *= 1 + rate; // (1 + r)^n, decimal hassasiyetinde
        return Round(principal * rate * factor / (factor - 1));
    }
}

/// <summary>Eşit anaparalı ödeme: anapara payı sabit, faiz azaldıkça taksit küçülür.</summary>
public sealed class EqualPrincipalInstallmentCalculator : InstallmentCalculatorBase
{
    protected override decimal PrincipalPart(decimal principal, decimal rate, int termMonths, decimal interestPart) =>
        Round(principal / termMonths);
}
