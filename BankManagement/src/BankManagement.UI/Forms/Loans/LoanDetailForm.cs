namespace BankManagement.UI.Forms;

/// <summary>Kredi detayı: bilgiler, ödeme planı, risk değerlendirmeleri ve kredi işlemleri.</summary>
public sealed class LoanDetailForm : BaseForm
{
    private readonly long _loanId;
    private readonly Label _header = Ui.Header("Kredi");
    private readonly TableLayoutPanel _info = new()
    {
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        ColumnCount = 4,
        Padding = new Padding(12, 8, 12, 8),
        BackColor = Theme.PrimaryLight
    };
    private readonly EntityGrid<LoanInstallment> _installments = new();
    private readonly EntityGrid<LoanRiskAssessment> _assessments = new();
    private readonly TextBox _explanation = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.White };
    private readonly Button _assess;
    private readonly Button _approve;
    private readonly Button _reject;
    private readonly Button _pay;

    private Loan? _loan;

    public LoanDetailForm(long loanId)
    {
        _loanId = loanId;
        Text = "Kredi Detayı";

        for (var i = 0; i < 4; i++)
            _info.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, i % 2 == 0 ? 15 : 35));

        _installments.Number("No", i => i.InstallmentNo, 30)
                     .Date("Vade Tarihi", i => Fmt.Day(i.DueDate), false, 80)
                     .Money("Anapara", i => i.PrincipalPart)
                     .Money("Faiz", i => i.InterestPart)
                     .Money("Taksit", i => i.TotalAmount)
                     .Date("Ödeme Tarihi", i => Fmt.Local(i.PaidAt), true, 90)
                     .Col("Durum", i => i.IsPaid ? "Ödendi" : i.IsOverdue ? $"Gecikmede ({i.DaysOverdue} gün)" : "Bekliyor", 90);
        _installments.RowColor = i => i.IsPaid ? Theme.Success : i.IsOverdue ? Theme.Danger : null;

        _assessments.Date("Tarih", a => Fmt.Local(a.CreatedAt), true, 90)
                    .Col("Değerlendiren", a => a.ModelName, 120)
                    .Number("Risk Puanı", a => a.RiskScore, 60)
                    .Col("Risk Düzeyi", a => a.RiskLevel.Tr(), 60)
                    .Col("Öneri", a => a.Recommendation.Tr(), 80);
        _assessments.RowColor = a => a.RiskLevel switch
        {
            RiskLevel.High => Theme.Danger,
            RiskLevel.Medium => Theme.Warning,
            _ => Theme.Success
        };
        _assessments.SelectionChanged += (_, _) => _explanation.Text = _assessments.SelectedItem?.Explanation ?? string.Empty;

        _assess = Ui.Button("🤖 Yapay Zeka Risk Analizi", async (_, _) => await Assess(), ButtonKind.Primary);
        _approve = Ui.Button("Onayla ve Kullandır", (_, _) => Approve(), ButtonKind.Success);
        _reject = Ui.Button("Reddet", (_, _) => Reject(), ButtonKind.Danger);
        _pay = Ui.Button("Sıradaki Taksiti Tahsil Et", (_, _) => PayNext(), ButtonKind.Success);

        var toolbar = Ui.Toolbar(Ui.Button("Yenile", (_, _) => RefreshData()), Ui.Separator(), _assess, _approve, _reject, _pay,
                                 Ui.Button("Kullandırım Hesabı Ekstresi", (_, _) => OpenStatement()));

        var installmentsBox = new GroupBox { Text = "Ödeme Planı", Padding = new Padding(6) };
        installmentsBox.Controls.Add(_installments);

        var assessmentBox = new GroupBox { Text = "Risk Değerlendirmeleri", Padding = new Padding(6) };
        var assessmentSplit = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical };
        assessmentSplit.Panel1.Controls.Add(_assessments);
        _explanation.Dock = DockStyle.Fill;
        assessmentSplit.Panel2.Controls.Add(_explanation);
        assessmentBox.Controls.Add(assessmentSplit);

        var split = new SplitContainer { Orientation = Orientation.Horizontal };
        split.Panel1.Controls.Add(installmentsBox);
        installmentsBox.Dock = DockStyle.Fill;
        split.Panel2.Controls.Add(assessmentBox);
        assessmentBox.Dock = DockStyle.Fill;

        Ui.Layout(this, split, new Control[] { _header, _info, toolbar });

        Shown += (_, _) =>
        {
            if (split.Height > 300) split.SplitterDistance = (int)(split.Height * 0.6);
            if (assessmentSplit.Width > 400) assessmentSplit.SplitterDistance = assessmentSplit.Width / 2;
        };
    }

    protected override void LoadData()
    {
        var loan = Get<LoanService>().GetWithInstallments(_loanId);
        _loan = loan;
        Text = $"Kredi: {loan.LoanNo}";
        _header.Text = $"{loan.LoanNo} · {loan.Customer?.DisplayName} · {loan.LoanType?.Name} · {loan.Status.Tr()}";

        _info.SuspendLayout();
        _info.Controls.Clear();
        _info.RowStyles.Clear();
        _info.RowCount = 0;
        AddInfo("Müşteri", $"{loan.Customer?.CustomerNo} - {loan.Customer?.DisplayName}");
        AddInfo("Durum", loan.Status.Tr());
        AddInfo("Anapara", Fmt.Money(loan.PrincipalAmount));
        AddInfo("Aylık faiz", $"%{loan.MonthlyInterestRate:0.###}");
        AddInfo("Vade", $"{loan.TermMonths} ay");
        AddInfo("Aylık taksit", Fmt.Money(loan.MonthlyPayment));
        AddInfo("Toplam geri ödeme", Fmt.Money(loan.TotalRepayment));
        AddInfo("Kalan borç", loan.Status == LoanStatus.Active ? Fmt.Money(loan.RemainingDebt) : "-");
        AddInfo("Kullandırım hesabı", Fmt.Iban(loan.DisbursementAccount?.Iban));
        AddInfo("Başvuru tarihi", $"{Fmt.Local(loan.CreatedAt):dd.MM.yyyy HH:mm}");
        AddInfo("Karar tarihi", loan.DecidedAt is null ? "-" : $"{Fmt.Local(loan.DecidedAt):dd.MM.yyyy HH:mm}");
        AddInfo("Ret gerekçesi", loan.RejectionReason ?? "-");
        _info.ResumeLayout();

        _installments.SetItems(loan.Installments.OrderBy(i => i.InstallmentNo));
        _assessments.SetItems(loan.RiskAssessments.OrderByDescending(a => a.CreatedAt));
        _explanation.Text = _assessments.SelectedItem?.Explanation ?? (loan.Status == LoanStatus.Pending
            ? "Henüz risk değerlendirmesi yapılmadı. 'Yapay Zeka Risk Analizi' düğmesini kullanın."
            : string.Empty);

        var pending = loan.Status == LoanStatus.Pending;
        _assess.Visible = pending && SessionContext.IsInRole(RoleNames.CustomerRep, RoleNames.BranchManager);
        _approve.Visible = _reject.Visible = pending && SessionContext.IsInRole(RoleNames.BranchManager);
        _pay.Visible = loan.Status == LoanStatus.Active && SessionContext.IsInRole(RoleNames.Teller, RoleNames.BranchManager);
    }

    private void AddInfo(string key, string value)
    {
        if (_info.Controls.Count % 4 == 0)
        {
            _info.RowCount++;
            _info.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }
        _info.Controls.Add(new Label { Text = key, AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(3, 4, 3, 4) });
        _info.Controls.Add(new Label { Text = value, AutoSize = true, Font = Theme.Bold, Margin = new Padding(3, 4, 3, 4) });
    }

    private async Task Assess()
    {
        LoanRiskAssessment? result = null;
        if (await SafeAsync(async () => result = await Get<LoanService>().AssessRisk(_loanId), _assess, _approve, _reject))
        {
            LoanActions.ShowAssessment(this, result!);
            RefreshData();
        }
    }

    private void Approve()
    {
        if (_loan is null || !LoanActions.ConfirmApprove(this, _loan, null)) return;
        if (Safe(() => Get<LoanService>().Approve(_loanId)))
        {
            Msg.Info(this, "Kredi onaylandı; anapara hesaba yatırıldı ve ödeme planı oluşturuldu.");
            RefreshData();
        }
    }

    private void Reject()
    {
        if (_loan is null) return;
        var reason = LoanActions.AskRejectReason(this, _loan);
        if (reason is null) return;
        if (Safe(() => Get<LoanService>().Reject(_loanId, reason))) RefreshData();
    }

    private void PayNext()
    {
        var next = _loan?.NextUnpaidInstallment();
        if (next is null)
        {
            Msg.Info(this, "Ödenmemiş taksit yok.");
            return;
        }
        if (!Msg.Confirm(this, $"{next.InstallmentNo}. taksit ({Fmt.Money(next.TotalAmount)}, vade {next.DueDate:dd.MM.yyyy}) " +
                               $"{Fmt.Iban(_loan!.DisbursementAccount?.Iban)} hesabından tahsil edilecek. Onaylıyor musunuz?"))
            return;

        Transaction? tx = null;
        if (Safe(() => tx = Get<LoanService>().PayInstallment(next.Id)))
        {
            Msg.Info(this, $"Taksit tahsil edildi. Referans: {tx!.ReferenceNo}");
            RefreshData();
        }
    }

    private void OpenStatement()
    {
        if (_loan is null) return;
        var accountId = _loan.DisbursementAccountId;
        Nav.Open($"statement:{accountId}", () => new StatementForm(accountId));
    }
}
