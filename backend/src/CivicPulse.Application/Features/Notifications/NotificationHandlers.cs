using CivicPulse.Application.Common.Exceptions;
using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Application.Common.Mapping;
using CivicPulse.Application.Common.Messaging;
using CivicPulse.Application.Dtos;
using Microsoft.EntityFrameworkCore;

namespace CivicPulse.Application.Features.Notifications;

public sealed class GetNotificationsQueryHandler(
    IAppDbContext db,
    ICurrentUser currentUser) : IRequestHandler<GetNotificationsQuery, NotificationPageDto>
{
    public async Task<NotificationPageDto> Handle(GetNotificationsQuery request, CancellationToken cancellationToken)
    {
        var userId = currentUser.RequireUserId();
        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 50);

        var query = db.Notifications.AsNoTracking().Where(notification => notification.UserId == userId);
        var unreadCount = await db.Notifications.CountAsync(notification => notification.UserId == userId && !notification.IsRead, cancellationToken);

        if (request.UnreadOnly)
        {
            query = query.Where(notification => !notification.IsRead);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(notification => notification.CreatedAt)
            .ThenByDescending(notification => notification.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(MappingExtensions.NotificationProjection)
            .ToListAsync(cancellationToken);

        return new NotificationPageDto(items, totalCount, unreadCount, page * pageSize < totalCount);
    }
}

public sealed record MarkNotificationReadCommand(Guid NotificationId) : ICommand<NotificationDto>;

public sealed class MarkNotificationReadCommandHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    TimeProvider clock) : IRequestHandler<MarkNotificationReadCommand, NotificationDto>
{
    public async Task<NotificationDto> Handle(MarkNotificationReadCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.RequireUserId();

        // Scoping the lookup to the caller guarantees users cannot mark (or probe) other users' notifications.
        var notification = await db.Notifications
            .FirstOrDefaultAsync(candidate => candidate.Id == request.NotificationId && candidate.UserId == userId, cancellationToken)
            ?? throw new NotFoundException("Notification", request.NotificationId);

        if (notification.MarkRead(clock.GetUtcNow().UtcDateTime))
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return notification.ToDto();
    }
}

public sealed record MarkAllNotificationsReadCommand : ICommand<int>;

public sealed class MarkAllNotificationsReadCommandHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    TimeProvider clock) : IRequestHandler<MarkAllNotificationsReadCommand, int>
{
    public async Task<int> Handle(MarkAllNotificationsReadCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.RequireUserId();
        var now = clock.GetUtcNow().UtcDateTime;

        return await db.Notifications
            .Where(notification => notification.UserId == userId && !notification.IsRead)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(notification => notification.IsRead, true)
                    .SetProperty(notification => notification.ReadAt, now),
                cancellationToken);
    }
}
