namespace BankManagement.UI.Forms;

/// <summary>Kredi yönetimi: onay bekleyen başvurular ve gecikmiş taksitler.</summary>
public sealed class LoanListForm : BaseForm
{
    private readonly EntityGrid<Loan> _pending = new() { Key = l => l.Id };
    private readonly EntityGrid<LoanInstallment> _overdue = new() { Key = i => i.Id };
    private readonly Button _assess;
    private Dictionary<long, string> _customerNames = new();

    public LoanListForm()
    {
        Text = "Kredi Yönetimi";

        _pending.Col("Kredi No", l => l.LoanNo, 80)
                .Col("Müşteri", l => _customerNames.GetValueOrDefault(l.CustomerId), 160)
                .Col("Kredi Türü", l => l.LoanType?.Name, 110)
                .Money("Tutar", l => l.PrincipalAmount)
                .Number("Vade (ay)", l => l.TermMonths)
                .Col("Aylık Faiz %", l => l.MonthlyInterestRate, 60, "N3", DataGridViewContentAlignment.MiddleRight)
                .Money("Aylık Taksit", l => l.MonthlyPayment)
                .Money("Toplam Geri Ödeme", l => l.TotalRepayment, 100)
                .Date("Başvuru Tarihi", l => Fmt.Local(l.CreatedAt), true, 90);
        _pending.ItemActivated += (_, l) => OpenDetail(l.Id);

        _overdue.Col("Kredi No", i => i.Loan?.LoanNo, 80)
                .Col("Müşteri", i => i.Loan?.Customer?.DisplayName, 160)
                .Number("Taksit No", i => i.InstallmentNo)
                .Date("Vade Tarihi", i => Fmt.Day(i.DueDate), false, 80)
                .Number("Gecikme (gün)", i => i.DaysOverdue, 70)
                .Money("Taksit Tutarı", i => i.TotalAmount);
        _overdue.RowColor = i => i.DaysOverdue > 30 ? Theme.Danger : Theme.Warning;
        _overdue.ItemActivated += (_, i) => OpenDetail(i.LoanId);

        var manager = SessionContext.IsInRole(RoleNames.BranchManager);
        _assess = Ui.Button("🤖 Yapay Zeka Risk Analizi", async (_, _) => await Assess(), ButtonKind.Primary);

        var pendingBar = Ui.Toolbar(Ui.Button("Kredi Detayı", (_, _) => { if (SelectedLoan() is { } l) OpenDetail(l.Id); }));
        if (SessionContext.IsInRole(RoleNames.CustomerRep, RoleNames.BranchManager)) pendingBar.Controls.Add(_assess);
        if (manager)
        {
            pendingBar.Controls.Add(Ui.Button("Onayla ve Kullandır", (_, _) => Approve(), ButtonKind.Success));
            pendingBar.Controls.Add(Ui.Button("Reddet", (_, _) => Reject(), ButtonKind.Danger));
        }
        pendingBar.Controls.Add(Ui.Hint("Dört göz ilkesi: başvuruyu giren kişi kendi başvurusunu onaylayamaz."));

        var overdueBar = Ui.Toolbar(Ui.Button("Kredi Detayı", (_, _) => { if (_overdue.SelectedItem is { } i) OpenDetail(i.LoanId); }));
        if (SessionContext.IsInRole(RoleNames.Teller, RoleNames.BranchManager))
            overdueBar.Controls.Add(Ui.Button("Taksiti Tahsil Et", (_, _) => Collect(), ButtonKind.Success));
        overdueBar.Controls.Add(Ui.Button("Dışa Aktar", (_, _) => Exporter.ExportCsv(this, _overdue, $"gecikmis_taksitler_{DateTime.Today:yyyyMMdd}.csv")));

        var tabs = new TabControl { Padding = new Point(14, 6) };
        tabs.TabPages.Add(Page("Onay Bekleyen Başvurular", _pending, pendingBar));
        tabs.TabPages.Add(Page("Gecikmiş Taksitler", _overdue, overdueBar));

        Ui.Layout(this, tabs, new Control[]
        {
            Ui.Header("Kredi Yönetimi"),
            Ui.Toolbar(Ui.Button("Yenile", (_, _) => RefreshData()),
                       Ui.Hint("Müşterinin tüm kredileri müşteri detayındaki 'Krediler' sekmesinde; yeni başvuru da oradan yapılır."))
        });
    }

    protected override void LoadData()
    {
        _customerNames = Get<CustomerService>().GetOverview().ToDictionary(c => c.Id, c => $"{c.CustomerNo} - {c.DisplayName}");
        _ = Get<LoanTypeService>().GetAll(); // aynı DbContext'te yüklenince Loan.LoanType otomatik bağlanır
        _pending.SetItems(Get<LoanService>().GetPending().OrderBy(l => l.CreatedAt));
        _overdue.SetItems(Get<LoanService>().GetOverdueInstallments());
    }

    private Loan? SelectedLoan()
    {
        var loan = _pending.SelectedItem;
        if (loan is null) Msg.Warn(this, "Lütfen bir başvuru seçin.");
        return loan;
    }

    private void OpenDetail(long loanId) => Nav.Open($"loan:{loanId}", () => new LoanDetailForm(loanId));

    private async Task Assess()
    {
        if (SelectedLoan() is not { } loan) return;
        LoanRiskAssessment? result = null;
        if (await SafeAsync(async () => result = await Get<LoanService>().AssessRisk(loan.Id), _assess))
            LoanActions.ShowAssessment(this, result!);
    }

    private void Approve()
    {
        if (SelectedLoan() is not { } loan) return;
        if (!LoanActions.ConfirmApprove(this, loan, _customerNames.GetValueOrDefault(loan.CustomerId))) return;
        if (Safe(() => Get<LoanService>().Approve(loan.Id)))
        {
            Msg.Info(this, $"{loan.LoanNo} onaylandı; anapara hesaba yatırıldı.");
            RefreshData();
        }
    }

    private void Reject()
    {
        if (SelectedLoan() is not { } loan) return;
        var reason = LoanActions.AskRejectReason(this, loan);
        if (reason is null) return;
        if (Safe(() => Get<LoanService>().Reject(loan.Id, reason))) RefreshData();
    }

    private void Collect()
    {
        if (_overdue.SelectedItem is not { } installment)
        {
            Msg.Warn(this, "Lütfen bir taksit seçin.");
            return;
        }
        if (!Msg.Confirm(this, $"{installment.Loan?.LoanNo} kredisinin {installment.InstallmentNo}. taksiti ({Fmt.Money(installment.TotalAmount)}) " +
                               "kredinin bağlı olduğu hesaptan tahsil edilecek. Onaylıyor musunuz?"))
            return;

        Transaction? tx = null;
        if (Safe(() => tx = Get<LoanService>().PayInstallment(installment.Id)))
        {
            Msg.Info(this, $"Taksit tahsil edildi. Referans: {tx!.ReferenceNo}");
            RefreshData();
        }
    }

    private static TabPage Page(string title, Control grid, Control toolbar)
    {
        var page = new TabPage(title) { BackColor = Color.White };
        Ui.Layout(page, grid, new[] { toolbar });
        return page;
    }
}
