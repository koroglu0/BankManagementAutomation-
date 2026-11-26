# Banka Yönetim Otomasyonu

Banka şubelerinde müşteri, hesap, kart, para hareketi ve kredi süreçlerini yöneten, katmanlı mimariyle yazılmış bir **Windows Forms masaüstü uygulaması**.
Nesne Tabanlı Programlama dersi dönem projesidir.

## Özellikler

- **Rol tabanlı giriş:** Sistem Yöneticisi, Şube Müdürü, Gişe Görevlisi, Müşteri Temsilcisi. Parolalar BCrypt ile saklanır; 5 hatalı denemede hesap 15 dakika kilitlenir.
- **Müşteri yönetimi:** Bireysel ve kurumsal müşteri ekleme, düzenleme, pasife alma ve bloke etme. TCKN ve VKN algoritmayla doğrulanır.
- **Hesaplar:**
  - Vadesiz ve vadeli hesaplar; TL, USD, EUR ve GBP para birimleri.
  - IBAN üretimi ve doğrulaması, ek hesap limiti, hesap dondurma ve kapatma.
- **Gişe işlemleri:**
  - Para yatırma, para çekme, havale ve vadeli hesap faizi ödemesi.
  - Günlük limitler uygulanır; hesaplar satır kilidiyle korunur.
- **İşlem iptali:** İşlem kayıtları silinmez; iptal, ters kayıtla yapılır.
- **Kartlar:** Banka kartı ve kredi kartı verilir. Kart numaraları Luhn algoritmasıyla üretilir ve ekranda maskeli gösterilir.
- **Krediler:**
  - Başvuru ve ödeme planı önizlemesi.
  - Risk analizi, onay (dört göz ilkesi), ret ve taksit tahsilatı.
- **Raporlar:** Şube özeti, günlük işlem hacmi grafiği ve müşteri portföyü. Raporlar CSV olarak dışa aktarılabilir.
- **Denetim kayıtları:** Her ekleme, güncelleme ve silme ile giriş/çıkış, onay ve dışa aktarma işlemleri otomatik kaydedilir.
- **Yapay zeka:**
  - Personel için soru-cevap asistanı (Claude, Gemini veya yerel Ollama).
  - Yapay zeka destekli kredi risk değerlendirmesi. Yapay zeka yoksa kural tabanlı puanlamaya düşer. Modele müşteri kişisel verisi gönderilmez.

## Teknolojiler

| Alan | Kullanılan |
|---|---|
| Dil / platform | C#, .NET 10 |
| Arayüz | Windows Forms |
| Veritabanı | PostgreSQL 18 |
| Veri erişimi | Entity Framework Core 10 + Npgsql |
| Güvenlik | BCrypt.Net, Windows DPAPI (kayıtlı bağlantı parolası) |
| Yapay zeka | Anthropic Claude / Google Gemini / Ollama (HttpClient ile) |

## Mimari

```
BankManagement/
├─ src/
│  ├─ BankManagement.Entities    Varlıklar, enum'lar, arayüzler, istisna hiyerarşisi (dış bağımlılık yok)
│  ├─ BankManagement.DataAccess  DbContext, Fluent API eşlemeleri, Repository + UnitOfWork
│  ├─ BankManagement.Business    Servisler, işlem operasyonları, doğrulama, güvenlik, yapay zeka
│  └─ BankManagement.UI          Windows Forms arayüzü
└─ tools/
   └─ BankManagement.TestData    Örnek veri yükleyici (demo için)
banka_schema.sql                 Veritabanı şeması (tablolar, görünümler, trigger'lar, başlangıç verileri)
er_diyagrami.png, uml_*.png      ER ve UML diyagramları
```

Projede kullanılan OOP kavramları ve tasarım kalıpları:

- **Kalıtım ve çok biçimlilik:**
  - `Customer`: bireysel ve kurumsal müşteri.
  - `Account`: vadesiz ve vadeli hesap.
  - `Card`: banka kartı ve kredi kartı.
  - `BankOperation`: 7 işlem türü.
