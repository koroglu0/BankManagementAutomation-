using System.Net.Mail;
using System.Text.RegularExpressions;
using BankManagement.Entities;

namespace BankManagement.Business.Validation;

internal static class Rules
{
    private static readonly Regex Phone = new(@"^\+?[0-9 ()\-]{10,20}$", RegexOptions.Compiled);

    public static bool IsPhone(string? value) =>
        !string.IsNullOrWhiteSpace(value) && Phone.IsMatch(value) && value.Count(char.IsAsciiDigit) >= 10;

    public static bool IsEmail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 120) return false;
        return MailAddress.TryCreate(value, out var address) && address.Address == value.Trim();
    }

    public static bool Has(string? value, int maxLength) =>
        !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= maxLength;

    public static bool MaxLen(string? value, int maxLength) => value is null || value.Length <= maxLength;
}

public sealed class CustomerValidator : IValidator<Customer>
{
    public ValidationResult Validate(Customer c)
    {
        var r = new ValidationResult();
        r.Require(Rules.IsPhone(c.Phone), "Geçerli bir telefon numarası girin.");
        r.Require(c.Email is null || c.Email.Length == 0 || Rules.IsEmail(c.Email), "E-posta adresi geçersiz.");
        r.Require(Rules.MaxLen(c.Address, 250), "Adres en fazla 250 karakter olabilir.");
        r.Require(Rules.MaxLen(c.City, 50), "Şehir en fazla 50 karakter olabilir.");

        switch (c)
        {
            case IndividualCustomer i:
                r.Require(TcknValidator.IsValid(i.NationalId), "TC kimlik numarası geçersiz.");
                r.Require(Rules.Has(i.FirstName, 50), "Ad zorunludur (en fazla 50 karakter).");
                r.Require(Rules.Has(i.LastName, 50), "Soyad zorunludur (en fazla 50 karakter).");
                r.Require(i.BirthDate != default && i.Age >= 18 && i.Age <= 120, "Müşteri 18 yaşından büyük olmalı; doğum tarihini kontrol edin.");
                r.Require(i.MonthlyIncome is null or >= 0, "Aylık gelir negatif olamaz.");
                r.Require(Rules.MaxLen(i.Occupation, 80), "Meslek en fazla 80 karakter olabilir.");
                break;

            case CorporateCustomer k:
                r.Require(TaxNoValidator.IsValid(k.TaxNo), "Vergi kimlik numarası geçersiz.");
                r.Require(Rules.Has(k.CompanyName, 150), "Şirket unvanı zorunludur (en fazla 150 karakter).");
                r.Require(Rules.Has(k.TaxOffice, 80), "Vergi dairesi zorunludur (en fazla 80 karakter).");
                r.Require(Rules.MaxLen(k.ContactPerson, 100), "Yetkili kişi en fazla 100 karakter olabilir.");
                break;
        }
        return r;
    }
}

public sealed class BranchValidator : IValidator<Branch>
{
    private static readonly Regex Code = new(@"^[A-Za-z0-9]{1,10}$", RegexOptions.Compiled);

    public ValidationResult Validate(Branch b) => new ValidationResult()
        .Require(b.BranchCode is not null && Code.IsMatch(b.BranchCode), "Şube kodu 1-10 harf/rakamdan oluşmalıdır.")
        .Require(Rules.Has(b.Name, 100), "Şube adı zorunludur (en fazla 100 karakter).")
        .Require(Rules.Has(b.City, 50), "Şehir zorunludur (en fazla 50 karakter).")
        .Require(Rules.MaxLen(b.District, 50), "İlçe en fazla 50 karakter olabilir.")
        .Require(Rules.MaxLen(b.Address, 250), "Adres en fazla 250 karakter olabilir.")
        .Require(b.Phone is null || b.Phone.Length == 0 || Rules.IsPhone(b.Phone), "Telefon numarası geçersiz.");
}

public sealed class EmployeeValidator : IValidator<Employee>
{
    public ValidationResult Validate(Employee e) => new ValidationResult()
        .Require(e.BranchId > 0 || e.Branch is not null, "Personelin şubesi seçilmelidir.")
        .Require(TcknValidator.IsValid(e.NationalId), "TC kimlik numarası geçersiz.")
        .Require(Rules.Has(e.FirstName, 50), "Ad zorunludur (en fazla 50 karakter).")
        .Require(Rules.Has(e.LastName, 50), "Soyad zorunludur (en fazla 50 karakter).")
        .Require(Rules.IsEmail(e.Email), "Geçerli bir e-posta adresi girin.")
        .Require(e.Phone is null || e.Phone.Length == 0 || Rules.IsPhone(e.Phone), "Telefon numarası geçersiz.")
        .Require(Rules.Has(e.Title, 60), "Unvan zorunludur (en fazla 60 karakter).")
        .Require(e.HireDate <= DateOnly.FromDateTime(DateTime.Today), "İşe giriş tarihi gelecekte olamaz.");
}

public sealed class LoanTypeValidator : IValidator<LoanType>
{
    public ValidationResult Validate(LoanType t) => new ValidationResult()
        .Require(Rules.Has(t.Name, 60), "Kredi türü adı zorunludur (en fazla 60 karakter).")
        .Require(t.MinAmount > 0, "En düşük tutar sıfırdan büyük olmalıdır.")
        .Require(t.MaxAmount >= t.MinAmount, "En yüksek tutar en düşük tutardan küçük olamaz.")
        .Require(t.MinTermMonths > 0, "En kısa vade en az 1 ay olmalıdır.")
        .Require(t.MaxTermMonths >= t.MinTermMonths && t.MaxTermMonths <= 360, "En uzun vade, en kısa vade ile 360 ay arasında olmalıdır.")
        .Require(t.MonthlyInterestRate is >= 0 and < 100, "Aylık faiz oranı 0 ile 100 arasında olmalıdır.");
}
