// Banka Yönetim Sistemi - örnek veri yükleyici
// ---------------------------------------------------------------------------
// Her rolden (Şube Müdürü, Gişe Görevlisi, Müşteri Temsilcisi) personel + kullanıcı hesabı oluşturur,
// ardından bu kullanıcılarla oturum açıp kendi yetkileri dahilinde müşteri, hesap, kart, para hareketi
// ve kredi verisi girer. Böylece denetim kayıtlarında her işlem gerçek kullanıcısıyla görünür.
//
// Parolalar rastgele üretilir ve yalnızca 'test-kullanicilari.txt' dosyasına yazılır (.gitignore'da).
// Bağlantı: BANK_DB_CONNECTION ortam değişkeni veya çalışırken sorulan bilgiler.
// Tekrar çalıştırılırsa veriler zaten yüklüyse hiçbir şey yapmaz.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BankManagement.Business;
using BankManagement.Business.Security;
using BankManagement.Business.Services;
using BankManagement.Business.Validation;
using BankManagement.DataAccess.Context;
using BankManagement.Entities;
using BankManagement.Entities.Enums;
using BankManagement.Entities.Exceptions;
using BankManagement.Entities.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");

// Örnek veri yüklerken gerçek yapay zeka servisine istek atılmasın (risk analizi kural tabanlı yapılır).
foreach (var name in new[] { "ANTHROPIC_API_KEY", "GEMINI_API_KEY", "BANK_AI_API_KEY", "BANK_AI_PROVIDER" })
    Environment.SetEnvironmentVariable(name, null);

// --self-test: aynı yükleme önce geçici bir veritabanında denenir (gerçek veritabanına dokunulmaz) ve sonra silinir.
var selfTest = args.Contains("--self-test");
const string CheckDb = "banka_seed_check";
string? adminConnection = null;
string connectionString;
string credentialsFile;

if (selfTest)
{
    adminConnection = AskConnection("postgres");
    connectionString = new NpgsqlConnectionStringBuilder(adminConnection) { Database = CheckDb }.ConnectionString;
    credentialsFile = Path.Combine(Path.GetTempPath(), $"seed-check-{Guid.NewGuid():N}.txt");
    ExecAdmin($"DROP DATABASE IF EXISTS {CheckDb} WITH (FORCE)");
    ExecAdmin($"CREATE DATABASE {CheckDb} ENCODING 'UTF8' TEMPLATE template0");
    RunSchema(new NpgsqlConnectionStringBuilder(connectionString));
    Console.WriteLine($"Geçici {CheckDb} veritabanı kuruldu.");
}
else
{
    connectionString = Environment.GetEnvironmentVariable("BANK_DB_CONNECTION") ?? AskConnection("banka_db");
    credentialsFile = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "test-kullanicilari.txt"));
}

var provider = new ServiceCollection().AddBankManagement(connectionString).BuildServiceProvider();
T Use<T>(Func<IServiceProvider, T> body)
{
    using var scope = provider.CreateScope();
    return body(scope.ServiceProvider);
}

void Do(Action<IServiceProvider> body)
{
    using var scope = provider.CreateScope();
    body(scope.ServiceProvider);
}

var staff = new (string Username, string First, string Last, string Title, string Role, string Branch, int Seed)[]
{
    ("selin.aydin",  "Selin", "Aydın",  "Şube Müdürü",         RoleNames.BranchManager, "0002", 201),
    ("burak.sahin",  "Burak", "Şahin",  "Şube Müdürü",         RoleNames.BranchManager, "0003", 202),
    ("elif.celik",   "Elif",  "Çelik",  "Gişe Yetkilisi",      RoleNames.Teller,        "0002", 203),
    ("can.ozturk",   "Can",   "Öztürk", "Gişe Yetkilisi",      RoleNames.Teller,        "0002", 204),
    ("deniz.koc",    "Deniz", "Koç",    "Gişe Yetkilisi",      RoleNames.Teller,        "0003", 205),
    ("merve.yildiz", "Merve", "Yıldız", "Müşteri Temsilcisi",  RoleNames.CustomerRep,   "0002", 206),
    ("emre.arslan",  "Emre",  "Arslan", "Müşteri Temsilcisi",  RoleNames.CustomerRep,   "0003", 207),
    ("ayse.kurt",    "Ayşe",  "Kurt",   "Müşteri Temsilcisi",  RoleNames.CustomerRep,   "0002", 208),
};

