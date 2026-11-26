using System.Linq.Expressions;
using BankManagement.Entities;
using BankManagement.Entities.Enums;

namespace BankManagement.DataAccess.Repositories;

/// <summary>Genel depo sözleşmesi.</summary>
public interface IRepository<T> where T : BaseEntity
{
    T? GetById(long id);
    IReadOnlyList<T> GetAll();
    IReadOnlyList<T> Find(Expression<Func<T, bool>> predicate);
    bool Any(Expression<Func<T, bool>> predicate);
    void Add(T entity);
    void Update(T entity);
    void Remove(T entity);

    /// <summary>Rapor / özel sorgular için birleştirilebilir sorgu kökü.</summary>
    IQueryable<T> Query();
}

public interface IUserRepository : IRepository<User>
{
    /// <summary>Büyük/küçük harf duyarsız; Role ve Employee (+Branch) yüklenmiş döner.</summary>
    User? GetByUsername(string username);
}

public interface ICustomerRepository : IRepository<Customer>
{
    Customer? GetByCustomerNo(string customerNo);

    /// <summary>TCKN (bireysel) veya vergi no (kurumsal) ile arar.</summary>
    Customer? GetByIdentityNumber(string no);

    /// <summary>Müşteri no, ad-soyad, unvan, TCKN, vergi no, telefon veya e-postada arar.</summary>
    IReadOnlyList<Customer> Search(string text);

    Customer? GetWithAccounts(long id);

    /// <summary>bank.v_customer_overview görünümü.</summary>
    IReadOnlyList<CustomerOverview> GetOverview();
}

public interface IAccountRepository : IRepository<Account>
{
    Account? GetByIban(string iban);
    IReadOnlyList<Account> GetByCustomer(long customerId);

    /// <summary>
    /// Satırı SELECT ... FOR UPDATE ile kilitleyerek okur (açık bir transaction içinde çağrılmalı).
    /// Aynı hesaba eşzamanlı para hareketlerinin bakiyeyi bozmasını engeller.
    /// </summary>
    Account? GetForUpdate(long id);

    /// <summary>account_no_seq sırasından 16 haneli yeni hesap numarası.</summary>
    string NextAccountNo();

    /// <summary>Para birimi (doğal anahtarlı olduğu için genel depo yerine burada).</summary>
    Currency? GetCurrency(string code);

    IReadOnlyList<Currency> GetCurrencies(bool onlyActive = true);
}

public interface ILoanRepository : IRepository<Loan>
{
    Loan? GetWithInstallments(long id);
    IReadOnlyList<Loan> GetByCustomer(long customerId);
    IReadOnlyList<LoanInstallment> GetOverdueInstallments(DateOnly asOf);
}

public interface ITransactionRepository : IRepository<Transaction>
{
    Transaction? GetByReferenceNo(string referenceNo);

    /// <summary>Hesap ekstresi: [from, to) aralığındaki hareketler, eskiden yeniye.</summary>
    IReadOnlyList<AccountMovement> GetStatement(long accountId, DateTime from, DateTime to);

    /// <summary>Hesaptan verilen günde verilen tipte çıkan (Debit) toplam tutar.</summary>
    decimal GetDailyTotal(long accountId, TransactionType type, DateOnly day);
}
