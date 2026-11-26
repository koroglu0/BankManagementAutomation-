using BankManagement.Business.Ai;

namespace BankManagement.UI.Infrastructure;

/// <summary>
/// Uygulamanın DI kapsayıcısı. Backend servisleri <see cref="ServiceCollectionExtensions.AddBankManagement"/> ile kaydedilir;
/// her form kendi kapsamını (<see cref="CreateScope"/>) açarak kendi DbContext / UnitOfWork örneğiyle çalışır.
/// </summary>
public static class AppHost
{
    private static ServiceProvider? _provider;

    /// <summary>Yapay zeka sağlayıcısı yapılandırıldıysa (API anahtarı veya Ollama) true.</summary>
    public static bool AiEnabled { get; private set; }

    public static string AiDescription { get; private set; } = "Yapılandırılmadı";

    public static string DatabaseDescription { get; private set; } = string.Empty;

    public static void Initialize(string connectionString, string databaseDescription)
    {
        var ai = AiSettings.FromEnvironment();
        AiEnabled = ai.Provider.Equals("ollama", StringComparison.OrdinalIgnoreCase) || !string.IsNullOrWhiteSpace(ai.ApiKey);
        AiDescription = AiEnabled
            ? $"{ai.Provider} ({(string.IsNullOrWhiteSpace(ai.Model) ? "varsayılan model" : ai.Model)})"
            : "Yapılandırılmadı (kural tabanlı risk puanlama)";
        DatabaseDescription = databaseDescription;

        _provider?.Dispose();
        _provider = new ServiceCollection()
            .AddBankManagement(connectionString, AiEnabled ? ai : null)
            .BuildServiceProvider();
    }

    public static IServiceScope CreateScope() =>
        (_provider ?? throw new InvalidOperationException("Uygulama henüz veritabanına bağlanmadı.")).CreateScope();

    public static void Shutdown()
    {
        _provider?.Dispose();
        _provider = null;
    }
}