var passwords = new Dictionary<string, string>();

try
{
if (selfTest)
{
    using var scope = provider.CreateScope();
    DbInitializer.Seed(scope.ServiceProvider.GetRequiredService<BankDbContext>(),
                       scope.ServiceProvider.GetRequiredService<IPasswordHasher>(), NewPassword());
}

// ------------------------------------------------------------------ ön kontroller
var state = Use(sp =>
{
    var db = sp.GetRequiredService<BankDbContext>();
    return (HasAdmin: db.Users.Any(u => u.Role.Name == RoleNames.Admin),
            AlreadyLoaded: db.Users.Any(u => u.Username == "selin.aydin"));
});
if (!state.HasAdmin)
{
    Console.WriteLine("Veritabanında Admin kullanıcısı yok. Önce uygulamayı bir kez çalıştırıp ilk kurulumda yönetici parolasını belirleyin.");
    return 1;
}
if (state.AlreadyLoaded)
{
    Console.WriteLine("Örnek veriler zaten yüklü (selin.aydin kullanıcısı mevcut). Hiçbir şey değiştirilmedi.");
    return 0;
}

// ------------------------------------------------------------------ 1) şubeler, personel, kullanıcılar
Section("Şubeler, personel ve kullanıcılar");


Do(sp =>
{
    var db = sp.GetRequiredService<BankDbContext>();
    var hasher = sp.GetRequiredService<IPasswordHasher>();

    var branches = new Dictionary<string, Branch>();
    foreach (var (code, name, city, district, phone) in new[]
             {
                 ("0002", "Kadıköy Şubesi", "İstanbul", "Kadıköy", "0216 330 10 20"),
                 ("0003", "Çankaya Şubesi", "Ankara", "Çankaya", "0312 440 20 30")
             })
    {
        var branch = db.Branches.FirstOrDefault(b => b.BranchCode == code);
        if (branch is null)
        {
            branch = new Branch { BranchCode = code, Name = name, City = city, District = district, Phone = phone, IsActive = true };
            new BranchValidator().Validate(branch).ThrowIfInvalid();
            db.Branches.Add(branch);
        }
        branches[code] = branch;
    }

    var roles = db.Roles.ToDictionary(r => r.Name);
    foreach (var s in staff)
    {
        var employee = new Employee
        {
            Branch = branches[s.Branch],
            NationalId = Tckn(s.Seed),
            FirstName = s.First,
            LastName = s.Last,
            Email = $"{s.Username}@banka.local",
            Phone = $"0532 600 {s.Seed % 100:00} {s.Seed % 89 + 10:00}",
            Title = s.Title,
            HireDate = new DateOnly(2018 + s.Seed % 6, 1 + s.Seed % 12, 1),
            IsActive = true
        };
        new EmployeeValidator().Validate(employee).ThrowIfInvalid();

        var password = NewPassword();
        passwords[s.Username] = password;
        db.Users.Add(new User
        {
            Employee = employee,
            Role = roles[s.Role],
            Username = s.Username,
            PasswordHash = hasher.Hash(password),
            IsActive = true
        });
    }
    db.SaveChanges();
});

WriteCredentials();
foreach (var s in staff)
    Console.WriteLine($"  + {s.Username,-13} {RoleTr(s.Role),-20} {(s.Branch == "0002" ? "Kadıköy" : "Çankaya")}");

// ------------------------------------------------------------------ 2) müşteri temsilcileri: müşteri, hesap, kart, kredi başvurusu
Section("Müşteri temsilcisi işlemleri");

var loanTypes = As("merve.yildiz", sp => sp.GetRequiredService<LoanTypeService>().GetActive().ToDictionary(t => t.Name.Split(' ')[0]));

long NewIndividual(string user, int seed, string first, string last, DateOnly birth, string job, decimal? income, string phone, string city) =>
    As(user, sp => sp.GetRequiredService<CustomerService>().Create(new IndividualCustomer
    {
        NationalId = Tckn(seed), FirstName = first, LastName = last, BirthDate = birth, Occupation = job,
        MonthlyIncome = income, Phone = phone, City = city,
        Email = $"{Ascii(first)}.{Ascii(last)}@example.com"
    }).Id);

long NewCorporate(string user, string first9, string company, string office, string contact, string phone, string city) =>
    As(user, sp => sp.GetRequiredService<CustomerService>().Create(new CorporateCustomer
    {
        TaxNo = Vkn(first9), CompanyName = company, TaxOffice = office, ContactPerson = contact, Phone = phone, City = city
    }).Id);

Account Checking(string user, long customer, string currency = "TRY") =>
    As(user, sp => (Account)sp.GetRequiredService<AccountService>().OpenChecking(customer, currency, 0));

// Kadıköy (Merve Yıldız, Ayşe Kurt)
var ahmet = NewIndividual("merve.yildiz", 301, "Ahmet", "Yılmaz", new(1985, 3, 14), "Öğretmen", 38_000, "0532 410 11 22", "İstanbul");
var zeynep = NewIndividual("merve.yildiz", 302, "Zeynep", "Kaya", new(1992, 7, 8), "Yazılım Uzmanı", 62_000, "0533 520 33 44", "İstanbul");
var mustafa = NewIndividual("ayse.kurt", 303, "Mustafa", "Demir", new(1958, 11, 23), "Emekli", 24_000, "0535 630 55 66", "İstanbul");
var gul = NewIndividual("ayse.kurt", 304, "Gül", "Aksoy", new(2001, 2, 2), "Öğrenci", null, "0536 740 77 88", "İstanbul");
var moda = NewCorporate("merve.yildiz", "472038615", "Moda Gıda Ltd. Şti.", "Kadıköy", "Hakan Moda", "0216 345 67 89", "İstanbul");

// Çankaya (Emre Arslan)
var fatma = NewIndividual("emre.arslan", 305, "Fatma", "Şahin", new(1988, 1, 30), "Doktor", 85_000, "0537 850 99 00", "Ankara");
var ali = NewIndividual("emre.arslan", 306, "Ali", "Vural", new(1996, 9, 12), "Mimar", 41_000, "0538 960 12 34", "Ankara");
var anadolu = NewCorporate("emre.arslan", "581290347", "Anadolu Lojistik A.Ş.", "Çankaya", "Serkan Ünal", "0312 456 78 90", "Ankara");

var aAhmet = Checking("merve.yildiz", ahmet);
var aAhmetUsd = Checking("merve.yildiz", ahmet, "USD");
var aZeynep = Checking("merve.yildiz", zeynep);
var aZeynepSav = As("merve.yildiz", sp => sp.GetRequiredService<AccountService>()
    .OpenSavings(zeynep, "TRY", 45, DateOnly.FromDateTime(DateTime.Today.AddDays(180))));
var aMustafa = Checking("ayse.kurt", mustafa);
var aMustafaSav = As("ayse.kurt", sp => sp.GetRequiredService<AccountService>()
    .OpenSavings(mustafa, "TRY", 42, DateOnly.FromDateTime(DateTime.Today.AddDays(90))));
var aGul = Checking("ayse.kurt", gul);
var aModa = Checking("merve.yildiz", moda);
var aFatma = Checking("emre.arslan", fatma);
var aFatmaEur = Checking("emre.arslan", fatma, "EUR");
var aAli = Checking("emre.arslan", ali);
var aAnadolu = Checking("emre.arslan", anadolu);
Console.WriteLine("  8 müşteri (6 bireysel, 2 kurumsal), 12 hesap açıldı.");

As("merve.yildiz", sp => sp.GetRequiredService<CardService>().IssueDebit(aAhmet.Id, 10_000));
As("merve.yildiz", sp => sp.GetRequiredService<CardService>().IssueDebit(aZeynep.Id, 20_000));
As("merve.yildiz", sp => sp.GetRequiredService<CardService>().IssueCredit(zeynep, 100_000));
As("ayse.kurt", sp => sp.GetRequiredService<CardService>().IssueDebit(aMustafa.Id, 5_000));
As("emre.arslan", sp => sp.GetRequiredService<CardService>().IssueDebit(aFatma.Id, 15_000));
As("emre.arslan", sp => sp.GetRequiredService<CardService>().IssueCredit(fatma, 150_000));
As("emre.arslan", sp => sp.GetRequiredService<CardService>().IssueCredit(anadolu, 250_000));
Console.WriteLine("  7 kart verildi (4 banka kartı, 3 kredi kartı).");

// ------------------------------------------------------------------ 3) gişe görevlileri: para hareketleri
Section("Gişe görevlisi işlemleri");

void Deposit(string user, Account a, decimal amount, string note) =>
    As(user, sp => sp.GetRequiredService<TransactionService>().Deposit(a.Id, amount, note));

Deposit("elif.celik", aAhmet, 25_000, "Maaş");
Deposit("elif.celik", aAhmetUsd, 2_000, "Döviz yatırma");
Deposit("elif.celik", aZeynep, 80_000, "Maaş");
Deposit("can.ozturk", aZeynepSav, 150_000, "Vadeli hesap açılış");
Deposit("can.ozturk", aMustafa, 12_000, "Emekli maaşı");
Deposit("can.ozturk", aMustafaSav, 300_000, "Vadeli hesap açılış");
Deposit("can.ozturk", aGul, 3_500, "Burs");
Deposit("elif.celik", aModa, 400_000, "Sermaye");
Deposit("deniz.koc", aFatma, 60_000, "Maaş");
Deposit("deniz.koc", aFatmaEur, 5_000, "Döviz yatırma");
Deposit("deniz.koc", aAli, 18_000, "Maaş");
Deposit("deniz.koc", aAnadolu, 900_000, "Sermaye");

As("can.ozturk", sp => sp.GetRequiredService<TransactionService>().Withdraw(aMustafa.Id, 1_500, "Nakit çekim"));
As("elif.celik", sp => sp.GetRequiredService<TransactionService>().Withdraw(aZeynep.Id, 4_000, "Nakit çekim"));
As("deniz.koc", sp => sp.GetRequiredService<TransactionService>().Withdraw(aAli.Id, 2_000, "Nakit çekim"));
As("elif.celik", sp => sp.GetRequiredService<TransactionService>().Transfer(aModa.Id, aAhmet.Iban, 7_500, "Kira ödemesi"));
As("elif.celik", sp => sp.GetRequiredService<TransactionService>().Transfer(aZeynep.Id, aGul.Iban, 1_250, "Harçlık"));
As("deniz.koc", sp => sp.GetRequiredService<TransactionService>().Transfer(aAnadolu.Id, aFatma.Iban, 15_000, "Danışmanlık bedeli"));
var wrong = As("can.ozturk", sp => sp.GetRequiredService<TransactionService>().Deposit(aGul.Id, 9_000, "Hatalı tutar"));
Console.WriteLine("  13 yatırma, 3 çekme, 3 havale yapıldı.");

// ------------------------------------------------------------------ 4) kredi başvuruları (temsilci) ve kararlar (müdür)
Section("Kredi başvuruları ve müdür kararları");

long Apply(string user, long customer, string type, Account a, decimal amount, int term) =>
    As(user, sp => sp.GetRequiredService<LoanService>().Apply(customer, loanTypes[type].Id, a.Id, amount, term).Id);

var lAhmet = Apply("merve.yildiz", ahmet, "İhtiyaç", aAhmet, 60_000, 24);
var lZeynep = Apply("merve.yildiz", zeynep, "Taşıt", aZeynep, 400_000, 36);
var lMustafa = Apply("ayse.kurt", mustafa, "İhtiyaç", aMustafa, 150_000, 36);
var lModa = Apply("merve.yildiz", moda, "İhtiyaç", aModa, 250_000, 24);
var lFatma = Apply("emre.arslan", fatma, "İhtiyaç", aFatma, 100_000, 24);
var lAnadolu = Apply("emre.arslan", anadolu, "Taşıt", aAnadolu, 1_500_000, 48);
var lAli = Apply("emre.arslan", ali, "Konut", aAli, 2_500_000, 120);

foreach (var (user, loan) in new[] { ("selin.aydin", lAhmet), ("selin.aydin", lZeynep), ("selin.aydin", lMustafa),
                                     ("merve.yildiz", lModa), ("burak.sahin", lFatma), ("emre.arslan", lAnadolu) })
    As(user, sp => sp.GetRequiredService<LoanService>().AssessRisk(loan).GetAwaiter().GetResult());

As("selin.aydin", sp => sp.GetRequiredService<LoanService>().Approve(lAhmet));
As("selin.aydin", sp => sp.GetRequiredService<LoanService>().Approve(lZeynep));
As("selin.aydin", sp => sp.GetRequiredService<LoanService>().Reject(lMustafa, "Aylık gelire göre taksit yükü yüksek; daha düşük tutarla yeniden başvurabilir."));
As("burak.sahin", sp => sp.GetRequiredService<LoanService>().Approve(lFatma));
Console.WriteLine("  7 başvuru: 3 onaylandı, 1 reddedildi, 3 onay bekliyor (Moda Gıda, Anadolu Lojistik, Ali Vural).");

// İlk taksitler gişeden tahsil edilir.
foreach (var (user, loan) in new[] { ("elif.celik", lAhmet), ("deniz.koc", lFatma) })
{
    var first = As(user, sp => sp.GetRequiredService<LoanService>().GetWithInstallments(loan).NextUnpaidInstallment()!.Id);
    As(user, sp => sp.GetRequiredService<LoanService>().PayInstallment(first));
}
Console.WriteLine("  2 kredinin ilk taksiti tahsil edildi.");

// ------------------------------------------------------------------ 5) müdür işlemleri
Section("Şube müdürü işlemleri");
As("selin.aydin", sp => { sp.GetRequiredService<AccountService>().SetOverdraftLimit(aZeynep.Id, 10_000); return 0; });
As("selin.aydin", sp => sp.GetRequiredService<TransactionService>().Reverse(wrong.Id, "Gişede hatalı tutar girildi"));
As("burak.sahin", sp => { sp.GetRequiredService<AccountService>().SetOverdraftLimit(aAli.Id, 5_000); return 0; });
Console.WriteLine("  2 hesaba ek hesap limiti tanımlandı, 1 hatalı işlem ters kayıtla iptal edildi.");

Console.WriteLine();
var counts = Use(sp =>
{
    var db = sp.GetRequiredService<BankDbContext>();
    return $"kullanıcı {db.Users.Count()}, müşteri {db.Customers.Count()}, hesap {db.Accounts.Count()}, kart {db.Cards.Count()}, " +
           $"işlem {db.Transactions.Count()}, kredi {db.Loans.Count()}, denetim kaydı {db.AuditLogs.Count()}";
});
Console.WriteLine($"Veritabanı özeti: {counts}");
if (selfTest)
{
    Console.WriteLine("SELF-TEST BAŞARILI: tüm adımlar hatasız çalıştı. Gerçek veritabanına henüz hiçbir şey yazılmadı.");
}
else
{
    Console.WriteLine("Örnek veriler yüklendi.");
    Console.WriteLine($"Kullanıcı adları ve parolalar: {credentialsFile}");
}
return 0;
}
catch (Exception ex)
{
    Console.WriteLine();
    Console.WriteLine("HATA: " + (ex is BankException b ? b.UserMessage : ex.Message));
    if (ex.InnerException is BankException inner) Console.WriteLine("  " + inner.UserMessage);
    return 1;
}
finally
{
    provider.Dispose();
    if (selfTest)
    {
        NpgsqlConnection.ClearAllPools();
        try { ExecAdmin($"DROP DATABASE IF EXISTS {CheckDb} WITH (FORCE)"); Console.WriteLine($"Geçici {CheckDb} veritabanı silindi."); }
        catch (Exception ex) { Console.WriteLine($"{CheckDb} silinemedi: {ex.Message}"); }
        try { File.Delete(credentialsFile); } catch { }
    }
}

