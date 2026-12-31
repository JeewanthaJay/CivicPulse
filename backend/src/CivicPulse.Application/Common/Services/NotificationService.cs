using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Application.Common.Mapping;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Entities;
using CivicPulse.Domain.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;

namespace CivicPulse.Application.Common.Services;

/// <summary>
/// Creates notification rows inside the current unit of work and pushes them over SignalR
/// after the transaction has been committed. A realtime failure never fails the business operation.
/// </summary>
public sealed class NotificationService(
    IAppDbContext db,
    UserManager<ApplicationUser> userManager,
    IRealtimeNotifier realtime,
    TimeProvider clock,
    ILogger<NotificationService> logger)
{
    private readonly List<(Guid UserId, NotificationDto Notification)> _pending = [];

    public Notification Add(Guid userId, NotificationType type, string title, string message, Guid? issueId)
    {
        var notification = Notification.Create(userId, type, title, message, issueId, clock.GetUtcNow().UtcDateTime);
        db.Notifications.Add(notification);
        _pending.Add((userId, notification.ToDto()));
        return notification;
    }

    /// <summary>Adds a notification for every active user holding the given role.</summary>
    public async Task AddToRoleAsync(string role, NotificationType type, string title, string message, Guid? issueId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var users = await userManager.GetUsersInRoleAsync(role);
        foreach (var user in users.Where(user => user.IsActive))
        {
            Add(user.Id, type, title, message, issueId);
        }
    }

    public async Task AddToRolesAsync(IEnumerable<string> roles, NotificationType type, string title, string message, Guid? issueId, CancellationToken cancellationToken)
    {
        var notified = new HashSet<Guid>();
        var countBefore = _pending.Count;

        foreach (var role in roles)
        {
            var users = await userManager.GetUsersInRoleAsync(role);
            foreach (var user in users.Where(user => user.IsActive && !notified.Contains(user.Id)))
            {
                notified.Add(user.Id);
                Add(user.Id, type, title, message, issueId);
            }
        }
        _ = countBefore;
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>Pushes all queued notifications to connected clients. Call only after SaveChanges succeeded.</summary>
    public async Task DispatchAsync(CancellationToken cancellationToken)
    {
        if (_pending.Count == 0)
        {
            return;
        }

        var pending = _pending.ToList();
        _pending.Clear();

        foreach (var (userId, notification) in pending)
        {
            try
            {
                await realtime.NotifyUserAsync(userId, notification, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Realtime delivery is best-effort; the notification is already persisted and will be fetched on next load.
                logger.LogWarning(ex, "Failed to push realtime notification {NotificationId} to user {UserId}.", notification.Id, userId);
            }
        }
    }
}