- **Soyut sınıf ve arayüz:** `IRepository<T>`, `IUnitOfWork`, `IAiClient`, `ILoanRiskScorer`, `IInstallmentCalculator`, `IInterestBearing`.
- **Generic yapılar:**
  - Veri ve iş katmanında `Repository<T>`, `CrudService<T>`.
  - Arayüzde `EntityGrid<T>`, `EntityEditForm<T>`, `CrudListForm<T>`.
- **Kapsülleme:** Bakiye yalnızca `Deposit` / `Withdraw` ile değişir. Kredi durumu dışarıdan atanamaz; yalnızca durum geçiş metotlarıyla değişir.
- **Tasarım kalıpları:**
  - Template Method: `BankOperation`, `BaseForm`, `EntityEditForm<T>`.
  - Strategy: taksit hesaplayıcıları.
  - Factory: `AiClientFactory`.
  - Repository + Unit of Work.
- **İstisna yönetimi:** Tüm iş kuralı hataları `BankException` hiyerarşisinden türer. Arayüz bunları yakalayıp kullanıcıya Türkçe mesaj gösterir.

## Kurulum

Gerekenler: .NET 10 SDK, PostgreSQL. Visual Studio 2026 isteğe bağlıdır; `dotnet` komut satırı da yeterlidir.

1. Veritabanını ve şemayı kurun:

   ```powershell
   createdb -U postgres -h localhost -E UTF8 banka_db
   $env:PGCLIENTENCODING = 'UTF8'
   psql -U postgres -h localhost -d banka_db -v ON_ERROR_STOP=1 -f banka_schema.sql
   ```

2. Uygulamayı çalıştırın. Visual Studio'da `BankManagement/BankManagement.slnx` dosyasını açıp **BankManagement.UI** projesini başlatabilir ya da şu komutu kullanabilirsiniz:

   ```powershell
   dotnet run --project BankManagement/src/BankManagement.UI
   ```

3. İlk açılışta:
   - Bağlantı penceresine PostgreSQL bilgilerini girin. Bu bilgiler repoya değil, `%APPDATA%\BankManagement` klasörüne kaydedilir.
   - Veritabanında hiç kullanıcı yoksa `admin` hesabının parolasını belirleyin.

4. İsterseniz örnek verileri yükleyin. Bu adım her rolden test kullanıcısı ile örnek müşteri, hesap, işlem ve kredi verisi oluşturur. Parolalar yalnızca yerel `BankManagement/test-kullanicilari.txt` dosyasına yazılır; bu dosya repoya gönderilmez.

   ```powershell
   dotnet run --project BankManagement/tools/BankManagement.TestData
   ```

### Yapay zeka (isteğe bağlı)

API anahtarları koda veya repoya yazılmaz. Uygulamayı başlatmadan önce ortam değişkenini ayarlayın:

| Sağlayıcı | Ortam değişkenleri |
|---|---|
| Claude | `ANTHROPIC_API_KEY` (varsayılan model `claude-opus-5-5`) |
| Gemini | `BANK_AI_PROVIDER=Gemini`, `GEMINI_API_KEY` |
| Ollama (yerel) | `BANK_AI_PROVIDER=Ollama`, isteğe bağlı `BANK_AI_MODEL` |

Bağlantı dizesi isterseniz `BANK_DB_CONNECTION` ortam değişkeniyle de verilebilir.

## Rol yetkileri

| İşlem | Roller |
|---|---|
| Müşteri ekle/güncelle, hesap aç/kapat, kart ver, kredi başvurusu | Müşteri Temsilcisi, Şube Müdürü |
| Para yatırma/çekme, havale, taksit tahsilatı, faiz ödemesi | Gişe Görevlisi, Şube Müdürü |
| Kredi onay/ret, işlem iptali, hesap dondurma, ek hesap limiti, raporlar | Şube Müdürü |
| Şube, personel, kredi türü ve kullanıcı yönetimi | Sistem Yöneticisi (her işleme yetkilidir) |

Backend katmanının ayrıntıları için: [BankManagement/README.md](BankManagement/README.md)
