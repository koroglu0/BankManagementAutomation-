namespace BankManagement.UI.Forms;

/// <summary>Bireysel / kurumsal müşteri ekleme ve düzenleme. Alanlar müşteri türüne göre oluşturulur (çok biçimlilik).</summary>
public sealed class CustomerEditForm : EntityEditForm<Customer>
{
    private readonly CustomerType _type;

    // Ortak alanlar
    private readonly ComboBox _branch = Ui.Combo();
    private readonly TextBox _phone = Ui.Text(20);
    private readonly TextBox _email = Ui.Text(120);
    private readonly TextBox _city = Ui.Text(50);
    private readonly TextBox _address = Ui.Text(250, multiline: true);

    // Bireysel
    private readonly TextBox _nationalId = Ui.Text(11);
    private readonly TextBox _firstName = Ui.Text(50);
    private readonly TextBox _lastName = Ui.Text(50);
    private readonly DateTimePicker _birthDate = Ui.Date(DateTime.Today.AddYears(-30));
    private readonly TextBox _occupation = Ui.Text(80);
    private readonly TextBox _income = Ui.Text(20);

    // Kurumsal
    private readonly TextBox _taxNo = Ui.Text(10);
    private readonly TextBox _companyName = Ui.Text(150);
    private readonly TextBox _taxOffice = Ui.Text(80);
    private readonly TextBox _contactPerson = Ui.Text(100);

    public CustomerEditForm(long? id, CustomerType type)
        : base(id, type == CustomerType.Individual ? "Bireysel Müşteri" : "Kurumsal Müşteri", 600)
    {
        _type = type;
        _birthDate.MaxDate = DateTime.Today;

        if (type == CustomerType.Individual)
        {
            Fields.AddRow("TC kimlik no *", _nationalId);
            Fields.AddRow("Ad *", _firstName);
            Fields.AddRow("Soyad *", _lastName);
            Fields.AddRow("Doğum tarihi *", _birthDate);
            Fields.AddRow("Meslek", _occupation);
            Fields.AddRow("Aylık gelir (TL)", _income);
        }
        else
        {
            Fields.AddRow("Vergi kimlik no *", _taxNo);
            Fields.AddRow("Şirket unvanı *", _companyName);
            Fields.AddRow("Vergi dairesi *", _taxOffice);
            Fields.AddRow("Yetkili kişi", _contactPerson);
        }

        Fields.AddRow("Telefon *", _phone);
        Fields.AddRow("E-posta", _email);
        Fields.AddRow("Şehir", _city);
        Fields.AddRow("Adres", _address);
        Fields.AddRow("Şube *", _branch);
        Fields.AddWide(Ui.Hint("* zorunlu alan. Kimlik numarası algoritmayla doğrulanır; bireysel müşteri 18 yaşından büyük olmalıdır."));
    }

    protected override ICrudService<Customer> Service => Get<CustomerService>();

    protected override Customer CreateNew() =>
        _type == CustomerType.Individual ? new IndividualCustomer() : new CorporateCustomer();

    protected override void LoadLookups()
    {
        _branch.SetOptions(Get<BranchService>().GetAll().Where(b => b.IsActive), b => b.ToString());
        // Şube değiştirme yetkisi müdür ve yöneticide; diğerleri kendi şubesine kayıt açar.
        _branch.Enabled = SessionContext.IsInRole(RoleNames.BranchManager);
    }

    protected override void WriteToControls(Customer customer)
    {
        _phone.Text = customer.Phone;
        _email.Text = customer.Email;
        _city.Text = customer.City;
        _address.Text = customer.Address;
        var branchId = customer.BranchId != 0 ? customer.BranchId : SessionContext.CurrentBranchId;
        _branch.SelectWhere<Branch>(b => b.Id == branchId);

        switch (customer)
        {
            case IndividualCustomer i:
                _nationalId.Text = i.NationalId;
                _firstName.Text = i.FirstName;
                _lastName.Text = i.LastName;
                if (i.BirthDate != default) _birthDate.SetDate(i.BirthDate);
                _occupation.Text = i.Occupation;
                _income.Text = i.MonthlyIncome?.ToString("N2");
                break;
            case CorporateCustomer k:
                _taxNo.Text = k.TaxNo;
                _companyName.Text = k.CompanyName;
                _taxOffice.Text = k.TaxOffice;
                _contactPerson.Text = k.ContactPerson;
                break;
        }
    }

    protected override void ReadFromControls(Customer customer)
    {
        customer.Phone = _phone.Text;
        customer.Email = _email.NullIfEmpty();
        customer.City = _city.NullIfEmpty();
        customer.Address = _address.NullIfEmpty();
        customer.BranchId = _branch.GetSelected<Branch>("Şube").Id;

        switch (customer)
        {
            case IndividualCustomer i:
                i.NationalId = _nationalId.Text;
                i.FirstName = _firstName.Text;
                i.LastName = _lastName.Text;
                i.BirthDate = _birthDate.ToDateOnly();
                i.Occupation = _occupation.NullIfEmpty();
                i.MonthlyIncome = _income.ParseOptionalDecimal("Aylık gelir");
                break;
            case CorporateCustomer k:
                k.TaxNo = _taxNo.Text;
                k.CompanyName = _companyName.Text;
                k.TaxOffice = _taxOffice.Text;
                k.ContactPerson = _contactPerson.NullIfEmpty();
                break;
        }
    }
}
