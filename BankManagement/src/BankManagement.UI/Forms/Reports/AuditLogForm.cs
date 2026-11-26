using System.Text.Json;

namespace BankManagement.UI.Forms;

/// <summary>Denetim kayıtları: kim, ne zaman, hangi kayıtta ne değiştirdi (eski / yeni değerler).</summary>
public sealed class AuditLogForm : BaseForm
{
    private static readonly JsonSerializerOptions Pretty = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly EntityGrid<AuditLog> _grid = new();
    private readonly TextBox _old = Detail();
    private readonly TextBox _new = Detail();
    private Dictionary<long, string> _usernames = new();

    public AuditLogForm()
    {
        Text = "Denetim Kayıtları";

        _grid.Date("Tarih", a => Fmt.Local(a.CreatedAt), true, 90)
             .Col("Kullanıcı", a => a.UserId is long id ? _usernames.GetValueOrDefault(id, $"#{id}") : "-", 80)
             .Col("İşlem", a => a.Action.Tr(), 90)
             .Col("Kayıt Türü", a => a.EntityName, 100)
             .Col("Kayıt No", a => a.EntityId, 60)
             .Col("Bilgisayar", a => a.MachineName, 90);
        _grid.RowColor = a => a.Action switch
        {
            AuditAction.LoginFailed or AuditAction.Delete => Theme.Danger,
            AuditAction.Approve or AuditAction.Reject => Theme.Primary,
            _ => null
        };
        _grid.SelectionChanged += (_, _) => ShowDetail();

        var search = Ui.Text(50);
        search.Width = 220;
        search.PlaceholderText = "Tabloda ara...";
        search.TextChanged += (_, _) => _grid.SetFilter(search.Text);

        var toolbar = Ui.Toolbar(
            Ui.Button("Yenile", (_, _) => RefreshData()),
            Ui.Button("Dışa Aktar", (_, _) => Exporter.ExportCsv(this, _grid, $"denetim_{DateTime.Today:yyyyMMdd}.csv")),
            search,
            Ui.Hint("Son 1000 kayıt. Parola özetleri denetim kaydına yazılmaz."));

        var details = new TableLayoutPanel { ColumnCount = 2, RowCount = 2, Height = 200 };
        details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        details.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        details.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        details.Controls.Add(new Label { Text = "Eski değerler", Font = Theme.Bold, AutoSize = true }, 0, 0);
        details.Controls.Add(new Label { Text = "Yeni değerler", Font = Theme.Bold, AutoSize = true }, 1, 0);
        details.Controls.Add(_old, 0, 1);
        details.Controls.Add(_new, 1, 1);

        Ui.Layout(this, _grid, new Control[] { Ui.Header("Denetim Kayıtları"), toolbar }, details);
    }

    protected override void LoadData()
    {
        // Kullanıcı listesi yalnızca Admin'e açıktır; diğer rollerde kullanıcı numarası gösterilir.
        _usernames = SessionContext.IsInRole(RoleNames.Admin)
            ? Get<UserService>().GetAll().ToDictionary(u => u.Id, u => u.Username)
            : new Dictionary<long, string>();
        _grid.SetItems(Get<AuditService>().GetRecent(1000));
    }

    private void ShowDetail()
    {
        var item = _grid.SelectedItem;
        _old.Text = Format(item?.OldValues);
        _new.Text = Format(item?.NewValues);
    }

    private static string Format(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return string.Empty;
        try
        {
            using var doc = JsonDocument.Parse(json);
            return JsonSerializer.Serialize(doc.RootElement, Pretty).Replace("\n", Environment.NewLine);
        }
        catch (JsonException)
        {
            return json;
        }
    }

    private static TextBox Detail() => new()
    {
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Both,
        WordWrap = false,
        Dock = DockStyle.Fill,
        Font = Theme.Mono,
        BackColor = Color.White
    };
}
