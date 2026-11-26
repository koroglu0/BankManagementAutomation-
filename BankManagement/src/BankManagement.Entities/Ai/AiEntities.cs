using BankManagement.Entities.Enums;
using BankManagement.Entities.Exceptions;

namespace BankManagement.Entities;

/// <summary>Personelin yapay zeka asistanıyla yaptığı sohbet oturumu.</summary>
public class AiConversation : BaseEntity
{
    public long UserId { get; set; }
    public User User { get; set; } = null!;

    public string Title { get; set; } = null!;

    public ICollection<AiMessage> Messages { get; set; } = new List<AiMessage>();

    public AiMessage AddMessage(AiMessageRole role, string content)
    {
        if (string.IsNullOrWhiteSpace(content))
            throw new ValidationException("Mesaj içeriği boş olamaz.");

        var message = new AiMessage
        {
            Conversation = this,
            Role = role,
            Content = content,
            CreatedAt = DateTime.UtcNow
        };
        Messages.Add(message);
        return message;
    }
}

public class AiMessage : BaseEntity
{
    public long ConversationId { get; set; }
    public AiConversation Conversation { get; set; } = null!;

    public AiMessageRole Role { get; set; }
    public string Content { get; set; } = null!;
    public int? TokenCount { get; set; }
}
