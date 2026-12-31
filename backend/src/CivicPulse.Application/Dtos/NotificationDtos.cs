using CivicPulse.Application.Common.Messaging;
using CivicPulse.Domain.Enums;

namespace CivicPulse.Application.Dtos;

public sealed record NotificationDto(
    Guid Id,
    NotificationType Type,
    string Title,
    string Message,
    Guid? IssueId,
    bool IsRead,
    DateTime CreatedAt,
    DateTime? ReadAt);

public sealed record NotificationPageDto(
    IReadOnlyList<NotificationDto> Items,
    int TotalCount,
    int UnreadCount,
    bool HasMore);

public sealed record GetNotificationsQuery(bool UnreadOnly = false, int Page = 1, int PageSize = 20)
    : IQuery<NotificationPageDto>;
