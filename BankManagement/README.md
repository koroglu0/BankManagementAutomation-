# Banka Yönetim Sistemi: Backend

UML diyagramlarına (`uml_0` … `uml_6`) ve `banka_schema.sql` şemasına göre yazılmış backend katmanları.
UI (WinForms + DevExpress) bu çözümde yoktur; `BankManagement.Business` projesine referans vererek eklenir.

**Teknoloji:** .NET 10 · C# · EF Core 10 · Npgsql (PostgreSQL) · EFCore.NamingConventions (snake_case) · BCrypt

## Projeler

| Proje | İçerik |
|---|---|
| `BankManagement.Entities` | Varlıklar (TPT müşteri, TPH hesap/kart), enum'lar, `IInterestBearing`, `IPasswordHasher`, `BankException` hiyerarşisi. Dış bağımlılığı yok. |
| `BankManagement.DataAccess` | `BankDbContext` (otomatik zaman damgası + denetim kaydı), Fluent API eşlemeleri, `IRepository<T>` + özel depolar, `UnitOfWork` (tek transaction, PostgreSQL hatalarını `BankException`'a çevirme), `DbInitializer`. |
| `BankManagement.Business` | Servisler, `BankOperation` + 7 alt sınıf (Template Method), taksit hesaplayıcıları (Strategy), doğrulama (TCKN, VKN, IBAN), güvenlik (`SessionContext`, BCrypt), yapay zeka (Claude / Gemini / Ollama), DI kaydı. |

## Kurulum

```powershell
createdb -U postgres -h localhost -E UTF8 banka_db
$env:PGCLIENTENCODING = 'UTF8'   # Windows konsolu WIN1254 kullanır; Türkçe karakterli UTF-8 betik için şart
psql -U postgres -h localhost -d banka_db -v ON_ERROR_STOP=1 -f ..\banka_schema.sql
$env:BANK_ADMIN_PASSWORD = "<en az 8 karakter>"   # yalnızca ilk çalıştırmada, ilk Admin için
```

UI tarafında (ör. `Program.cs`):

```csharp
var services = new ServiceCollection()
    .AddBankManagement(connectionString, AiSettings.FromEnvironment()) // AI istemiyorsanız ikinci parametreyi vermeyin
    .BuildServiceProvider();

using (var scope = services.CreateScope())
    DbInitializer.Seed(scope.ServiceProvider.GetRequiredService<BankDbContext>(),
                       scope.ServiceProvider.GetRequiredService<IPasswordHasher>());

// Her form için ayrı kapsam açın (kendi DbContext / UnitOfWork örneği):
using var formScope = services.CreateScope();
var auth = formScope.ServiceProvider.GetRequiredService<AuthService>();
auth.Login("admin", parola);
```

`BaseForm` içinde yalnızca `BankException` yakalayıp `UserMessage`'ı göstermeniz yeterli; tüm iş kuralı hataları bu tipten türer.

### Yapay zeka ortam değişkenleri

`BANK_AI_PROVIDER` (`Claude` | `Gemini` | `Ollama`), `BANK_AI_MODEL`, `BANK_AI_API_KEY` (veya `ANTHROPIC_API_KEY` / `GEMINI_API_KEY`), `BANK_AI_BASE_URL`, `BANK_AI_TIMEOUT`.
Claude için varsayılan model `claude-opus-5-5`. Yapay zeka servisine ulaşılamazsa kredi risk değerlendirmesi kural tabanlı puanlayıcıya düşer.

## Rol yetkileri (Admin her şeye yetkilidir)

| İşlem | Roller |
|---|---|
| Müşteri ekle / güncelle, hesap aç / kapat, kart ver, kredi başvurusu | CustomerRep, BranchManager |
| Para yatırma / çekme / havale, taksit tahsilatı, faiz ödemesi | Teller, BranchManager |
| Kredi onay / ret, işlem iptali, hesap dondurma, ek hesap limiti, raporlar | BranchManager |
| Şube, personel, kredi türü, kullanıcı yönetimi | Admin |

## Diyagramdan küçük sapmalar / eklemeler

- `IPasswordHasher` arayüzü **Entities**'e taşındı: `DbInitializer` (DataAccess) onu kullanıyor, DataAccess ise Business'a bağımlı olamaz.
- `IRepository<T>`'ye `Query()`, `IAccountRepository`'ye `GetCurrency/GetCurrencies` eklendi (rapor sorguları ve doğal anahtarlı `Currency` için).
- `IAiClient`'a `ModelName`, `LlmLoanRiskScorer`'a isteğe bağlı yedek puanlayıcı eklendi.
- `TransactionService.Run` bir `Func<BankOperation>` alıyor. Böylece hesaplar transaction açıldıktan sonra `FOR UPDATE` ile kilitlenip operasyon öyle oluşturuluyor. Kredi için `DisburseLoan` / `PayLoanInstallment` metotları eklendi.
- Diyagramda olmayan `UserService` eklendi (UserForm için kullanıcı oluşturma, rol değiştirme, parola sıfırlama, kilit açma).
- Eşzamanlılık: `accounts`, `loans`, `loan_installments` için PostgreSQL `xmin` sütunu iyimser kilit olarak kullanılıyor.

## Şemayla ilgili not

`protect_transaction()` trigger'ında `TG_OP = 'Delete'` karşılaştırması hiçbir zaman tutmuyordu, çünkü PostgreSQL `TG_OP` değerini büyük harfle (`'DELETE'`) verir.
`banka_schema.sql` içinde `'DELETE'` olarak düzeltildi. Şemayı eski sürümle kurduysanız, yalnızca fonksiyonu güncellemek yeterli:

```sql
CREATE OR REPLACE FUNCTION bank.protect_transaction() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'İşlem kayıtları silinemez; iptal için ters kayıt (Reversal) oluşturun.'
            USING ERRCODE = 'restrict_violation';
    END IF;
    IF (to_jsonb(NEW) - 'status') IS DISTINCT FROM (to_jsonb(OLD) - 'status') THEN
        RAISE EXCEPTION 'İşlem kaydında yalnızca status alanı güncellenebilir.'
            USING ERRCODE = 'restrict_violation';
    END IF;
    RETURN NEW;
END;
$$;
```
