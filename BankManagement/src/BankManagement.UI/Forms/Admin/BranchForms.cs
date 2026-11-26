namespace BankManagement.UI.Forms;

public sealed class BranchListForm : CrudListForm<Branch>
{
    public BranchListForm() : base("Şubeler")
    {
        Grid.Col("Kod", b => b.BranchCode, 50)
            .Col("Şube Adı", b => b.Name, 160)
            .Col("Şehir", b => b.City, 80)
            .Col("İlçe", b => b.District, 80)
            .Col("Telefon", b => b.Phone, 100)
            .Col("Adres", b => b.Address, 200)
            .Col("Aktif", b => Fmt.YesNo(b.IsActive), 40);
        Grid.RowColor = b => b.IsActive ? null : Theme.Muted;
    }

    protected override ICrudService<Branch> Service => Get<BranchService>();

    protected override Form CreateEditor(long? id) => new BranchEditForm(id);
}

public sealed class BranchEditForm : EntityEditForm<Branch>
{
    private readonly TextBox _code = Ui.Text(10);
    private readonly TextBox _name = Ui.Text(100);
    private readonly TextBox _city = Ui.Text(50);
    private readonly TextBox _district = Ui.Text(50);
    private readonly TextBox _phone = Ui.Text(20);
    private readonly TextBox _address = Ui.Text(250, multiline: true);
    private readonly CheckBox _active = new() { Text = "Aktif", AutoSize = true };

    public BranchEditForm(long? id) : base(id, "Şube")
    {
        Fields.AddRow("Şube kodu *", _code);
        Fields.AddRow("Şube adı *", _name);
        Fields.AddRow("Şehir *", _city);
        Fields.AddRow("İlçe", _district);
        Fields.AddRow("Telefon", _phone);
        Fields.AddRow("Adres", _address);
        Fields.AddRow(string.Empty, _active);
    }

    protected override ICrudService<Branch> Service => Get<BranchService>();

    protected override Branch CreateNew() => new() { IsActive = true };

    protected override void WriteToControls(Branch b)
    {
        _code.Text = b.BranchCode;
        _name.Text = b.Name;
        _city.Text = b.City;
        _district.Text = b.District;
        _phone.Text = b.Phone;
        _address.Text = b.Address;
        _active.Checked = b.IsActive;
    }

    protected override void ReadFromControls(Branch b)
    {
        b.BranchCode = _code.Text.Trim();
        b.Name = _name.Text.Trim();
        b.City = _city.Text.Trim();
        b.District = _district.NullIfEmpty();
        b.Phone = _phone.NullIfEmpty();
        b.Address = _address.NullIfEmpty();
        b.IsActive = _active.Checked;
    }
}
