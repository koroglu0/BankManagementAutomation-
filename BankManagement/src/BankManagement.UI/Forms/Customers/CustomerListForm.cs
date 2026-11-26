namespace BankManagement.UI.Forms;

/// <summary>Müşteri listesi (v_customer_overview görünümü) + sunucu tarafı arama ve durum işlemleri.</summary>
public sealed class CustomerListForm : BaseForm
{
    private readonly EntityGrid<CustomerOverview> _grid = new() { Key = c => c.Id };
    private readonly TextBox _search = Ui.Text(100);
    private readonly Label _count = Ui.ToolbarLabel(string.Empty);

    public CustomerListForm()
    {
        Text = "Müşteriler";

        _grid.Col("Müşteri No", c => c.CustomerNo, 80)
             .Col("Tür", c => c.CustomerType.Tr(), 60)
             .Col("Ad Soyad / Unvan", c => c.DisplayName, 170)
             .Col("TCKN / VKN", c => c.IdentityNo, 90)
             .Col("Telefon", c => c.Phone, 100)
             .Col("E-posta", c => c.Email, 140)
             .Col("Şehir", c => c.City, 70)
             .Col("Şube", c => c.BranchName, 110)
             .Number("Açık Hesap", c => c.OpenAccountCount)
             .Money("TL Bakiye", c => c.TotalTryBalance)
             .Number("Aktif Kredi", c => c.ActiveLoanCount)
             .Col("Durum", c => c.Status.Tr(), 60)
             .Date("Kayıt", c => Fmt.Local(c.CreatedAt), false, 70);
        _grid.RowColor = c => c.Status switch
        {
            CustomerStatus.Passive => Theme.Muted,
            CustomerStatus.Blocked => Theme.Danger,
            _ => null
        };
        _grid.ItemActivated += (_, c) => OpenDetail(c);

        _search.Width = 260;
        _search.PlaceholderText = "Ad, müşteri no, TCKN/VKN, telefon, e-posta...";
        _search.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            RefreshData();
        };

        var canWrite = SessionContext.IsInRole(RoleNames.CustomerRep, RoleNames.BranchManager);
        var isManager = SessionContext.IsInRole(RoleNames.BranchManager);

        var toolbar = Ui.Toolbar(
            _search,
            Ui.Button("Ara", (_, _) => RefreshData(), ButtonKind.Primary),
            Ui.Button("Temizle", (_, _) => { _search.Clear(); RefreshData(); }),
            Ui.Separator(),
            Ui.Button("Müşteri Detayı", (_, _) => { if (Selected() is { } c) OpenDetail(c); }));

        if (canWrite)
        {
            toolbar.Controls.Add(Ui.Separator());
            toolbar.Controls.Add(Ui.Button("+ Bireysel", (_, _) => Create(CustomerType.Individual), ButtonKind.Success));
            toolbar.Controls.Add(Ui.Button("+ Kurumsal", (_, _) => Create(CustomerType.Corporate), ButtonKind.Success));
            toolbar.Controls.Add(Ui.Button("Düzenle", (_, _) => Edit()));
            toolbar.Controls.Add(Ui.Button("Pasife Al", (_, _) => ChangeStatus("pasife alınacak", id => Get<CustomerService>().Deactivate(id))));
        }
        if (isManager)
        {
            toolbar.Controls.Add(Ui.Button("Aktifleştir", (_, _) => ChangeStatus("aktifleştirilecek", id => Get<CustomerService>().Activate(id))));
            toolbar.Controls.Add(Ui.Button("Bloke Et", (_, _) => ChangeStatus("bloke edilecek", id => Get<CustomerService>().Block(id)), ButtonKind.Danger));
        }
        toolbar.Controls.Add(Ui.Separator());
        toolbar.Controls.Add(Ui.Button("Dışa Aktar", (_, _) => Exporter.ExportCsv(this, _grid, $"musteriler_{DateTime.Today:yyyyMMdd}.csv")));
        toolbar.Controls.Add(_count);

        Ui.Layout(this, _grid, new Control[] { Ui.Header("Müşteriler"), toolbar });
    }

    protected override void LoadData()
    {
        var service = Get<CustomerService>();
        IEnumerable<CustomerOverview> rows = service.GetOverview();

        if (!string.IsNullOrWhiteSpace(_search.Text))
        {
            // Arama veritabanında (ILIKE) yapılır, sonuç özet görünümüyle birleştirilir.
            var ids = service.Search(_search.Text).Select(c => c.Id).ToHashSet();
            rows = rows.Where(r => ids.Contains(r.Id));
        }

        _grid.SetItems(rows);
        _count.Text = $"{_grid.Items.Count} müşteri";
    }

    private CustomerOverview? Selected()
    {
        var item = _grid.SelectedItem;
        if (item is null) Msg.Warn(this, "Lütfen listeden bir müşteri seçin.");
        return item;
    }

    private void OpenDetail(CustomerOverview customer) =>
        Nav.Open($"customer:{customer.Id}", () => new CustomerDetailForm(customer.Id));

    private void Create(CustomerType type)
    {
        using var editor = new CustomerEditForm(null, type);
        if (editor.ShowDialog(this) == DialogResult.OK) RefreshData();
    }

    private void Edit()
    {
        if (Selected() is not { } customer) return;
        using var editor = new CustomerEditForm(customer.Id, customer.CustomerType);
        if (editor.ShowDialog(this) == DialogResult.OK) RefreshData();
    }

    private void ChangeStatus(string verb, Action<long> action)
    {
        if (Selected() is not { } customer) return;
        if (!Msg.Confirm(this, $"{customer.CustomerNo} - {customer.DisplayName} müşterisi {verb}. Onaylıyor musunuz?")) return;
        if (Safe(() => action(customer.Id))) RefreshData();
    }
}
