namespace BankManagement.Entities;

/// <summary>Tüm varlıkların ortak atası: vekil anahtar ve oluşturulma zamanı (UTC).</summary>
public abstract class BaseEntity
{
    public long Id { get; set; }

    public DateTime CreatedAt { get; set; }
}

/// <summary>Güncellenebilen varlıklar: son güncelleme zamanı tutulur (UTC).</summary>
public abstract class AuditableEntity : BaseEntity
{
    public DateTime? UpdatedAt { get; set; }
}
