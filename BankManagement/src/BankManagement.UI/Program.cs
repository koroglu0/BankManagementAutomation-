using System.Globalization;
using BankManagement.DataAccess.Context;
using BankManagement.Entities.Interfaces;
using BankManagement.UI.Forms;

namespace BankManagement.UI;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var culture = CultureInfo.GetCultureInfo("tr-TR");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;

        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            ErrorLog.Write(e.Exception);
            Msg.Error(null, e.Exception is BankException bank ? bank.UserMessage : ErrorLog.Describe(e.Exception));
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex) ErrorLog.Write(ex);
        };

        try
        {
            if (!Connect() || !EnsureDatabaseReady()) return;

            // Oturumu kapatınca giriş ekranına dönülür.
            while (true)
            {
                using (var login = new LoginForm())
                {
                    if (login.ShowDialog() != DialogResult.OK) break;
                }

                using var main = new MainForm();
                Application.Run(main);
                if (!main.LogoutRequested) break;
            }
        }
        finally
        {
            AppHost.Shutdown();
        }
    }

    /// <summary>Önce ortam değişkeni, sonra kayıtlı ayarlar denenir; olmazsa bağlantı penceresi açılır.</summary>
    private static bool Connect()
    {
        var fromEnvironment = ConnectionSettings.EnvironmentConnectionString;
        if (!string.IsNullOrWhiteSpace(fromEnvironment))
        {
            try
            {
                ConnectionSettings.Test(fromEnvironment);
                AppHost.Initialize(fromEnvironment, ConnectionSettings.EnvironmentVariable);
                return true;
            }
            catch (Exception ex)
            {
                ErrorLog.Write(ex);
                Msg.Warn(null, $"{ConnectionSettings.EnvironmentVariable} ortam değişkenindeki bağlantı kurulamadı:" +
                               $"{Environment.NewLine}{ConnectionSettings.DescribeError(ex)}");
            }
        }

        var settings = ConnectionSettings.Load();
        if (!string.IsNullOrEmpty(settings.Password))
        {
            try
            {
                var connectionString = settings.BuildConnectionString();
                ConnectionSettings.Test(connectionString);
                AppHost.Initialize(connectionString, settings.Describe());
                return true;
            }
            catch (Exception ex)
            {
                ErrorLog.Write(ex); // kayıtlı ayarlar çalışmıyorsa pencereyle devam edilir
            }
        }

        using var form = new ConnectionForm(settings);
        if (form.ShowDialog() != DialogResult.OK || form.ConnectionString is null) return false;
        AppHost.Initialize(form.ConnectionString, settings.Describe());
        return true;
    }

    /// <summary>Referans verilerini tamamlar; hiç kullanıcı yoksa ilk yönetici hesabını oluşturtur.</summary>
    private static bool EnsureDatabaseReady()
    {
        try
        {
            using var scope = AppHost.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<BankDbContext>();
            if (context.Users.Any())
            {
                DbInitializer.Seed(context, scope.ServiceProvider.GetRequiredService<IPasswordHasher>());
                return true;
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex);
            Msg.Error(null, ErrorLog.Describe(ex));
            return false;
        }

        using var setup = new FirstSetupForm();
        return setup.ShowDialog() == DialogResult.OK;
    }
}
