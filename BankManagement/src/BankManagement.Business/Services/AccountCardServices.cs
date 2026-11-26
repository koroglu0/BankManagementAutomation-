using System.Globalization;
using System.Security.Cryptography;
using BankManagement.Business.Security;
using BankManagement.Business.Validation;
using BankManagement.DataAccess;
using BankManagement.Entities;
using BankManagement.Entities.Enums;
using BankManagement.Entities.Exceptions;

namespace BankManagement.Business.Services;

public class AccountService
{
    private readonly IUnitOfWork _uow;

    public AccountService(IUnitOfWork uow)
    {
        _uow = uow;
    }

    public CheckingAccount OpenChecking(long customerId, string currencyCode, decimal overdraftLimit)
    {
        SessionContext.EnsureRole(RoleNames.CustomerRep, RoleNames.BranchManager);
        if (overdraftLimit > 0)
            SessionContext.EnsureRole(RoleNames.BranchManager); // ek hesap limiti müdür onayı gerektirir

        var customer = GetActiveCustomer(customerId);
        var currency = GetActiveCurrency(currencyCode);

        var account = new CheckingAccount();
        account.SetOverdraftLimit(overdraftLimit);
        Fill(account, customer, currency);

        _uow.Accounts.Add(account);
        _uow.SaveChanges();
        return account;
    }

    /// <param name="interestRate">Yıllık faiz oranı (%).</param>
    public SavingsAccount OpenSavings(long customerId, string currencyCode, decimal interestRate, DateOnly maturityDate)
    {
        SessionContext.EnsureRole(RoleNames.CustomerRep, RoleNames.BranchManager);
        if (interestRate is < 0 or > 100)
            throw new ValidationException("Faiz oranı 0 ile 100 arasında olmalıdır.");
        if (maturityDate <= DateOnly.FromDateTime(DateTime.Today))
            throw new ValidationException("Vade tarihi bugünden sonra olmalıdır.");

        var customer = GetActiveCustomer(customerId);
        var currency = GetActiveCurrency(currencyCode);

        var account = new SavingsAccount
        {
            InterestRate = decimal.Round(interestRate, 3),
            MaturityDate = maturityDate
        };
        Fill(account, customer, currency);

        _uow.Accounts.Add(account);
        _uow.SaveChanges();
        return account;
    }

    public void SetOverdraftLimit(long accountId, decimal limit)
    {
        SessionContext.EnsureRole(RoleNames.BranchManager);
        if (Get(accountId) is not CheckingAccount checking)
            throw new InvalidStateException("Savings", "Ek hesap limiti yalnızca vadesiz hesaplarda tanımlanabilir.");
        checking.EnsureActive();
        checking.SetOverdraftLimit(limit);
        _uow.SaveChanges();
    }

    public void Freeze(long accountId)
    {
        SessionContext.EnsureRole(RoleNames.BranchManager);
        Get(accountId).Freeze();
        _uow.SaveChanges();
    }

    public void Unfreeze(long accountId)
    {
        SessionContext.EnsureRole(RoleNames.BranchManager);
        Get(accountId).Unfreeze();
        _uow.SaveChanges();
    }

    /// <summary>Bakiyesi sıfır olan hesabı kapatır; bağlı banka kartlarını iptal eder.</summary>
    public void Close(long accountId)
    {
        SessionContext.EnsureRole(RoleNames.CustomerRep, RoleNames.BranchManager);
        var account = Get(accountId);

        if (_uow.Loans.Any(l => l.DisbursementAccountId == accountId &&
                                (l.Status == LoanStatus.Active || l.Status == LoanStatus.Pending)))
            throw new InvalidStateException(account.Status.ToString(),
                "Aktif veya bekleyen bir kredinin bağlı olduğu hesap kapatılamaz.");

        account.Close();

        var cards = _uow.Repository<Card>().Find(c => c.Status != CardStatus.Cancelled
                                                      && c is DebitCard && ((DebitCard)c).AccountId == accountId);
        foreach (var card in cards.OfType<DebitCard>())
            card.Cancel();

        _uow.SaveChanges();
    }

    public Account GetById(long accountId)
    {
        SessionContext.RequireUser();
        return Get(accountId);
    }

    public Account GetByIban(string iban)
    {
        SessionContext.RequireUser();
        return _uow.Accounts.GetByIban(iban) ?? throw new EntityNotFoundException("Hesap", iban);
    }

