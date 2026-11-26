namespace BankManagement.UI.Forms;

public sealed class LoanTypeListForm : CrudListForm<LoanType>
{
    public LoanTypeListForm() : base("Kredi Türleri")
    {
        Grid.Col("Kredi Türü", t => t.Name, 140)
            .Money("En Düşük Tutar", t => t.MinAmount)
            .Money("En Yüksek Tutar", t => t.MaxAmount)
            .Number("En Kısa Vade (ay)", t => t.MinTermMonths, 70)
            .Number("En Uzun Vade (ay)", t => t.MaxTermMonths, 70)
            .Col("Aylık Faiz %", t => t.MonthlyInterestRate, 60, "N3", DataGridViewContentAlignment.MiddleRight)
            .Col("Aktif", t => Fmt.YesNo(t.IsActive), 40);
        Grid.RowColor = t => t.IsActive ? null : Theme.Muted;
    }

    protected override ICrudService<LoanType> Service => Get<LoanTypeService>();

    protected override Form CreateEditor(long? id) => new LoanTypeEditForm(id);
}

public sealed class LoanTypeEditForm : EntityEditForm<LoanType>
{
    private readonly TextBox _name = Ui.Text(60);
    private readonly NumericUpDown _minAmount = Ui.Money(1_000_000_000m);
    private readonly NumericUpDown _maxAmount = Ui.Money(1_000_000_000m);
    private readonly NumericUpDown _minTerm = Ui.Number(1, 360);
    private readonly NumericUpDown _maxTerm = Ui.Number(1, 360);
    private readonly NumericUpDown _rate = Ui.Number(0, 99.999m, 3, 0.1m);
    private readonly CheckBox _active = new() { Text = "Satışta (aktif)", AutoSize = true };

    public LoanTypeEditForm(long? id) : base(id, "Kredi Türü")
    {
        Fields.AddRow("Ad *", _name);
        Fields.AddRow("En düşük tutar (TL)", _minAmount);
        Fields.AddRow("En yüksek tutar (TL)", _maxAmount);
        Fields.AddRow("En kısa vade (ay)", _minTerm);
        Fields.AddRow("En uzun vade (ay)", _maxTerm);
        Fields.AddRow("Aylık faiz oranı (%)", _rate);
        Fields.AddRow(string.Empty, _active);
        Fields.AddWide(Ui.Hint("Faiz oranı değişikliği yalnızca yeni başvuruları etkiler; mevcut krediler başvuru anındaki oranla devam eder."));
    }

    protected override ICrudService<LoanType> Service => Get<LoanTypeService>();

    protected override LoanType CreateNew() => new() { IsActive = true, MinAmount = 1000, MaxAmount = 100_000, MinTermMonths = 3, MaxTermMonths = 36, MonthlyInterestRate = 3 };

    protected override void WriteToControls(LoanType t)
    {
        _name.Text = t.Name;
        _minAmount.Value = Math.Clamp(t.MinAmount, _minAmount.Minimum, _minAmount.Maximum);
        _maxAmount.Value = Math.Clamp(t.MaxAmount, _maxAmount.Minimum, _maxAmount.Maximum);
        _minTerm.Value = Math.Clamp(t.MinTermMonths, 1, 360);
        _maxTerm.Value = Math.Clamp(t.MaxTermMonths, 1, 360);
        _rate.Value = Math.Clamp(t.MonthlyInterestRate, _rate.Minimum, _rate.Maximum);
        _active.Checked = t.IsActive;
    }

    protected override void ReadFromControls(LoanType t)
    {
        t.Name = _name.Text.Trim();
        t.MinAmount = _minAmount.Value;
        t.MaxAmount = _maxAmount.Value;
        t.MinTermMonths = (int)_minTerm.Value;
        t.MaxTermMonths = (int)_maxTerm.Value;
        t.MonthlyInterestRate = _rate.Value;
        t.IsActive = _active.Checked;
    }
}
