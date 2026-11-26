namespace BankManagement.UI.Forms;

public sealed class EmployeeListForm : CrudListForm<Employee>
{
    public EmployeeListForm() : base("Personel")
    {
        Grid.Col("TCKN", e => e.NationalId, 80)
            .Col("Ad Soyad", e => e.FullName, 140)
            .Col("Unvan", e => e.Title, 110)
            .Col("Şube", e => e.Branch?.Name, 120)
            .Col("E-posta", e => e.Email, 150)
            .Col("Telefon", e => e.Phone, 100)
            .Date("İşe Giriş", e => Fmt.Day(e.HireDate), false, 70)
            .Col("Aktif", e => Fmt.YesNo(e.IsActive), 40);
        Grid.RowColor = e => e.IsActive ? null : Theme.Muted;
    }

    protected override ICrudService<Employee> Service => Get<EmployeeService>();

    protected override IEnumerable<Employee> LoadItems()
    {
        _ = Get<BranchService>().GetAll(); // şubeler aynı DbContext'te yüklenince Employee.Branch bağlanır
        return Service.GetAll();
    }

    protected override Form CreateEditor(long? id) => new EmployeeEditForm(id);
}

public sealed class EmployeeEditForm : EntityEditForm<Employee>
{
    private readonly ComboBox _branch = Ui.Combo();
    private readonly TextBox _nationalId = Ui.Text(11);
    private readonly TextBox _firstName = Ui.Text(50);
    private readonly TextBox _lastName = Ui.Text(50);
    private readonly TextBox _title = Ui.Text(60);
    private readonly TextBox _email = Ui.Text(120);
    private readonly TextBox _phone = Ui.Text(20);
    private readonly DateTimePicker _hireDate = Ui.Date();
    private readonly CheckBox _active = new() { Text = "Aktif", AutoSize = true };

    public EmployeeEditForm(long? id) : base(id, "Personel")
    {
        _hireDate.MaxDate = DateTime.Today;
        Fields.AddRow("Şube *", _branch);
        Fields.AddRow("TC kimlik no *", _nationalId);
        Fields.AddRow("Ad *", _firstName);
        Fields.AddRow("Soyad *", _lastName);
        Fields.AddRow("Unvan *", _title);
        Fields.AddRow("E-posta *", _email);
        Fields.AddRow("Telefon", _phone);
        Fields.AddRow("İşe giriş tarihi", _hireDate);
        Fields.AddRow(string.Empty, _active);
        Fields.AddWide(Ui.Hint("Sisteme giriş hesabı 'Yönetim > Kullanıcılar' ekranından açılır."));
    }

    protected override ICrudService<Employee> Service => Get<EmployeeService>();

    protected override Employee CreateNew() => new() { IsActive = true };

    protected override void LoadLookups() =>
        _branch.SetOptions(Get<BranchService>().GetAll().Where(b => b.IsActive), b => b.ToString());

    protected override void WriteToControls(Employee e)
    {
        if (e.BranchId != 0) _branch.SelectWhere<Branch>(b => b.Id == e.BranchId);
        _nationalId.Text = e.NationalId;
        _firstName.Text = e.FirstName;
        _lastName.Text = e.LastName;
        _title.Text = e.Title;
        _email.Text = e.Email;
        _phone.Text = e.Phone;
        _hireDate.SetDate(e.HireDate);
        _active.Checked = e.IsActive;
    }

    protected override void ReadFromControls(Employee e)
    {
        e.BranchId = _branch.GetSelected<Branch>("Şube").Id;
        e.NationalId = _nationalId.Text.Trim();
        e.FirstName = _firstName.Text.Trim();
        e.LastName = _lastName.Text.Trim();
        e.Title = _title.Text.Trim();
        e.Email = _email.Text.Trim();
        e.Phone = _phone.NullIfEmpty();
        e.HireDate = _hireDate.ToDateOnly();
        e.IsActive = _active.Checked;
    }
}
