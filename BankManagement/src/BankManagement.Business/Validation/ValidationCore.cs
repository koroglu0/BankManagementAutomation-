using System.Numerics;
using System.Text.RegularExpressions;
using BankManagement.Entities.Exceptions;

namespace BankManagement.Business.Validation;

public interface IValidator<in T>
{
    ValidationResult Validate(T entity);
}

public sealed class ValidationResult
{
    public List<string> Errors { get; } = new();

    public bool IsValid => Errors.Count == 0;

    public void AddError(string message) => Errors.Add(message);

    /// <summary>Koşul sağlanmıyorsa hata ekler.</summary>
    public ValidationResult Require(bool condition, string message)
    {
        if (!condition) AddError(message);
        return this;
    }

    public void ThrowIfInvalid()
    {
        if (!IsValid) throw new ValidationException(Errors);
    }
}

/// <summary>T.C. Kimlik Numarası algoritma kontrolü.</summary>
public static class TcknValidator
{
    public static bool IsValid(string? tckn)
    {
        if (tckn is null || tckn.Length != 11 || !tckn.All(char.IsAsciiDigit) || tckn[0] == '0')
            return false;

        var d = tckn.Select(c => c - '0').ToArray();
        var odd = d[0] + d[2] + d[4] + d[6] + d[8];
        var even = d[1] + d[3] + d[5] + d[7];
        var d10 = ((odd * 7 - even) % 10 + 10) % 10;
        var d11 = (d.Take(10).Sum()) % 10;
        return d[9] == d10 && d[10] == d11;
    }
}

/// <summary>Vergi Kimlik Numarası (10 hane) algoritma kontrolü.</summary>
public static class TaxNoValidator
{
    public static bool IsValid(string? taxNo)
    {
        if (taxNo is null || taxNo.Length != 10 || !taxNo.All(char.IsAsciiDigit))
            return false;

        var sum = 0;
        for (var i = 0; i < 9; i++)
        {
            var digit = taxNo[i] - '0';
            var tmp = (digit + 9 - i) % 10;
            var v = (tmp * (1 << (9 - i))) % 9;
            if (tmp != 0 && v == 0) v = 9;
            sum += v;
        }
        var check = (10 - sum % 10) % 10;
        return check == taxNo[9] - '0';
    }
}

/// <summary>TR IBAN üretimi ve doğrulaması (ISO 13616, mod 97).</summary>
public static class IbanHelper
{
    private static readonly Regex TrIban = new(@"^TR\d{24}$", RegexOptions.Compiled);

    /// <summary>TR + 2 kontrol hanesi + 5 hane banka kodu + 1 hane rezerv (0) + 16 hane hesap no.</summary>
    public static string Generate(string bankCode, string accountNo)
    {
        if (bankCode is not { Length: 5 } || !bankCode.All(char.IsAsciiDigit))
            throw new ArgumentException("Banka kodu 5 haneli olmalıdır.", nameof(bankCode));
        if (accountNo is not { Length: 16 } || !accountNo.All(char.IsAsciiDigit))
            throw new ArgumentException("Hesap numarası 16 haneli olmalıdır.", nameof(accountNo));

        var bban = bankCode + "0" + accountNo;
        var checkDigits = 98 - Mod97(bban + "TR00");
        return $"TR{checkDigits:D2}{bban}";
    }

    public static bool IsValid(string? iban)
    {
        if (string.IsNullOrWhiteSpace(iban)) return false;
        var normalized = Normalize(iban);
        if (!TrIban.IsMatch(normalized)) return false;
        return Mod97(normalized[4..] + normalized[..4]) == 1;
    }

    /// <summary>"TR12 0012 3000 ..." biçiminde dörder gruplar.</summary>
    public static string Format(string iban)
    {
        var normalized = Normalize(iban);
        return string.Join(' ', normalized.Chunk(4).Select(c => new string(c)));
    }

    public static string Normalize(string iban) => iban.Replace(" ", string.Empty).Trim().ToUpperInvariant();

    /// <summary>Harfleri sayıya çevirip (A=10 ... Z=35) mod 97 hesaplar.</summary>
    private static int Mod97(string value)
    {
        var digits = string.Concat(value.Select(c => char.IsLetter(c) ? (c - 'A' + 10).ToString() : c.ToString()));
        return (int)(BigInteger.Parse(digits) % 97);
    }
}
