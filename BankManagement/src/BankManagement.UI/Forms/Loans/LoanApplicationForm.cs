namespace BankManagement.UI.Forms;

/// <summary>Kredi başvurusu: ürün, tutar, vade seçimi ve kaydetmeden önce ödeme planı önizlemesi.</summary>
public sealed class LoanApplicationForm : BaseForm
{
    private readonly long _customerId;
    private readonly ComboBox _type = Ui.Combo();
    private readonly ComboBox _account = Ui.Combo();
    private readonly NumericUpDown _amount = Ui.Money(100_000_000m);
    private readonly NumericUpDown _term = Ui.Number(1, 360);
    private readonly Label _limits = Ui.Hint(string.Empty);
    private readonly Label _summary = new() { AutoSize = false, Height = 30, Padding = new Padding(12, 6, 0, 0), Font = Theme.Bold, BackColor = Theme.PrimaryLight };
    private readonly EntityGrid<LoanInstallment> _schedule = new();
    private readonly Label _header = Ui.Header("Kredi Başvurusu");

    public LoanApplicationForm(long customerId)
    {
        _customerId = customerId;
        Text = "Kredi Başvurusu";
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(820, 680);

        _amount.Increment = 1000;
        _type.SelectedIndexChanged += (_, _) => OnTypeChanged();

        var fields = Ui.Fields(160);
        fields.AddRow("Kredi türü", _type);
        fields.AddRow("Kullandırım hesabı (TL)", _account);
        fields.AddRow("Tutar (TL)", _amount);
        fields.AddRow("Vade (ay)", _term);
        fields.AddWide(_limits);

        _schedule.Number("No", i => i.InstallmentNo, 30)
                 .Date("Vade Tarihi", i => Fmt.Day(i.DueDate), false, 80)
                 .Money("Anapara", i => i.PrincipalPart)
                 .Money("Faiz", i => i.InterestPart)
                 .Money("Taksit", i => i.TotalAmount);

        var buttons = Ui.DialogButtons(this, "Başvuruyu Kaydet", (_, _) => Apply(), out _);
        buttons.Controls.Add(Ui.Button("Ödeme Planını Hesapla", (_, _) => Preview()));

        Ui.Layout(this, _schedule, new Control[] { _header, fields, _summary }, buttons);
    }

    protected override void LoadData()
    {
        var customer = Get<CustomerService>().GetById(_customerId);
        _header.Text = $"Kredi Başvurusu · {customer.CustomerNo} {customer.DisplayName}";

        _type.SetOptions(Get<LoanTypeService>().GetActive(), t => t.Name);

        var accounts = Get<AccountService>().GetByCustomer(_customerId)
            .Where(a => a.Status == AccountStatus.Active && a.CurrencyCode == BankSettings.DefaultCurrency)
            .ToList();
        _account.SetOptions(accounts, a => $"{Fmt.Iban(a.Iban)} ({Fmt.AccountKind(a)})");
        if (accounts.Count == 0)
            _limits.Text = "Müşterinin aktif TL hesabı yok; önce bir vadesiz TL hesap açın.";
    }

    private void OnTypeChanged()
    {
        if (!_type.TryGetSelected<LoanType>(out var type)) return;
        _amount.Minimum = 0;
        _amount.Maximum = type.MaxAmount;
        _amount.Minimum = type.MinAmount;
        _term.Minimum = 1;
        _term.Maximum = type.MaxTermMonths;
        _term.Minimum = type.MinTermMonths;
        if (_term.Value < type.MinTermMonths) _term.Value = type.MinTermMonths;

        _limits.Text = $"{type.Name}: {type.MinAmount:N0} – {type.MaxAmount:N0} TL, {type.MinTermMonths} – {type.MaxTermMonths} ay, " +
                       $"aylık faiz %{type.MonthlyInterestRate:0.###}. Taksitler eşit (annüite) yöntemiyle hesaplanır.";
        _schedule.SetItems(Array.Empty<LoanInstallment>());
        _summary.Text = string.Empty;
    }

    private void Preview()
    {
        Safe(() =>
        {
            var type = _type.GetSelected<LoanType>("Kredi türü");
            var plan = Get<LoanService>().PreviewSchedule(_amount.Value, type.MonthlyInterestRate, (int)_term.Value);
            _schedule.SetItems(plan);

            var total = plan.Sum(i => i.TotalAmount);
            _summary.Text = $"Aylık taksit: {plan[0].TotalAmount:N2} TL   ·   Toplam geri ödeme: {total:N2} TL   ·   " +
                            $"Toplam faiz: {total - _amount.Value:N2} TL";
        });
    }

    private void Apply()
    {
        Loan? loan = null;
        var saved = Safe(() =>
        {
            var type = _type.GetSelected<LoanType>("Kredi türü");
            var account = _account.GetSelected<Account>("Kullandırım hesabı");
            loan = Get<LoanService>().Apply(_customerId, type.Id, account.Id, _amount.Value, (int)_term.Value);
        });
        if (!saved) return;

        Msg.Info(this, $"Kredi başvurusu kaydedildi.{Environment.NewLine}Kredi no: {loan!.LoanNo}{Environment.NewLine}" +
                       $"Aylık taksit: {Fmt.Money(loan.MonthlyPayment)}{Environment.NewLine}{Environment.NewLine}" +
                       "Başvuru şube müdürü onayını bekliyor. Kredi Yönetimi ekranından yapay zeka risk analizi yapılabilir.");
        DialogResult = DialogResult.OK;
        Close();
    }
}
