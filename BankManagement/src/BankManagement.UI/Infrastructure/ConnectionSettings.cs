using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;

namespace BankManagement.UI.Infrastructure;

/// <summary>
/// Veritabanı bağlantı ayarları. Repoya girmez: kullanıcının %APPDATA%\BankManagement klasöründe tutulur.
/// Parola yalnızca kullanıcı isterse, Windows DPAPI ile (yalnızca bu Windows kullanıcısının çözebileceği şekilde) şifrelenip saklanır.
/// Alternatif olarak tam bağlantı dizesi BANK_DB_CONNECTION ortam değişkeniyle verilebilir.
/// </summary>
public sealed class ConnectionSettings
{
    public const string EnvironmentVariable = "BANK_DB_CONNECTION";

    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("BankManagement.UI/connection");

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BankManagement", "connection.json");

    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 5432;
    public string Database { get; set; } = "banka_db";
    public string Username { get; set; } = "postgres";

    /// <summary>DPAPI ile şifrelenmiş parola (Base64). Boşsa parola her açılışta sorulur.</summary>
    public string? ProtectedPassword { get; set; }

    [JsonIgnore]
    public string? Password { get; set; }

    public static string? EnvironmentConnectionString => Environment.GetEnvironmentVariable(EnvironmentVariable);

    public static ConnectionSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new ConnectionSettings();
            var settings = JsonSerializer.Deserialize<ConnectionSettings>(File.ReadAllText(FilePath)) ?? new ConnectionSettings();
            if (!string.IsNullOrEmpty(settings.ProtectedPassword))
            {
                var bytes = ProtectedData.Unprotect(Convert.FromBase64String(settings.ProtectedPassword), Entropy,
                                                    DataProtectionScope.CurrentUser);
                settings.Password = Encoding.UTF8.GetString(bytes);
            }
            return settings;
        }
        catch (Exception ex) when (ex is IOException or JsonException or CryptographicException or FormatException)
        {
            ErrorLog.Write(ex);
            return new ConnectionSettings();
        }
    }

    public void Save(bool rememberPassword)
    {
        ProtectedPassword = rememberPassword && !string.IsNullOrEmpty(Password)
            ? Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(Password), Entropy, DataProtectionScope.CurrentUser))
            : null;

        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }

    public string BuildConnectionString() => new NpgsqlConnectionStringBuilder
    {
        Host = Host,
        Port = Port,
        Database = Database,
        Username = Username,
        Password = Password,
        Timeout = 8,
        ApplicationName = "BankManagement.UI"
    }.ConnectionString;

    public string Describe() => $"{Database} @ {Host}:{Port}";

    /// <summary>Bağlantıyı açar ve şemanın kurulu olduğunu doğrular; sorun varsa istisna fırlatır.</summary>
    public static void Test(string connectionString)
    {
        using var connection = new NpgsqlConnection(connectionString);
        connection.Open();
        using var command = new NpgsqlCommand("SELECT count(*) FROM bank.roles", connection);
        command.ExecuteScalar();
    }

    /// <summary>Bağlantı hatasını kullanıcıya anlaşılır biçimde açıklar.</summary>
    public static string DescribeError(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e is PostgresException pg)
            {
                return pg.SqlState switch
                {
                    "28P01" => "Kullanıcı adı veya parola hatalı.",
                    "3D000" => "Veritabanı bulunamadı. Adı kontrol edin veya 'createdb' ile oluşturun.",
                    "42P01" or "3F000" => "Veritabanında 'bank' şeması bulunamadı. banka_schema.sql dosyasını kurun (README).",
                    _ => $"PostgreSQL hatası ({pg.SqlState}): {pg.MessageText}"
                };
            }
        }
        return ErrorLog.Describe(ex);
    }
}
