namespace BankManagement.UI.Forms;

/// <summary>Hesap ekstresi: tarih aralığındaki hareketler, toplamlar ve dışa aktarma.</summary>
public sealed class StatementForm : BaseForm
{
    private readonly long _accountId;
    private readonly DateTimePicker _from = Ui.Date(DateTime.Today.AddDays(-30));
    private readonly DateTimePicker _to = Ui.Date(DateTime.Today);
    private readonly EntityGrid<AccountMovement> _grid = new();
    private readonly Label _header = Ui.Header("Hesap Ekstresi");
    private readonly Label _summary = new()
    {
        AutoSize = false,
        Height = 34,
        Padding = new Padding(12, 8, 0, 0),
        BackColor = Theme.PrimaryLight,
        Font = Theme.Bold
    };

    private Account? _account;

    public StatementForm(long accountId)
    {
        _accountId = accountId;
        Text = "Hesap Ekstresi";
        _from.Width = _to.Width = 120;

        _grid.Date("Tarih", m => Fmt.Local(m.CreatedAt), true, 90)
             .Col("Referans", m => m.Transaction?.ReferenceNo, 110)
             .Col("İşlem", m => m.Transaction?.TransactionType.Tr(), 110)
             .Col("Açıklama", m => m.Transaction?.Description, 200)
             .Col("Personel", m => m.Transaction?.PerformedBy?.Username, 70)
             .Money("Borç (Çıkış)", m => m.Direction == MovementDirection.Debit ? m.Amount : null)
             .Money("Alacak (Giriş)", m => m.Direction == MovementDirection.Credit ? m.Amount : null)
             .Money("Bakiye", m => m.BalanceAfter)
             .Col("Durum", m => m.Transaction?.Status.Tr(), 70);
        _grid.RowColor = m => m.Transaction?.Status == TransactionStatus.Reversed ? Theme.Muted : null;

        var toolbar = Ui.Toolbar(
            Ui.ToolbarLabel("Başlangıç"), _from,
            Ui.ToolbarLabel("Bitiş"), _to,
            Ui.Button("Listele", (_, _) => RefreshData(), ButtonKind.Primary),
            Ui.Separator(),
            Ui.Button("Dışa Aktar", (_, _) => Export()));

        Ui.Layout(this, _grid, new Control[] { _header, toolbar }, _summary);
    }

    protected override void LoadData()
    {
        var service = Get<AccountService>();
        _account = service.GetById(_accountId);
        Text = $"Ekstre: {_account.AccountNo}";
        _header.Text = $"{Fmt.Iban(_account.Iban)} · {_account.Customer?.DisplayName} · {Fmt.AccountKind(_account)} · " +
                       $"Bakiye: {Fmt.Money(_account.Balance, _account.CurrencyCode)}";

        var movements = service.GetStatement(_accountId, _from.Value.Date, _to.Value.Date);
        _grid.SetItems(movements);

        var debit = movements.Where(m => m.Direction == MovementDirection.Debit).Sum(m => m.Amount);
        var credit = movements.Where(m => m.Direction == MovementDirection.Credit).Sum(m => m.Amount);
        _summary.Text = $"{movements.Count} hareket   ·   Toplam çıkış: {debit:N2}   ·   Toplam giriş: {credit:N2}   ·   " +
                        $"Net: {credit - debit:N2} {_account.CurrencyCode}";
    }

    private void Export()
    {
        if (_account is null) return;
        var path = Exporter.ExportCsv(this, _grid, $"ekstre_{_account.AccountNo}_{_from.Value:yyyyMMdd}-{_to.Value:yyyyMMdd}.csv");
        if (path is null) return;

        Safe(() => Get<AuditService>().Log(AuditAction.Export, nameof(Account), _accountId.ToString(),
            newValues: new { Rapor = "Hesap ekstresi", Baslangic = _from.Value.Date, Bitis = _to.Value.Date }));
        Msg.Info(this, $"Ekstre kaydedildi:{Environment.NewLine}{path}");
    }
}
