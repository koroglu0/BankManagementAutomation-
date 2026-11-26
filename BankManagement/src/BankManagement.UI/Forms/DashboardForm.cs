namespace BankManagement.UI.Forms;

/// <summary>Açılış ekranı: özet göstergeler ve bugünkü işlemler.</summary>
public sealed class DashboardForm : BaseForm
{
    private readonly FlowLayoutPanel _tiles = new()
    {
        Dock = DockStyle.Top,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Padding = new Padding(10),
        BackColor = Theme.Surface
    };

    private readonly EntityGrid<Transaction> _today = new();

    public DashboardForm()
    {
        Text = "Ana Sayfa";
        var user = SessionContext.RequireUser();

        _today.Date("Saat", t => Fmt.Local(t.CreatedAt), true, 70)
              .Col("Referans", t => t.ReferenceNo, 110)
              .Col("İşlem", t => t.TransactionType.Tr(), 100)
              .Money("Tutar", t => t.Amount)
              .Col("PB", t => t.CurrencyCode, 40)
              .Col("Açıklama", t => t.Description, 180)
              .Col("Durum", t => t.Status.Tr(), 70);
        _today.RowColor = t => t.Status == TransactionStatus.Reversed ? Theme.Muted : null;

        var todayTitle = new Label
        {
            Text = "Bugünkü işlemler",
            Font = Theme.Title,
            AutoSize = false,
            Height = 36,
            Padding = new Padding(12, 8, 0, 0),
            ForeColor = Theme.Primary
        };

        var header = Ui.Header($"Hoş geldiniz, {user.Employee?.FirstName ?? user.Username}",
                               $"{Fmt.Role(user.Role?.Name)} · {user.Employee?.Branch?.Name} · {DateTime.Today:dd MMMM yyyy dddd}");
        var toolbar = Ui.Toolbar(Ui.Button("Yenile", (_, _) => RefreshData()));

        Ui.Layout(this, _today, new Control[] { header, toolbar, _tiles, todayTitle });
    }

    protected override void LoadData()
    {
        var overview = Get<CustomerService>().GetOverview();
        var pending = Get<LoanService>().GetPending();
        var overdue = Get<LoanService>().GetOverdueInstallments();

        var from = DateTime.Today.ToUniversalTime();
        var to = DateTime.Today.AddDays(1).ToUniversalTime();
        var today = Get<TransactionService>().GetRecent(from, to);

        _tiles.SuspendLayout();
        _tiles.Controls.Clear();
        _tiles.Controls.Add(Tile("Aktif müşteri", overview.Count(c => c.Status == CustomerStatus.Active).ToString("N0"), Theme.Primary));
        _tiles.Controls.Add(Tile("Açık hesap", overview.Sum(c => c.OpenAccountCount).ToString("N0"), Theme.Primary));
        _tiles.Controls.Add(Tile("Toplam TL mevduat", overview.Sum(c => c.TotalTryBalance).ToString("N2"), Theme.Success));
        _tiles.Controls.Add(Tile("Onay bekleyen kredi", pending.Count.ToString("N0"), pending.Count > 0 ? Theme.Warning : Theme.Primary));
        _tiles.Controls.Add(Tile("Gecikmiş taksit", overdue.Count.ToString("N0"), overdue.Count > 0 ? Theme.Danger : Theme.Success));
        _tiles.Controls.Add(Tile("Bugünkü işlem", today.Count.ToString("N0"), Theme.Primary));
        _tiles.ResumeLayout();

        _today.SetItems(today);
    }

    private static Control Tile(string caption, string value, Color color)
    {
        var panel = new Panel
        {
            Size = new Size(220, 92),
            Margin = new Padding(6),
            BackColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle
        };
        var strip = new Panel { Dock = DockStyle.Left, Width = 6, BackColor = color };
        var number = new Label
        {
            Text = value,
            Font = Theme.Big,
            ForeColor = color,
            AutoSize = false,
            Dock = DockStyle.Top,
            Height = 50,
            Padding = new Padding(10, 8, 0, 0)
        };
        var text = new Label
        {
            Text = caption,
            ForeColor = Theme.Muted,
            AutoSize = false,
            Dock = DockStyle.Top,
            Height = 28,
            Padding = new Padding(12, 0, 0, 0)
        };
        panel.Controls.Add(text);
        panel.Controls.Add(number);
        panel.Controls.Add(strip);
        return panel;
    }
}