    public IReadOnlyList<Account> GetByCustomer(long customerId)
    {
        SessionContext.RequireUser();
        return _uow.Accounts.GetByCustomer(customerId);
    }

    /// <summary>Hesap açılış ekranındaki para birimi listesi.</summary>
    public IReadOnlyList<Currency> GetCurrencies()
    {
        SessionContext.RequireUser();
        return _uow.Accounts.GetCurrencies();
    }

    /// <summary>Hesap ekstresi; <paramref name="to"/> dahil gün sonuna kadar.</summary>
    public IReadOnlyList<AccountMovement> GetStatement(long accountId, DateTime from, DateTime to)
    {
        SessionContext.RequireUser();
        if (to < from)
            throw new ValidationException("Bitiş tarihi başlangıç tarihinden önce olamaz.");
        _ = Get(accountId);
        return _uow.Transactions.GetStatement(accountId, from.Date, to.Date.AddDays(1));
    }

    private void Fill(Account account, Customer customer, Currency currency)
    {
        var user = SessionContext.RequireUser();
        account.AccountNo = _uow.Accounts.NextAccountNo();
        account.Iban = IbanHelper.Generate(BankSettings.BankCode, account.AccountNo);
        account.CustomerId = customer.Id;
        account.BranchId = customer.BranchId;
        account.CurrencyCode = currency.Code;
        account.Status = AccountStatus.Active;
        account.OpenedByUserId = user.Id;
    }

    private Customer GetActiveCustomer(long customerId)
    {
        var customer = _uow.Customers.GetById(customerId) ?? throw new EntityNotFoundException("Müşteri", customerId);
        customer.EnsureCanTransact();
        return customer;
    }

    private Currency GetActiveCurrency(string code)
    {
        code = (code ?? string.Empty).Trim().ToUpperInvariant();
        var currency = _uow.Accounts.GetCurrency(code);
        if (currency is null || !currency.IsActive)
            throw new ValidationException($"'{code}' para birimi tanımlı veya aktif değil.");
        return currency;
    }

    private Account Get(long accountId) =>
        _uow.Accounts.GetById(accountId) ?? throw new EntityNotFoundException("Hesap", accountId);
}