// ------------------------------------------------------------------ yardımcılar

// Verilen kullanıcıyla oturum açıp işlemi yapar; böylece yetki kontrolleri ve denetim kayıtları gerçek kullanıcıyla çalışır.
T As<T>(string username, Func<IServiceProvider, T> body)
{
    Do(sp => sp.GetRequiredService<AuthService>().Login(username, passwords[username]));
    try
    {
        return Use(body);
    }
    catch (BankException ex)
    {
        throw new InvalidOperationException($"{username}: {ex.UserMessage}", ex);
    }
    finally
    {
        Do(sp => sp.GetRequiredService<AuthService>().Logout());
    }
}

void WriteCredentials()
{
    var sb = new StringBuilder();
    sb.AppendLine("# Örnek veri kullanıcıları - yalnızca yerel test / demo içindir. Bu dosya .gitignore ile repoya gönderilmez.");
    sb.AppendLine($"# Oluşturulma: {DateTime.Now:dd.MM.yyyy HH:mm}");
    sb.AppendLine();
    sb.AppendLine($"{"Kullanıcı adı",-14} {"Parola",-16} {"Rol",-20} Şube");
    foreach (var s in staff)
        sb.AppendLine($"{s.Username,-14} {passwords[s.Username],-16} {RoleTr(s.Role),-20} {(s.Branch == "0002" ? "Kadıköy Şubesi" : "Çankaya Şubesi")}");
    File.WriteAllText(credentialsFile, sb.ToString(), new UTF8Encoding(true));
}

