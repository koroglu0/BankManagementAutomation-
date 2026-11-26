namespace BankManagement.UI.Forms;

/// <summary>Ana pencere (MDI): menü, hızlı erişim çubuğu, durum çubuğu. Menüler kullanıcının rolüne göre gösterilir.</summary>
public sealed class MainForm : Form
{
    private readonly System.Windows.Forms.Timer _clockTimer = new() { Interval = 30_000 };
    private readonly ToolStripStatusLabel _clock = new();

    public MainForm()
    {
        Nav.Main = this;
        var user = SessionContext.RequireUser();

        Text = "Banka Yönetim Sistemi";
        Font = Theme.Base;
        IsMdiContainer = true;
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(1100, 700);
        StartPosition = FormStartPosition.CenterScreen;

        foreach (var client in Controls.OfType<MdiClient>())
            client.BackColor = Theme.Surface;

        var menu = BuildMenu();
        var toolbar = BuildToolbar();
        var status = BuildStatus(user);

        // Üstte önce menü, altında araç çubuğu görünsün diye ters sırayla eklenir.
        Controls.Add(toolbar);
        Controls.Add(menu);
        Controls.Add(status);
        MainMenuStrip = menu;

        _clockTimer.Tick += (_, _) => _clock.Text = DateTime.Now.ToString("dd MMMM yyyy dddd, HH:mm");
        _clockTimer.Start();
    }

    /// <summary>Kullanıcı "Oturumu Kapat" dediyse true; Program giriş ekranına döner.</summary>
    public bool LogoutRequested { get; private set; }

    public void ShowChild(string key, Func<Form> create)
    {
        var existing = MdiChildren.FirstOrDefault(f => Equals(f.Tag, key));
        if (existing is not null)
        {
            existing.Activate();
            return;
        }

        var form = create();
        form.Tag = key;
        form.MdiParent = this;
        form.WindowState = FormWindowState.Maximized;
        form.Show();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        OpenDashboard();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel) return;

