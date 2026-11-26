namespace BankManagement.UI.Forms;

/// <summary>Şube müdürü raporları: şube özeti, günlük işlem hacmi grafiği, müşteri portföyü. Tümü dışa aktarılabilir.</summary>
public sealed class ReportForm : BaseForm
{
    private readonly EntityGrid<BranchSummary> _branches = new();
    private readonly EntityGrid<CustomerOverview> _portfolio = new();
    private readonly EntityGrid<DailyTotal> _daily = new();
    private readonly BarChart _chart = new() { Title = "Günlük tamamlanmış TL işlem hacmi" };
    private readonly DateTimePicker _from = Ui.Date(DateTime.Today.AddDays(-13));
    private readonly DateTimePicker _to = Ui.Date(DateTime.Today);
    private readonly Label _dailySummary = Ui.ToolbarLabel(string.Empty);

    public ReportForm()
    {
        Text = "Raporlar";
        _from.Width = _to.Width = 120;

        _branches.Col("Kod", b => b.BranchCode, 50)
                 .Col("Şube", b => b.BranchName, 150)
                 .Col("Şehir", b => b.City, 80)
                 .Number("Aktif Müşteri", b => b.CustomerCount, 70)
                 .Number("Açık Hesap", b => b.OpenAccountCount, 70)
                 .Money("TL Mevduat", b => b.TotalTryBalance, 110)
                 .Number("Aktif Kredi", b => b.ActiveLoanCount, 70)
                 .Money("Aktif Kredi Anaparası", b => b.ActiveLoanPrincipal, 110)
                 .Number("Bekleyen Başvuru", b => b.PendingLoanCount, 70);

        _daily.Date("Gün", d => Fmt.Day(d.Day), false, 80)
              .Col("Gün Adı", d => d.Day.ToString("dddd"), 80)
              .Money("İşlem Hacmi (TL)", d => d.Amount, 120);

        _portfolio.Col("Müşteri No", c => c.CustomerNo, 80)
                  .Col("Tür", c => c.CustomerType.Tr(), 60)
                  .Col("Ad Soyad / Unvan", c => c.DisplayName, 170)
                  .Col("Şube", c => c.BranchName, 110)
                  .Col("Şehir", c => c.City, 70)
                  .Number("Açık Hesap", c => c.OpenAccountCount)
                  .Money("TL Bakiye", c => c.TotalTryBalance)
                  .Number("Aktif Kredi", c => c.ActiveLoanCount)
                  .Col("Durum", c => c.Status.Tr(), 60);

        var tabs = new TabControl { Padding = new Point(14, 6) };
        tabs.TabPages.Add(Page("Şube Özeti", _branches,
            Ui.Toolbar(Ui.Button("Yenile", (_, _) => RefreshData()),
                       Ui.Button("Dışa Aktar", (_, _) => Export(_branches, "sube_ozeti")))));

        var dailyPage = new TabPage("Günlük İşlem Hacmi") { BackColor = Color.White };
        var dailySplit = new SplitContainer { Orientation = Orientation.Vertical, FixedPanel = FixedPanel.Panel2 };
        _chart.Dock = DockStyle.Fill;
        dailySplit.Panel1.Controls.Add(_chart);
        dailySplit.Panel2.Controls.Add(_daily);
        Ui.Layout(dailyPage, dailySplit, new Control[]
        {
            Ui.Toolbar(Ui.ToolbarLabel("Başlangıç"), _from, Ui.ToolbarLabel("Bitiş"), _to,
                       Ui.Button("Göster", (_, _) => Safe(LoadDaily), ButtonKind.Primary),
                       Ui.Button("Dışa Aktar", (_, _) => Export(_daily, "gunluk_islem_hacmi")),
                       _dailySummary)
        });
        var splitPlaced = false;
        dailyPage.Layout += (_, _) =>
        {
            if (splitPlaced || dailySplit.Width <= 700) return;
            splitPlaced = true;
            dailySplit.SplitterDistance = dailySplit.Width - 340;
        };
        tabs.TabPages.Add(dailyPage);

        var search = Ui.Text(50);
        search.Width = 220;
        search.PlaceholderText = "Tabloda ara...";
        search.TextChanged += (_, _) => _portfolio.SetFilter(search.Text);
        tabs.TabPages.Add(Page("Müşteri Portföyü", _portfolio,
            Ui.Toolbar(search, Ui.Button("Dışa Aktar", (_, _) => Export(_portfolio, "musteri_portfoyu")))));

        Ui.Layout(this, tabs, new Control[] { Ui.Header("Raporlar", "Şube müdürü ve sistem yöneticisi görebilir") });
    }

    protected override void LoadData()
    {
        var reports = Get<ReportService>();
        _branches.SetItems(reports.GetBranchSummary());
        _portfolio.SetItems(reports.GetCustomerOverview().OrderByDescending(c => c.TotalTryBalance));
        LoadDaily();
    }

    private void LoadDaily()
    {
        var from = _from.ToDateOnly();
        var to = _to.ToDateOnly();
        if (to < from) throw new ValidationException("Bitiş tarihi başlangıç tarihinden önce olamaz.");
        if (to.DayNumber - from.DayNumber > 366) throw new ValidationException("En fazla 1 yıllık aralık seçilebilir.");

        var totals = Get<ReportService>().GetDailyTotals(from, to)
            .OrderBy(d => d.Key)
            .Select(d => new DailyTotal(d.Key, d.Value))
            .ToList();
        _daily.SetItems(totals);
        _chart.SetData(totals.Select(d => (d.Day.ToString("dd.MM"), d.Amount)));

        var sum = totals.Sum(d => d.Amount);
        _dailySummary.Text = $"Toplam: {sum:N2} TL · Günlük ortalama: {(totals.Count == 0 ? 0 : sum / totals.Count):N2} TL";
    }

    private void Export<T>(EntityGrid<T> grid, string name) where T : class
    {
        var path = Exporter.ExportCsv(this, grid, $"{name}_{DateTime.Today:yyyyMMdd}.csv");
        if (path is null) return;
        Safe(() => Get<AuditService>().Log(AuditAction.Export, "Report", name, newValues: new { Rapor = name, Satir = grid.VisibleItems.Count() }));
        Msg.Info(this, $"Rapor kaydedildi:{Environment.NewLine}{path}");
    }

    private sealed record DailyTotal(DateOnly Day, decimal Amount);

    private static TabPage Page(string title, Control grid, Control toolbar)
    {
        var page = new TabPage(title) { BackColor = Color.White };
        Ui.Layout(page, grid, new[] { toolbar });
        return page;
    }
}