void ExecAdmin(string sql)
{
    using var connection = new NpgsqlConnection(adminConnection);
    connection.Open();
    using var command = new NpgsqlCommand(sql, connection);
    command.ExecuteNonQuery();
}

static void RunSchema(NpgsqlConnectionStringBuilder target)
{
    var schema = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "..", "banka_schema.sql"));
    var psql = Directory.GetDirectories(@"C:\Program Files\PostgreSQL").OrderDescending()
                        .Select(d => Path.Combine(d, "bin", "psql.exe")).First(File.Exists);
    var psi = new System.Diagnostics.ProcessStartInfo(psql)
    {
        RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false,
        StandardErrorEncoding = Encoding.UTF8, StandardOutputEncoding = Encoding.UTF8
    };
    foreach (var arg in new[] { "-h", target.Host!, "-p", target.Port.ToString(), "-U", target.Username!, "-d", target.Database!,
                                "-q", "-v", "ON_ERROR_STOP=1", "-f", schema })
        psi.ArgumentList.Add(arg);
    psi.Environment["PGPASSWORD"] = target.Password;
    psi.Environment["PGCLIENTENCODING"] = "UTF8";
    using var process = System.Diagnostics.Process.Start(psi)!;
    var error = process.StandardError.ReadToEnd();
    process.StandardOutput.ReadToEnd();
    process.WaitForExit();
    if (process.ExitCode != 0) throw new InvalidOperationException("Şema kurulamadı: " + error);
}

