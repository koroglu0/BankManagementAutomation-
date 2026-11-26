namespace BankManagement.Entities.Interfaces;

/// <summary>
/// Parola hash'leme sözleşmesi. Uygulaması (BCryptPasswordHasher) iş katmanındadır.
/// Arayüz, DbInitializer'ın (veri erişim katmanı) iş katmanına bağımlı olmadan
/// kullanabilmesi için bağımlılığı olmayan Entities projesinde tanımlıdır.
/// </summary>
public interface IPasswordHasher
{
    string Hash(string password);

    bool Verify(string password, string hash);
}
