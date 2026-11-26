namespace BankManagement.UI.Forms;

public sealed class LoginForm : BaseForm
{
    private readonly TextBox _username = Ui.Text(50);
    private readonly TextBox _password = Ui.Text(128, password: true);
    private readonly Label _error = Ui.Hint(string.Empty, Theme.Danger);

    public LoginForm()
    {
        MakeDialog("Banka Yönetim Sistemi - Giriş");
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;

        var fields = Ui.Fields(120);
        fields.AddRow("Kullanıcı adı", _username);
        fields.AddRow("Parola", _password);
        fields.AddWide(_error);
        fields.AddWide(Ui.Hint($"Veritabanı: {AppHost.DatabaseDescription}"));

        var header = Ui.Header("Banka Yönetim Sistemi", "Personel girişi");
        header.Height = 80;
        var buttons = Ui.DialogButtons(this, "Giriş Yap", (_, _) => Login(), out var ok);
        buttons.Controls[0].Text = "Çıkış";
        AcceptButton = ok;

        Ui.Layout(this, null, new Control[] { header, fields }, buttons);
        ClientSize = new Size(440, header.Height + fields.PreferredSize.Height + buttons.PreferredSize.Height + 30);
        Shown += (_, _) => _username.Focus();
    }

    private void Login()
    {
        _error.Text = string.Empty;
        try
        {
            Cursor = Cursors.WaitCursor;
            Get<AuthService>().Login(_username.Text, _password.Text);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (BankException ex)
        {
            RenewScope();
            _error.Text = ex.UserMessage;
            _password.Clear();
            _password.Focus();
        }
        catch (Exception ex)
        {
            RenewScope();
            ErrorLog.Write(ex);
            Msg.Error(this, ErrorLog.Describe(ex));
        }
        finally
        {
            Cursor = Cursors.Default;
        }
    }
}
