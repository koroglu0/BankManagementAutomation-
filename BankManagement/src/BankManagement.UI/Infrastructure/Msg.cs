namespace BankManagement.UI.Infrastructure;

/// <summary>Standart mesaj kutuları.</summary>
public static class Msg
{
    private const string AppTitle = "Banka Yönetim Sistemi";

    public static void Info(IWin32Window? owner, string text) =>
        MessageBox.Show(owner, text, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);

    public static void Warn(IWin32Window? owner, string text) =>
        MessageBox.Show(owner, text, AppTitle + " - Uyarı", MessageBoxButtons.OK, MessageBoxIcon.Warning);

    public static void Error(IWin32Window? owner, string text) =>
        MessageBox.Show(owner, text, AppTitle + " - Hata", MessageBoxButtons.OK, MessageBoxIcon.Error);

    public static bool Confirm(IWin32Window? owner, string text) =>
        MessageBox.Show(owner, text, AppTitle + " - Onay", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                        MessageBoxDefaultButton.Button2) == DialogResult.Yes;
}

/// <summary>Tek değer isteyen küçük giriş pencereleri.</summary>
public static class Prompt
{
    public static decimal? Decimal(IWin32Window owner, string title, string label, decimal initial = 0,
                                   decimal min = 0, decimal max = 999_999_999_999m, int decimals = 2, string? hint = null)
    {
        var input = Ui.Number(min, max, decimals, decimals > 0 ? 100 : 1);
        input.ThousandsSeparator = true;
        input.Value = Math.Clamp(initial, min, max);
        return Show(owner, title, label, input, hint, () => null) ? input.Value : null;
    }

    public static string? Text(IWin32Window owner, string title, string label, string initial = "", bool required = true,
                               bool multiline = false, bool password = false, int maxLength = 250, string? hint = null)
    {
        var input = Ui.Text(maxLength, password, multiline, 4);
        input.Text = initial;
        var ok = Show(owner, title, label, input, hint,
                      () => required && string.IsNullOrWhiteSpace(input.Text) ? $"{label} boş bırakılamaz." : null);
        return ok ? input.Text.Trim() : null;
    }

    public static bool Choice<T>(IWin32Window owner, string title, string label, IEnumerable<T> items,
                                 Func<T, string> display, out T selected, string? hint = null)
    {
        var combo = Ui.Combo();
        combo.SetOptions(items, display);
        selected = default!;
        if (combo.Items.Count == 0) return false;

        var ok = Show(owner, title, label, combo, hint, () => combo.SelectedItem is null ? $"{label} seçilmelidir." : null);
        return ok && combo.TryGetSelected(out selected);
    }

    private static bool Show(IWin32Window owner, string title, string label, Control input, string? hint, Func<string?> validate)
    {
        using var form = new Form
        {
            Text = title,
            Font = Theme.Base,
            BackColor = Color.White,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MaximizeBox = false,
            MinimizeBox = false,
            ShowInTaskbar = false
        };

        var fields = Ui.Fields(150);
        fields.AddRow(label, input);
        if (hint is not null) fields.AddWide(Ui.Hint(hint));

        var buttons = Ui.DialogButtons(form, "Tamam", (_, _) =>
        {
            var error = validate();
            if (error is not null)
            {
                Msg.Warn(form, error);
                return;
            }
            form.DialogResult = DialogResult.OK;
            form.Close();
        }, out var okButton);

        if (input is not TextBox { Multiline: true })
            form.AcceptButton = okButton;

        Ui.Layout(form, null, new Control[] { fields }, buttons);
        form.ClientSize = new Size(480, fields.PreferredSize.Height + buttons.PreferredSize.Height + 10);
        form.Shown += (_, _) => input.Focus();
        return form.ShowDialog(owner) == DialogResult.OK;
    }
}
