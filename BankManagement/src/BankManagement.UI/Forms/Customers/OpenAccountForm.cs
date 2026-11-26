namespace BankManagement.UI.Forms;

/// <summary>Vadesiz / vadeli hesap açılışı.</summary>
public sealed class OpenAccountForm : BaseForm
{
    private readonly long _customerId;
    private readonly RadioButton _checking = new() { Text = "Vadesiz hesap", AutoSize = true, Checked = true };
    private readonly RadioButton _savings = new() { Text = "Vadeli hesap", AutoSize = true, Margin = new Padding(20, 3, 3, 3) };
    private readonly ComboBox _currency = Ui.Combo();
    private readonly NumericUpDown _overdraft = Ui.Money(10_000_000m);
    private readonly NumericUpDown _rate = Ui.Number(0, 100, 3, 0.5m);
    private readonly DateTimePicker _maturity = Ui.Date(DateTime.Today.AddMonths(3));
    private readonly TableLayoutPanel _fields = Ui.Fields();
    private readonly FlowLayoutPanel _buttons;

    public OpenAccountForm(long customerId)
    {
        _customerId = customerId;
        MakeDialog("Yeni Hesap Aç");

        var kind = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        kind.Controls.Add(_checking);
        kind.Controls.Add(_savings);
        _checking.CheckedChanged += (_, _) => UpdateState();

        _rate.Value = 40;
        _maturity.MinDate = DateTime.Today.AddDays(1);

        _fields.AddRow("Hesap türü", kind);
        _fields.AddRow("Para birimi", _currency);
        _fields.AddRow("Ek hesap limiti", _overdraft);
        _fields.AddRow("Yıllık faiz oranı (%)", _rate);
        _fields.AddRow("Vade tarihi", _maturity);
        _fields.AddWide(Ui.Hint("Ek hesap limiti tanımlamak şube müdürü yetkisi gerektirir. Vadeli hesaptan vade dolmadan para çekilemez; " +
                                "vade sonunda basit faiz (anapara × oran × gün / 365) ödenir."));

        _buttons = Ui.DialogButtons(this, "Hesabı Aç", (_, _) => Save(), out _);
        Ui.Layout(this, null, new Control[] { _fields }, _buttons);
        UpdateState();
    }

    protected override void LoadData()
    {
        _currency.SetOptions(Get<AccountService>().GetCurrencies(), c => $"{c.Code} - {c.Name}");
        _currency.SelectWhere<Currency>(c => c.Code == BankSettings.DefaultCurrency);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitDialog(540, _fields, _buttons);
    }

    private void UpdateState()
    {
        _overdraft.Enabled = _checking.Checked;
        _rate.Enabled = _maturity.Enabled = _savings.Checked;
    }

    private void Save()
    {
        Account? account = null;
        var saved = Safe(() =>
        {
            var currency = _currency.GetSelected<Currency>("Para birimi").Code;
            var service = Get<AccountService>();
            account = _checking.Checked
                ? service.OpenChecking(_customerId, currency, _overdraft.Value)
                : service.OpenSavings(_customerId, currency, _rate.Value, _maturity.ToDateOnly());
        });
        if (!saved) return;

        Msg.Info(this, $"Hesap açıldı.{Environment.NewLine}IBAN: {Fmt.Iban(account!.Iban)}{Environment.NewLine}Hesap no: {account.AccountNo}");
        DialogResult = DialogResult.OK;
        Close();
    }
}
