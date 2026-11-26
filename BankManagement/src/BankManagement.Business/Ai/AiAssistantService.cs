using System.Text;
using BankManagement.Business.Security;
using BankManagement.Business.Services;
using BankManagement.DataAccess;
using BankManagement.Entities;
using BankManagement.Entities.Enums;
using BankManagement.Entities.Exceptions;

namespace BankManagement.Business.Ai;

/// <summary>
/// Personel için soru-cevap asistanı. Modele müşteri kişisel verisi gönderilmez;
/// yalnızca ürün tanımları ve toplu (anonim) istatistikler bağlam olarak verilir.
/// </summary>
public class AiAssistantService
{
    private readonly IAiClient _client;
    private readonly IUnitOfWork _uow;
    private readonly AuditService _audit;

    public AiAssistantService(IAiClient client, IUnitOfWork uow, AuditService audit)
    {
        _client = client;
        _uow = uow;
        _audit = audit;
    }

    public AiConversation StartConversation(string title)
    {
        var user = SessionContext.RequireUser();
        title = string.IsNullOrWhiteSpace(title) ? $"Sohbet {DateTime.Now:dd.MM.yyyy HH:mm}" : title.Trim();

        var conversation = new AiConversation
        {
            UserId = user.Id,
            Title = title.Length > 150 ? title[..150] : title
        };
        _uow.Repository<AiConversation>().Add(conversation);
        _uow.SaveChanges();
        return conversation;
    }

    public IReadOnlyList<AiConversation> GetConversations()
    {
        var user = SessionContext.RequireUser();
        return _uow.Repository<AiConversation>().Query()
                   .Where(c => c.UserId == user.Id)
                   .OrderByDescending(c => c.CreatedAt)
                   .ToList();
    }

    /// <summary>Soruyu modele gönderir; yanıt başarılıysa soru ve yanıtı birlikte kaydeder.</summary>
    public async Task<AiMessage> Ask(long conversationId, string question, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(question))
            throw new ValidationException("Soru boş olamaz.");
        question = question.Trim();

        var conversation = GetOwnConversation(conversationId);
        var history = LoadMessages(conversationId)
            .TakeLast(BankSettings.AiHistoryLimit - 1)
            .ToList();
        history.Add(new AiMessage { Role = AiMessageRole.User, Content = question }); // geçici, henüz kaydedilmedi

        var systemPrompt = BuildContext(question);
        var reply = await _client.Complete(systemPrompt, history, cancellationToken).ConfigureAwait(false);

        conversation.AddMessage(AiMessageRole.User, question);
        var answer = conversation.AddMessage(AiMessageRole.Assistant, reply);
        _uow.SaveChanges();

        _audit.Log(AuditAction.AiQuery, nameof(AiConversation), conversation.Id.ToString(),
            newValues: new { Provider = _client.ProviderName, Model = _client.ModelName, QuestionLength = question.Length });
        return answer;
    }

    public IReadOnlyList<AiMessage> GetHistory(long conversationId)
    {
        _ = GetOwnConversation(conversationId);
        return LoadMessages(conversationId);
    }

    private AiConversation GetOwnConversation(long conversationId)
    {
        var user = SessionContext.RequireUser();
        var conversation = _uow.Repository<AiConversation>().GetById(conversationId)
                           ?? throw new EntityNotFoundException("Sohbet", conversationId);
        if (conversation.UserId != user.Id)
            throw new AuthorizationException("sohbetin sahibi");
        return conversation;
    }

    private List<AiMessage> LoadMessages(long conversationId) =>
        _uow.Repository<AiMessage>().Query()
            .Where(m => m.ConversationId == conversationId)
            .OrderBy(m => m.CreatedAt).ThenBy(m => m.Id)
            .ToList();

    /// <summary>Sistem istemi: rol, kurallar, oturum bilgisi, ürün kataloğu ve anonim istatistikler.</summary>
    private string BuildContext(string question)
    {
        var user = SessionContext.RequireUser();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var sb = new StringBuilder();

        sb.AppendLine("Sen bir Türk bankasının şube personeline yardım eden iç asistansın.");
        sb.AppendLine("Kurallar:");
        sb.AppendLine("- Türkçe, kısa ve net yanıt ver.");
        sb.AppendLine("- Yalnızca aşağıdaki bağlamda verilen bilgilere ve genel bankacılık bilgisine dayan; müşteri verisi, rakam veya mevzuat uydurma. Emin değilsen bunu söyle.");
        sb.AppendLine("- Kredi onayı, işlem iptali gibi kararlar her zaman yetkili personele aittir; sen yalnızca öneride bulunursun.");
        sb.AppendLine("- Kullanıcı parola, kart numarası, CVV gibi gizli bilgileri paylaşırsa bunları tekrar etme ve paylaşmamasını hatırlat.");
        sb.AppendLine();
        sb.AppendLine($"Oturum: {user.Employee?.FullName ?? user.Username}, rol: {user.Role?.Name}, şube: {user.Employee?.Branch?.Name ?? "-"}. Bugün: {today:dd.MM.yyyy}.");
        sb.AppendLine();

        sb.AppendLine("Kredi ürünleri (aylık faiz %):");
        foreach (var t in _uow.Repository<LoanType>().Find(t => t.IsActive))
            sb.AppendLine($"- {t.Name}: {t.MinAmount:N0}-{t.MaxAmount:N0} TL, {t.MinTermMonths}-{t.MaxTermMonths} ay, %{t.MonthlyInterestRate:0.###}");
        sb.AppendLine();

        sb.AppendLine("Banka geneli anlık istatistikler:");
        sb.AppendLine($"- Aktif müşteri: {_uow.Customers.Query().Count(c => c.Status == CustomerStatus.Active)}");
        sb.AppendLine($"- Açık hesap: {_uow.Accounts.Query().Count(a => a.Status != AccountStatus.Closed)}");
        sb.AppendLine($"- Aktif kredi: {_uow.Loans.Query().Count(l => l.Status == LoanStatus.Active)}");
        sb.AppendLine($"- Onay bekleyen kredi başvurusu: {_uow.Loans.Query().Count(l => l.Status == LoanStatus.Pending)}");
        sb.AppendLine($"- Gecikmiş taksit: {_uow.Repository<LoanInstallment>().Query().Count(i => i.PaidAt == null && i.DueDate < today)}");
        sb.AppendLine();
        sb.AppendLine($"Hesaplar arası havale günlük limiti {BankSettings.DailyTransferLimit:N0}, para çekme günlük limiti {BankSettings.DailyWithdrawalLimit:N0} (hesap para birimi).");

        return sb.ToString();
    }
}