static void Section(string title) => Console.WriteLine($"{Environment.NewLine}== {title} ==");

static string RoleTr(string role) => role switch
{
    RoleNames.BranchManager => "Şube Müdürü",
    RoleNames.Teller => "Gişe Görevlisi",
    RoleNames.CustomerRep => "Müşteri Temsilcisi",
    _ => role
};

static string NewPassword()
{
    const string letters = "abcdefghjkmnpqrstuvwxyz";
    var sb = new StringBuilder("Test");
    for (var i = 0; i < 4; i++) sb.Append(letters[RandomNumberGenerator.GetInt32(letters.Length)]);
    sb.Append(RandomNumberGenerator.GetInt32(1000, 10000));
    return sb.ToString();
}

static string Ascii(string text) => text.ToLowerInvariant()
    .Replace('ç', 'c').Replace('ğ', 'g').Replace('ı', 'i').Replace('ö', 'o').Replace('ş', 's').Replace('ü', 'u');

static string Tckn(int seed)
{
    var d = new int[11];
    var body = (100_000_000 + seed * 7919).ToString("D9");
    for (var i = 0; i < 9; i++) d[i] = body[i] - '0';
    if (d[0] == 0) d[0] = 1;
    d[9] = (((d[0] + d[2] + d[4] + d[6] + d[8]) * 7 - (d[1] + d[3] + d[5] + d[7])) % 10 + 10) % 10;
    d[10] = d.Take(10).Sum() % 10;
    return string.Concat(d);
}

