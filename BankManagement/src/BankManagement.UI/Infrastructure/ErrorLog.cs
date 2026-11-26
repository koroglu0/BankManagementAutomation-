using System.Net.Sockets;
using Npgsql;

namespace BankManagement.UI.Infrastructure;

/// <summary>Beklenmeyen hataları %LOCALAPPDATA%\BankManagement\logs altına yazar.</summary>
public static class ErrorLog
{
    private static readonly object Sync = new();

    public static string Directory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BankManagement", "logs");

    public static void Write(Exception ex)
    {
        try
        {
            lock (Sync)
            {
                System.IO.Directory.CreateDirectory(Directory);
                var file = Path.Combine(Directory, $"hata-{DateTime.Now:yyyyMMdd}.log");
                File.AppendAllText(file, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}{Environment.NewLine}{Environment.NewLine}");
            }
        }
        catch
        {
            // Günlük yazılamıyorsa uygulamayı ayrıca düşürmeyelim.
        }
    }

    /// <summary>BankException dışındaki hatalar için kullanıcıya gösterilecek mesaj.</summary>
    public static string Describe(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e is PostgresException pg)
                return $"Veritabanı hatası ({pg.SqlState}): {pg.MessageText}";
            if (e is NpgsqlException or SocketException or TimeoutException)
                return "Veritabanına ulaşılamadı. PostgreSQL servisinin çalıştığından emin olun." +
                       Environment.NewLine + Environment.NewLine + e.Message;
        }
        return "Beklenmeyen bir hata oluştu:" + Environment.NewLine + ex.Message +
               Environment.NewLine + Environment.NewLine + "Ayrıntılar günlük dosyasına yazıldı: " + Directory;
    }
}