public class CardService
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private readonly IUnitOfWork _uow;

    public CardService(IUnitOfWork uow)
    {
        _uow = uow;
    }

    public DebitCard IssueDebit(long accountId, decimal dailyLimit)
    {
        SessionContext.EnsureRole(RoleNames.CustomerRep, RoleNames.BranchManager);
        if (dailyLimit <= 0 || dailyLimit > BankSettings.MaxDebitCardDailyLimit)
            throw new ValidationException($"Günlük limit 0 ile {BankSettings.MaxDebitCardDailyLimit:N2} arasında olmalıdır.");

        var account = _uow.Accounts.GetById(accountId) ?? throw new EntityNotFoundException("Hesap", accountId);
        if (account is not CheckingAccount)
            throw new InvalidStateException("Savings", "Banka kartı yalnızca vadesiz hesaba bağlanabilir.");
        account.EnsureActive();
        account.Customer.EnsureCanTransact();

        var card = new DebitCard
        {
            AccountId = account.Id,
            CustomerId = account.CustomerId,
            DailyLimit = dailyLimit
        };
        Fill(card, account.Customer);
        _uow.Repository<Card>().Add(card);
        _uow.SaveChanges();
        return card;
    }

    public CreditCard IssueCredit(long customerId, decimal creditLimit)
    {
        SessionContext.EnsureRole(RoleNames.CustomerRep, RoleNames.BranchManager);
        var customer = _uow.Customers.GetById(customerId) ?? throw new EntityNotFoundException("Müşteri", customerId);
        customer.EnsureCanTransact();
        EnsureCreditLimitAllowed(customer, creditLimit);

        var card = new CreditCard
        {
            CustomerId = customer.Id,
            CreditLimit = creditLimit,
            CurrentDebt = 0
        };
        Fill(card, customer);
        _uow.Repository<Card>().Add(card);
        _uow.SaveChanges();
        return card;
    }

    public void Block(long cardId)
    {
        SessionContext.EnsureRole(RoleNames.Teller, RoleNames.CustomerRep, RoleNames.BranchManager);
        Get(cardId).Block();
        _uow.SaveChanges();
    }

    public void Activate(long cardId)
    {
        SessionContext.EnsureRole(RoleNames.CustomerRep, RoleNames.BranchManager);
        var card = Get(cardId);
        try
        {
            card.Activate();
        }
        finally
        {
            _uow.SaveChanges(); // süresi dolmuşsa Expired durumu da kaydedilir
        }
    }

    public void Cancel(long cardId)
    {
        SessionContext.EnsureRole(RoleNames.CustomerRep, RoleNames.BranchManager);
        Get(cardId).Cancel();
        _uow.SaveChanges();
    }

    public void ChangeLimit(long cardId, decimal limit)
    {
        SessionContext.EnsureRole(RoleNames.CustomerRep, RoleNames.BranchManager);
        switch (Get(cardId))
        {
            case CreditCard credit:
                var customer = _uow.Customers.GetById(credit.CustomerId)!;
                EnsureCreditLimitAllowed(customer, limit);
                credit.ChangeLimit(limit);
                break;
            case DebitCard debit:
                if (limit <= 0 || limit > BankSettings.MaxDebitCardDailyLimit)
                    throw new ValidationException($"Günlük limit 0 ile {BankSettings.MaxDebitCardDailyLimit:N2} arasında olmalıdır.");
                debit.DailyLimit = limit;
                break;
        }
        _uow.SaveChanges();
    }

    public IReadOnlyList<Card> GetByCustomer(long customerId)
    {
        SessionContext.RequireUser();
        return _uow.Repository<Card>().Find(c => c.CustomerId == customerId);
    }

    private void Fill(Card card, Customer customer)
    {
        card.CardNo = GenerateUniqueCardNo();
        card.HolderName = Truncate(customer.DisplayName.ToUpper(Turkish), 100);
        card.ExpiryDate = EndOfMonth(DateOnly.FromDateTime(DateTime.Today).AddYears(BankSettings.CardValidityYears));
        card.Status = CardStatus.Active;
    }

    private static void EnsureCreditLimitAllowed(Customer customer, decimal limit)
    {
        if (limit <= 0)
            throw new ValidationException("Kart limiti sıfırdan büyük olmalıdır.");

        if (customer is IndividualCustomer { MonthlyIncome: { } income })
        {
            var max = income * BankSettings.CreditLimitIncomeMultiplier;
            if (limit > max && !SessionContext.IsInRole(RoleNames.BranchManager))
                throw new LimitExceededException(max, limit,
                    $"Limit, aylık gelirin {BankSettings.CreditLimitIncomeMultiplier} katını ({max:N2}) aşamaz. Daha yüksek limit için şube müdürü onayı gerekir.");
        }
        else if (customer is IndividualCustomer && !SessionContext.IsInRole(RoleNames.BranchManager))
        {
            throw new InvalidStateException("NoIncome", "Geliri bilinmeyen bireysel müşteriye kredi kartı yalnızca şube müdürü tanımlayabilir.");
        }
    }

    /// <summary>BIN + rastgele haneler + Luhn kontrol hanesi; benzersizlik kontrol edilir.</summary>
    private string GenerateUniqueCardNo()
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var body = BankSettings.CardBin + string.Concat(Enumerable.Range(0, 15 - BankSettings.CardBin.Length)
                                                                     .Select(_ => RandomNumberGenerator.GetInt32(10)));
            var cardNo = body + LuhnCheckDigit(body);
            if (!_uow.Repository<Card>().Any(c => c.CardNo == cardNo))
                return cardNo;
        }
        throw new InvalidStateException("CardNo", "Benzersiz kart numarası üretilemedi; tekrar deneyin.");
    }

    internal static int LuhnCheckDigit(string body)
    {
        var sum = 0;
        for (var i = 0; i < body.Length; i++)
        {
            var digit = body[body.Length - 1 - i] - '0';
            if (i % 2 == 0)
            {
                digit *= 2;
                if (digit > 9) digit -= 9;
            }
            sum += digit;
        }
        return (10 - sum % 10) % 10;
    }

    private static DateOnly EndOfMonth(DateOnly date) =>
        new(date.Year, date.Month, DateTime.DaysInMonth(date.Year, date.Month));

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];

    private Card Get(long cardId) =>
        _uow.Repository<Card>().GetById(cardId) ?? throw new EntityNotFoundException("Kart", cardId);
}