static string Vkn(string first9)
{
    for (var c = 0; c < 10; c++)
        if (TaxNoValidator.IsValid(first9 + c)) return first9 + c;
    throw new InvalidOperationException("Geçerli vergi no üretilemedi: " + first9);
}

static string AskConnection(string defaultDatabase)
{
    string Ask(string label, string fallback)
    {
        Console.Write($"{label} [{fallback}]: ");
        var value = Console.ReadLine();
        return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
    }

    var host = Ask("Sunucu", "localhost");
    var port = int.Parse(Ask("Port", "5432"));
    var database = defaultDatabase == "postgres" ? "postgres" : Ask("Veritabanı", defaultDatabase);
    var user = Ask("Kullanıcı", "postgres");
    Console.Write("Parola: ");
    var password = ReadMasked();

    var cs = new NpgsqlConnectionStringBuilder { Host = host, Port = port, Database = database, Username = user, Password = password }.ConnectionString;
    using (var connection = new NpgsqlConnection(cs)) connection.Open(); // bağlantı hatası burada anlaşılır biçimde görünsün
    return cs;
}

static string ReadMasked()
{
    var sb = new StringBuilder();
    while (true)
    {
        var key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Enter) break;
        if (key.Key == ConsoleKey.Backspace) { if (sb.Length > 0) sb.Length--; continue; }
        if (!char.IsControl(key.KeyChar)) sb.Append(key.KeyChar);
    }
    Console.WriteLine();
    return sb.ToString();
}
