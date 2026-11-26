namespace BankManagement.UI.Forms;

/// <summary>PostgreSQL bağlantı ayarları. Uygulama henüz DI kapsayıcısına sahip olmadığı için düz Form'dan türer.</summary>
public sealed class ConnectionForm : Form
{
    private readonly ConnectionSettings _settings;
    private readonly TextBox _host = Ui.Text(100);
    private readonly NumericUpDown _port = Ui.Number(1, 65535);
    private readonly TextBox _database = Ui.Text(63);
    private readonly TextBox _username = Ui.Text(63);
    private readonly TextBox _password = Ui.Text(128, password: true);
    private readonly CheckBox _remember = new() { Text = "Parolayı bu bilgisayarda şifreli olarak hatırla", AutoSize = true };
    private readonly Label _status = Ui.Hint(string.Empty, Theme.Danger);

    public ConnectionForm(ConnectionSettings settings)
    {
        _settings = settings;
        Text = "Veritabanı Bağlantısı";
        Font = Theme.Base;
        BackColor = Color.White;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        _port.ThousandsSeparator = false;
        _host.Text = settings.Host;
        _port.Value = settings.Port;
        _database.Text = settings.Database;
        _username.Text = settings.Username;
        _password.Text = settings.Password ?? string.Empty;
        _remember.Checked = !string.IsNullOrEmpty(settings.ProtectedPassword);

        var fields = Ui.Fields(130);
        fields.AddRow("Sunucu", _host);
        fields.AddRow("Port", _port);
        fields.AddRow("Veritabanı", _database);
        fields.AddRow("Kullanıcı", _username);
        fields.AddRow("Parola", _password);
        fields.AddWide(_remember);
        fields.AddWide(Ui.Hint("Şema kurulu değilse önce README'deki adımlarla banka_schema.sql dosyasını çalıştırın. " +
                               $"İsterseniz bağlantı dizesini {ConnectionSettings.EnvironmentVariable} ortam değişkeniyle de verebilirsiniz."));
        fields.AddWide(_status);

        var header = Ui.Header("Veritabanı Bağlantısı", "PostgreSQL sunucu bilgilerini girin");
        var buttons = Ui.DialogButtons(this, "Bağlan", (_, _) => TryConnect(), out var ok);
        AcceptButton = ok;

        Ui.Layout(this, null, new Control[] { header, fields }, buttons);
        ClientSize = new Size(500, header.Height + fields.PreferredSize.Height + buttons.PreferredSize.Height + 30);
        Shown += (_, _) => (_password.Text.Length == 0 ? _password : _host).Focus();
    }

    public string? ConnectionString { get; private set; }

    private void TryConnect()
    {
        _status.Text = string.Empty;
        _settings.Host = _host.Text.Trim();
        _settings.Port = (int)_port.Value;
        _settings.Database = _database.Text.Trim();
        _settings.Username = _username.Text.Trim();
        _settings.Password = _password.Text;

        if (_settings.Host.Length == 0 || _settings.Database.Length == 0 || _settings.Username.Length == 0)
        {
            _status.Text = "Sunucu, veritabanı ve kullanıcı alanları zorunludur.";
            return;
        }

        try
        {
            Cursor = Cursors.WaitCursor;
            var connectionString = _settings.BuildConnectionString();
            ConnectionSettings.Test(connectionString);
            _settings.Save(_remember.Checked);
            ConnectionString = connectionString;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex);
            _status.Text = ConnectionSettings.DescribeError(ex);
        }
        finally
        {
            Cursor = Cursors.Default;
        }
    }
}
