namespace CivicPulse.Domain.Entities;

/// <summary>Append-only record of security-relevant and administrative actions.</summary>
public class AuditLog
{
    public Guid Id { get; private set; }
    public Guid? UserId { get; private set; }
    public string UserName { get; private set; } = string.Empty;
    public string Action { get; private set; } = string.Empty;
    public string EntityType { get; private set; } = string.Empty;
    public Guid? EntityId { get; private set; }
    public string Details { get; private set; } = string.Empty;
    public string? IpAddress { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private AuditLog()
    {
    }

    public static AuditLog Create(
        Guid? userId,
        string? userName,
        string action,
        string entityType,
        Guid? entityId,
        string? details,
        string? ipAddress,
        DateTime nowUtc)
    {
        return new AuditLog
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            UserName = string.IsNullOrWhiteSpace(userName) ? "system" : userName.Trim(),
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Details = details ?? string.Empty,
            IpAddress = ipAddress,
            CreatedAt = nowUtc
        };
    }
}
