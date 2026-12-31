using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Domain.Entities;

namespace CivicPulse.Application.Common.Services;

/// <summary>
/// Queues audit log rows in the current DbContext so that they commit atomically with the operation they describe.
/// </summary>
public sealed class AuditService(IAppDbContext db, ICurrentUser currentUser, TimeProvider clock)
{
    public void Log(string action, string entityType, Guid? entityId, string? details = null, Guid? actorId = null, string? actorName = null)
    {
        var log = AuditLog.Create(
            actorId ?? currentUser.UserId,
            actorName ?? currentUser.Name,
            action,
            entityType,
            entityId,
            details,
            currentUser.IpAddress,
            clock.GetUtcNow().UtcDateTime);

        db.AuditLogs.Add(log);
    }
}
