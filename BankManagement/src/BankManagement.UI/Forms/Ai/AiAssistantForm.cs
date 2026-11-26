using BankManagement.Business.Ai;

namespace BankManagement.UI.Forms;

/// <summary>
/// Personel için yapay zeka asistanı (Claude / Gemini / Ollama). Sohbetler veritabanında saklanır;
/// modele müşteri kişisel verisi gönderilmez, yalnızca ürün tanımları ve anonim istatistikler bağlam olarak verilir.
/// </summary>
public sealed class AiAssistantForm : BaseForm
{
    private readonly ListBox _conversations = new() { Dock = DockStyle.Fill, IntegralHeight = false, BorderStyle = BorderStyle.None };
    private readonly RichTextBox _transcript = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        BorderStyle = BorderStyle.None,
        BackColor = Color.White,
        Font = new Font("Segoe UI", 10.5f)
    };
    private readonly TextBox _question = new()
    {
        Dock = DockStyle.Fill,
        Multiline = true,
        ScrollBars = ScrollBars.Vertical,
        MaxLength = 4000,
        Font = new Font("Segoe UI", 10.5f),
        PlaceholderText = "Sorunuzu yazın (Ctrl+Enter ile gönderin). Müşteri kimlik / kart bilgisi paylaşmayın."
    };
    private readonly Button _send;
    private readonly Button _cancel;
    private readonly Button _newChat;
    private readonly Label _status = Ui.ToolbarLabel(string.Empty);
    private readonly Font _boldFont = new("Segoe UI", 10.5f, FontStyle.Bold);
    private CancellationTokenSource? _cts;

    public AiAssistantForm()
    {
        Text = "Yapay Zeka Asistanı";

        _send = Ui.Button("Gönder", async (_, _) => await Send(), ButtonKind.Primary);
        _cancel = Ui.Button("Durdur", (_, _) => _cts?.Cancel());
        _cancel.Enabled = false;
        _newChat = Ui.Button("+ Yeni Sohbet", (_, _) => NewConversation(), ButtonKind.Success);

        _question.KeyDown += async (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await Send();
            }
        };
        _conversations.SelectedIndexChanged += (_, _) => ShowHistory();

        // Sol: sohbet listesi
        var left = new Panel { Dock = DockStyle.Fill };
        Ui.Layout(left, _conversations, new Control[] { Ui.Toolbar(_newChat) });

        // Sağ: yazışma + soru kutusu
        var inputPanel = new Panel { Height = 110, Padding = new Padding(8) };
        var sendButtons = new FlowLayoutPanel { Dock = DockStyle.Right, FlowDirection = FlowDirection.TopDown, AutoSize = true };
        sendButtons.Controls.Add(_send);
        sendButtons.Controls.Add(_cancel);
        inputPanel.Controls.Add(_question);
        inputPanel.Controls.Add(sendButtons);

        var transcriptPanel = new Panel { Padding = new Padding(12), BackColor = Color.White };
        transcriptPanel.Controls.Add(_transcript);

        var right = new Panel { Dock = DockStyle.Fill };
        Ui.Layout(right, transcriptPanel, Array.Empty<Control>(), inputPanel, Ui.Toolbar(_status));

        var split = new SplitContainer { FixedPanel = FixedPanel.Panel1 };
        split.Panel1.Controls.Add(left);
        split.Panel2.Controls.Add(right);
        Shown += (_, _) => { if (split.Width > 600) split.SplitterDistance = 260; };

        Ui.Layout(this, split, new Control[] { Ui.Header("Yapay Zeka Asistanı", $"Sağlayıcı: {AppHost.AiDescription}") });
    }

    private AiAssistantService? Assistant => Services.GetService<AiAssistantService>();

    protected override void LoadData()
    {
        if (Assistant is not { } assistant)
        {
            _send.Enabled = _newChat.Enabled = _question.Enabled = false;
            _transcript.Text =
                "Yapay zeka asistanı yapılandırılmamış." + Environment.NewLine + Environment.NewLine +
                "Uygulamayı başlatmadan önce ortam değişkenlerini ayarlayın (anahtarlar koda / repoya yazılmaz):" + Environment.NewLine +
                "  • Claude : ANTHROPIC_API_KEY (veya BANK_AI_API_KEY)" + Environment.NewLine +
                "  • Gemini : BANK_AI_PROVIDER=Gemini ve GEMINI_API_KEY" + Environment.NewLine +
                "  • Ollama : BANK_AI_PROVIDER=Ollama (yerel model, anahtar gerekmez), isteğe bağlı BANK_AI_MODEL" + Environment.NewLine + Environment.NewLine +
                "Not: Kredi risk analizi yapay zeka olmadan da kural tabanlı puanlayıcı ile çalışır.";
            return;
        }

        var selectedId = (_conversations.SelectedItem as Option<AiConversation>)?.Value.Id;
        var conversations = assistant.GetConversations();
        _conversations.BeginUpdate();
        _conversations.Items.Clear();
        foreach (var c in conversations)
            _conversations.Items.Add(new Option<AiConversation>(c, $"{c.Title}  ·  {Fmt.Local(c.CreatedAt):dd.MM HH:mm}"));
        _conversations.EndUpdate();

        if (_conversations.Items.Count == 0)
        {
            _transcript.Text = "Henüz sohbet yok. Bir soru yazıp gönderdiğinizde yeni sohbet otomatik başlar." + Environment.NewLine + Environment.NewLine +
                               "Örnek sorular:" + Environment.NewLine +
                               "  • İhtiyaç kredisi ile taşıt kredisi arasındaki farklar nelerdir?" + Environment.NewLine +
                               "  • Onay bekleyen kaç kredi başvurusu var?" + Environment.NewLine +
                               "  • Müşteriye vadeli hesap açarken nelere dikkat etmeliyim?";
            return;
        }

        var index = 0;
        for (var i = 0; i < _conversations.Items.Count; i++)
            if (((Option<AiConversation>)_conversations.Items[i]!).Value.Id == selectedId) index = i;
        _conversations.SelectedIndex = index;
    }

    private void NewConversation()
    {
        var title = Prompt.Text(this, "Yeni Sohbet", "Başlık", required: false, maxLength: 150, hint: "Boş bırakılırsa tarih-saat kullanılır.");
        if (title is null || Assistant is not { } assistant) return;
        if (Safe(() => assistant.StartConversation(title)))
        {
            _conversations.ClearSelected();
            RefreshData();
            if (_conversations.Items.Count > 0) _conversations.SelectedIndex = 0;
        }
    }

    private void ShowHistory()
    {
        if (_conversations.SelectedItem is not Option<AiConversation> option || Assistant is not { } assistant) return;
        IReadOnlyList<AiMessage> messages = Array.Empty<AiMessage>();
        if (!Safe(() => messages = assistant.GetHistory(option.Value.Id))) return;

        _transcript.Clear();
        foreach (var m in messages) Append(m.Role, m.Content, Fmt.Local(m.CreatedAt));
        if (messages.Count == 0) _transcript.Text = "Bu sohbette henüz mesaj yok.";
    }

    private async Task Send()
    {
        if (Assistant is null || !_send.Enabled) return;
        var question = _question.Text.Trim();
        if (question.Length == 0) return;

        // Seçili sohbet yoksa yenisini başlat.
        if (_conversations.SelectedItem is not Option<AiConversation>)
        {
            var title = question.Length > 60 ? question[..60] + "..." : question;
            if (!Safe(() => Assistant!.StartConversation(title))) return;
            RefreshData();
            if (_conversations.Items.Count > 0) _conversations.SelectedIndex = 0;
        }
        if (_conversations.SelectedItem is not Option<AiConversation> option) return;

        if (_transcript.Text.StartsWith("Bu sohbette")) _transcript.Clear();
        Append(AiMessageRole.User, question, DateTime.Now);
        _question.Clear();
        _status.Text = "Yanıt bekleniyor...";

        _cts = new CancellationTokenSource();
        _cancel.Enabled = true;
        var ok = await SafeAsync(async () =>
        {
            var answer = await Assistant!.Ask(option.Value.Id, question, _cts.Token);
            Append(AiMessageRole.Assistant, answer.Content, DateTime.Now);
        }, _send, _newChat, _conversations);

        _cancel.Enabled = false;
        _cts.Dispose();
        _cts = null;
        _status.Text = ok ? string.Empty : "Yanıt alınamadı; soru kaydedilmedi.";
        if (!ok) _question.Text = question;
        _question.Focus();
    }

    private void Append(AiMessageRole role, string text, DateTime? at)
    {
        _transcript.SelectionStart = _transcript.TextLength;
        _transcript.SelectionFont = _boldFont;
        _transcript.SelectionColor = role == AiMessageRole.User ? Theme.Primary : Theme.Success;
        _transcript.AppendText($"{(role == AiMessageRole.User ? "Siz" : "Asistan")}  ({at:HH:mm}){Environment.NewLine}");
        _transcript.SelectionFont = _transcript.Font;
        _transcript.SelectionColor = Color.FromArgb(30, 30, 30);
        _transcript.AppendText(text.Trim() + Environment.NewLine + Environment.NewLine);
        _transcript.ScrollToCaret();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _cts?.Cancel();
        base.OnFormClosing(e);
    }
}
