using BankManagement.DataAccess.Context;
using BankManagement.Entities.Interfaces;

namespace BankManagement.UI.Forms;

/// <summary>Veritabanında hiç kullanıcı yoksa ilk Admin hesabının parolasını belirler (parola koda yazılmaz).</summary>
public sealed class FirstSetupForm : BaseForm
{
    private readonly TextBox _password = Ui.Text(128, password: true);
    private readonly TextBox _confirm = Ui.Text(128, password: true);

    public FirstSetupForm()
    {
        MakeDialog("İlk Kurulum");
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;

        var fields = Ui.Fields(150);
        fields.AddWide(Ui.Hint($"Veritabanında henüz kullanıcı yok. '{DbInitializer.AdminUsername}' kullanıcı adıyla bir sistem yöneticisi " +
                               $"hesabı oluşturulacak. Parola en az {BankSettings.MinPasswordLength} karakter olmalı, harf ve rakam içermelidir.",
                               Color.FromArgb(50, 50, 50)));
        fields.AddRow("Kullanıcı adı", new TextBox { Text = DbInitializer.AdminUsername, ReadOnly = true });
        fields.AddRow("Parola", _password);
        fields.AddRow("Parola (tekrar)", _confirm);

        var header = Ui.Header("İlk Kurulum", "Sistem yöneticisi hesabı");
        var buttons = Ui.DialogButtons(this, "Hesabı Oluştur", (_, _) => Create(), out var ok);
        AcceptButton = ok;
        Ui.Layout(this, null, new Control[] { header, fields }, buttons);
        ClientSize = new Size(500, header.Height + fields.PreferredSize.Height + buttons.PreferredSize.Height + 20);
    }

    private void Create()
    {
        var created = Safe(() =>
        {
            if (_password.Text != _confirm.Text)
                throw new ValidationException("Parolalar eşleşmiyor.");
            PasswordPolicy.Validate(_password.Text);
            DbInitializer.Seed(Get<BankDbContext>(), Get<IPasswordHasher>(), _password.Text);
        });
        if (!created) return;

        Msg.Info(this, $"Yönetici hesabı oluşturuldu. '{DbInitializer.AdminUsername}' kullanıcı adı ve belirlediğiniz parola ile giriş yapabilirsiniz.");
        DialogResult = DialogResult.OK;
        Close();
    }
}
