namespace BankManagement.UI.Forms;

public sealed class ChangePasswordForm : BaseForm
{
    private readonly TextBox _old = Ui.Text(128, password: true);
    private readonly TextBox _new = Ui.Text(128, password: true);
    private readonly TextBox _confirm = Ui.Text(128, password: true);

    public ChangePasswordForm()
    {
        MakeDialog("Parola Değiştir");
        var fields = Ui.Fields(150);
        fields.AddRow("Mevcut parola", _old);
        fields.AddRow("Yeni parola", _new);
        fields.AddRow("Yeni parola (tekrar)", _confirm);
        fields.AddWide(Ui.Hint($"En az {BankSettings.MinPasswordLength} karakter; en az bir harf ve bir rakam."));

        var buttons = Ui.DialogButtons(this, "Değiştir", (_, _) => Change(), out var ok);
        AcceptButton = ok;
        Ui.Layout(this, null, new Control[] { fields }, buttons);
        ClientSize = new Size(460, fields.PreferredSize.Height + buttons.PreferredSize.Height + 10);
    }

    private void Change()
    {
        var changed = Safe(() =>
        {
            if (_new.Text != _confirm.Text)
                throw new ValidationException("Yeni parolalar eşleşmiyor.");
            Get<AuthService>().ChangePassword(_old.Text, _new.Text);
        });
        if (!changed) return;

        Msg.Info(this, "Parolanız değiştirildi.");
        DialogResult = DialogResult.OK;
        Close();
    }
}
