using System.Text;

namespace BankManagement.UI.Forms;

/// <summary>İşlem geçmişi: tarih / tür filtresi, referansla arama, ayrıntı ve iptal (ters kayıt).</summary>
public sealed class TransactionListForm : BaseForm
{
    private readonly DateTimePicker _from = Ui.Date(DateTime.Today.AddDays(-7));
    private readonly DateTimePicker _to = Ui.Date(DateTime.Today);
    private readonly ComboBox _type = Ui.Combo();
    private readonly EntityGrid<Transaction> _grid = new() { Key = t => t.Id };
    private readonly Label _summary = new()
    {
        AutoSize = false,
        Height = 32,
        Padding = new Padding(12, 7, 0, 0),
        BackColor = Theme.PrimaryLight,
        Font = Theme.Bold
    };

    public TransactionListForm()
    {
        Text = "İşlem Geçmişi";
        _from.Width = _to.Width = 120;
        _type.Width = 180;

        var types = new List<TransactionType?> { null };
        types.AddRange(Enum.GetValues<TransactionType>().Select(t => (TransactionType?)t));
        _type.SetOptions(types, t => t?.Tr() ?? "Tüm işlem türleri");

        _grid.Date("Tarih", t => Fmt.Local(t.CreatedAt), true, 90)
             .Col("Referans", t => t.ReferenceNo, 120)
             .Col("İşlem Türü", t => t.TransactionType.Tr(), 110)
             .Money("Tutar", t => t.Amount)
             .Col("PB", t => t.CurrencyCode, 40)
             .Col("Açıklama", t => t.Description, 220)
             .Col("Kanal", t => t.Channel.Tr(), 60)
             .Col("Durum", t => t.Status.Tr(), 80);
        _grid.RowColor = t => t.Status == TransactionStatus.Reversed ? Theme.Muted
                            : t.TransactionType == TransactionType.Reversal ? Theme.Warning
                            : null;
        _grid.ItemActivated += (_, t) => ShowDetail(t.ReferenceNo);

        var toolbar = Ui.Toolbar(
            Ui.ToolbarLabel("Başlangıç"), _from,
            Ui.ToolbarLabel("Bitiş"), _to,
            _type,
            Ui.Button("Listele", (_, _) => RefreshData(), ButtonKind.Primary),
            Ui.Separator(),
            Ui.Button("Referansla Bul", (_, _) => FindByReference()),
            Ui.Button("Ayrıntı", (_, _) => { if (Selected() is { } t) ShowDetail(t.ReferenceNo); }));

        if (SessionContext.IsInRole(RoleNames.BranchManager))
            toolbar.Controls.Add(Ui.Button("İşlemi İptal Et", (_, _) => Reverse(), ButtonKind.Danger));

        toolbar.Controls.Add(Ui.Separator());
        toolbar.Controls.Add(Ui.Button("Dışa Aktar", (_, _) => Exporter.ExportCsv(this, _grid, $"islemler_{_from.Value:yyyyMMdd}-{_to.Value:yyyyMMdd}.csv")));

        Ui.Layout(this, _grid, new Control[] { Ui.Header("İşlem Geçmişi"), toolbar }, _summary);
    }

    protected override void LoadData()
    {
        if (_to.Value.Date < _from.Value.Date)
            throw new ValidationException("Bitiş tarihi başlangıç tarihinden önce olamaz.");

        _type.TryGetSelected<TransactionType?>(out var type);
        var fromUtc = _from.Value.Date.ToUniversalTime();
        var toUtc = _to.Value.Date.AddDays(1).ToUniversalTime();
        var items = Get<TransactionService>().GetRecent(fromUtc, toUtc, type);
        _grid.SetItems(items);

        var completed = items.Where(t => t.Status == TransactionStatus.Completed && t.TransactionType != TransactionType.Reversal && t.CurrencyCode == "TRY");
        _summary.Text = $"{items.Count} işlem   ·   Tamamlanmış TL işlem hacmi: {completed.Sum(t => t.Amount):N2} TL" +
                        (items.Count >= 1000 ? "   ·   (ilk 1000 kayıt gösteriliyor)" : string.Empty);
    }

    private Transaction? Selected()
    {
        var item = _grid.SelectedItem;
        if (item is null) Msg.Warn(this, "Lütfen bir işlem seçin.");
        return item;
    }

    private void FindByReference()
    {
        var reference = Prompt.Text(this, "Referansla Bul", "Referans no", maxLength: 30, hint: "Örn. TX20261120000001");
        if (reference is not null) ShowDetail(reference);
    }

    private void ShowDetail(string referenceNo)
    {
        Transaction? tx = null;
        if (!Safe(() => tx = Get<TransactionService>().GetByReferenceNo(referenceNo))) return;

        var sb = new StringBuilder();
        sb.AppendLine($"Referans    : {tx!.ReferenceNo}");
        sb.AppendLine($"İşlem türü  : {tx.TransactionType.Tr()}");
        sb.AppendLine($"Tutar       : {Fmt.Money(tx.Amount, tx.CurrencyCode)}");
        sb.AppendLine($"Tarih       : {Fmt.Local(tx.CreatedAt):dd.MM.yyyy HH:mm:ss}");
        sb.AppendLine($"Kanal       : {tx.Channel.Tr()}");
        sb.AppendLine($"Durum       : {tx.Status.Tr()}");
        sb.AppendLine($"İşlemi yapan: {tx.PerformedBy?.Username}");
        if (!string.IsNullOrWhiteSpace(tx.Description)) sb.AppendLine($"Açıklama    : {tx.Description}");
        sb.AppendLine();
        sb.AppendLine("Hesap hareketleri:");
        foreach (var m in tx.Movements.OrderBy(m => m.Id))
            sb.AppendLine($"  {m.Direction.Tr(),-7} {Fmt.Iban(m.Account?.Iban)}  {m.Amount,15:N2}  →  bakiye {m.BalanceAfter:N2}");

        Msg.Info(this, sb.ToString());
    }

    private void Reverse()
    {
        if (Selected() is not { } tx) return;
        if (!tx.IsReversible)
        {
            Msg.Warn(this, "Bu işlem iptal edilemez. Yalnızca tamamlanmış yatırma, çekme, havale ve faiz işlemleri ters kayıtla iptal edilebilir.");
            return;
        }

        var reason = Prompt.Text(this, "İşlem İptali", "İptal gerekçesi", required: false, maxLength: 200,
                                 hint: $"{tx.ReferenceNo} · {tx.TransactionType.Tr()} · {Fmt.Money(tx.Amount, tx.CurrencyCode)}. Hesaplara ters kayıt atılacak.");
        if (reason is null) return;
        if (!Msg.Confirm(this, $"{tx.ReferenceNo} numaralı işlem ters kayıtla iptal edilecek. Bu işlem geri alınamaz. Onaylıyor musunuz?"))
            return;

        Transaction? reversal = null;
        if (Safe(() => reversal = Get<TransactionService>().Reverse(tx.Id, string.IsNullOrWhiteSpace(reason) ? null : reason)))
        {
            Msg.Info(this, $"İşlem iptal edildi. Ters kayıt referansı: {reversal!.ReferenceNo}");
            RefreshData();
        }
    }
}