        try
        {
            using var scope = AppHost.CreateScope();
            scope.ServiceProvider.GetRequiredService<AuthService>().Logout();
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex);
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _clockTimer.Stop();
        Nav.Main = null;
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _clockTimer.Dispose();
        base.Dispose(disposing);
    }

    // ------------------------------------------------------------------ menüler

    private MenuStrip BuildMenu()
    {
        var menu = new MenuStrip { Font = Theme.Base, Padding = new Padding(6, 3, 0, 3) };

        menu.Items.Add(Group("&Dosya",
            Item("Ana Sayfa", OpenDashboard, Keys.F2),
            Item("Parolamı Değiştir", () => { using var f = new ChangePasswordForm(); f.ShowDialog(this); }),
            new ToolStripSeparator(),
            Item("Oturumu Kapat", Logout),
            Item("Çıkış", Close, Keys.Alt | Keys.F4)));

        menu.Items.Add(Group("&Müşteriler",
            Item("Müşteri Listesi", OpenCustomers, Keys.F3),
            new ToolStripSeparator(),
            Item("Yeni Bireysel Müşteri", () => NewCustomer(CustomerType.Individual), Keys.None, RoleNames.CustomerRep, RoleNames.BranchManager),
            Item("Yeni Kurumsal Müşteri", () => NewCustomer(CustomerType.Corporate), Keys.None, RoleNames.CustomerRep, RoleNames.BranchManager)));

        menu.Items.Add(Group("İş&lemler",
            Item("Gişe İşlemleri (Yatırma / Çekme / Havale)", OpenTeller, Keys.F4, RoleNames.Teller, RoleNames.BranchManager),
            Item("İşlem Geçmişi", OpenTransactions, Keys.F5)));

        menu.Items.Add(Group("&Krediler",
            Item("Kredi Yönetimi", OpenLoans, Keys.F6)));

        menu.Items.Add(Group("&Raporlar",
            Item("Raporlar ve Grafikler", () => Nav.Open("reports", () => new ReportForm()), Keys.F7, RoleNames.BranchManager),
            Item("Denetim Kayıtları", () => Nav.Open("audit", () => new AuditLogForm()), Keys.None, RoleNames.BranchManager)));

        menu.Items.Add(Group("&Yönetim",
            Item("Şubeler", () => Nav.Open("branches", () => new BranchListForm()), Keys.None, RoleNames.Admin),
            Item("Personel", () => Nav.Open("employees", () => new EmployeeListForm()), Keys.None, RoleNames.Admin),
            Item("Kullanıcılar", () => Nav.Open("users", () => new UserListForm()), Keys.None, RoleNames.Admin),
            Item("Kredi Türleri", () => Nav.Open("loantypes", () => new LoanTypeListForm()), Keys.None, RoleNames.Admin)));

        menu.Items.Add(Group("Yapay &Zeka",
            Item("Asistan", OpenAssistant, Keys.F8)));

        var window = Group("&Pencere",
            Item("Yan Yana Diz", () => LayoutMdi(MdiLayout.TileVertical)),
            Item("Basamakla", () => LayoutMdi(MdiLayout.Cascade)),
            Item("Tümünü Kapat", () => { foreach (var f in MdiChildren) f.Close(); }));
        menu.Items.Add(window);
        menu.MdiWindowListItem = window;

        menu.Items.Add(Group("Y&ardım", Item("Hakkında", ShowAbout)));
        return menu;
    }

    private ToolStrip BuildToolbar()
    {
        var bar = new ToolStrip
        {
            GripStyle = ToolStripGripStyle.Hidden,
            Padding = new Padding(6, 4, 6, 4),
            BackColor = Color.White,
            Font = Theme.Base,
            RenderMode = ToolStripRenderMode.System
        };

        void Add(string text, Action action, params string[] roles)
        {
            if (roles.Length > 0 && !SessionContext.IsInRole(roles)) return;
            var button = new ToolStripButton(text) { DisplayStyle = ToolStripItemDisplayStyle.Text, Padding = new Padding(8, 4, 8, 4) };
            button.Click += (_, _) => action();
            bar.Items.Add(button);
        }

        Add("🏠 Ana Sayfa", OpenDashboard);
        Add("👥 Müşteriler", OpenCustomers);
        Add("💵 Gişe", OpenTeller, RoleNames.Teller, RoleNames.BranchManager);
        Add("📄 İşlemler", OpenTransactions);
        Add("🏦 Krediler", OpenLoans);
        Add("📊 Raporlar", () => Nav.Open("reports", () => new ReportForm()), RoleNames.BranchManager);
        Add("🤖 Asistan", OpenAssistant);
        return bar;
    }

    private StatusStrip BuildStatus(User user)
    {
        var status = new StatusStrip { Font = Theme.Base, SizingGrip = false };
        status.Items.Add(new ToolStripStatusLabel($"👤 {user.Employee?.FullName ?? user.Username} ({user.Username})"));
        status.Items.Add(new ToolStripStatusLabel($"Rol: {Fmt.Role(user.Role?.Name)}") { BorderSides = ToolStripStatusLabelBorderSides.Left });
        status.Items.Add(new ToolStripStatusLabel($"Şube: {user.Employee?.Branch?.Name ?? "-"}") { BorderSides = ToolStripStatusLabelBorderSides.Left });
        status.Items.Add(new ToolStripStatusLabel($"Veritabanı: {AppHost.DatabaseDescription}") { BorderSides = ToolStripStatusLabelBorderSides.Left });
        status.Items.Add(new ToolStripStatusLabel($"Yapay zeka: {AppHost.AiDescription}") { BorderSides = ToolStripStatusLabelBorderSides.Left });
        status.Items.Add(new ToolStripStatusLabel { Spring = true });
        _clock.Text = DateTime.Now.ToString("dd MMMM yyyy dddd, HH:mm");
        status.Items.Add(_clock);
        return status;
    }

    private static ToolStripMenuItem Group(string text, params ToolStripItem[] items)
    {
        var group = new ToolStripMenuItem(text);
        group.DropDownItems.AddRange(items);
        // Kullanıcının hiçbir alt menüye yetkisi yoksa üst menü de gizlenir.
        group.Available = items.OfType<ToolStripMenuItem>().Any(i => i.Available);
        return group;
    }

    private static ToolStripMenuItem Item(string text, Action action, Keys keys = Keys.None, params string[] roles)
    {
        var item = new ToolStripMenuItem(text, null, (_, _) => action()) { ShortcutKeys = keys };
        if (roles.Length > 0 && !SessionContext.IsInRole(roles))
            item.Available = false;
        return item;
    }

    // ------------------------------------------------------------------ eylemler

    private void OpenDashboard() => Nav.Open("dashboard", () => new DashboardForm());

    private void OpenCustomers() => Nav.Open("customers", () => new CustomerListForm());

    private void OpenTeller() => Nav.Open("teller", () => new TellerForm());

    private void OpenTransactions() => Nav.Open("transactions", () => new TransactionListForm());

    private void OpenLoans() => Nav.Open("loans", () => new LoanListForm());

    private void OpenAssistant() => Nav.Open("assistant", () => new AiAssistantForm());

    private void NewCustomer(CustomerType type)
    {
        using var editor = new CustomerEditForm(null, type);
        if (editor.ShowDialog(this) != DialogResult.OK) return;
        foreach (var list in MdiChildren.OfType<CustomerListForm>()) list.RefreshData();
    }

    private void Logout()
    {
        if (!Msg.Confirm(this, "Oturum kapatılsın mı?")) return;
        LogoutRequested = true;
        Close();
    }

    private void ShowAbout() => Msg.Info(this,
        "Banka Yönetim Sistemi" + Environment.NewLine + Environment.NewLine +
        "Katmanlar: Entities · DataAccess (EF Core + PostgreSQL) · Business · UI (Windows Forms)" + Environment.NewLine +
        $"Veritabanı: {AppHost.DatabaseDescription}" + Environment.NewLine +
        $"Yapay zeka: {AppHost.AiDescription}" + Environment.NewLine + Environment.NewLine +
        $"Hata günlükleri: {ErrorLog.Directory}");
}
