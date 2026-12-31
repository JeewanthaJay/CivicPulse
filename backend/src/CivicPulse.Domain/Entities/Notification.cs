using CivicPulse.Domain.Enums;
using CivicPulse.Domain.Exceptions;

namespace CivicPulse.Domain.Entities;

/// <summary>An in-app notification addressed to a single user.</summary>
public class Notification
{
    public const int TitleMaxLength = 160;
    public const int MessageMaxLength = 600;

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public ApplicationUser? User { get; private set; }
    public NotificationType Type { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string Message { get; private set; } = string.Empty;
    public Guid? IssueId { get; private set; }
    public Issue? Issue { get; private set; }
    public bool IsRead { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? ReadAt { get; private set; }

    private Notification()
    {
    }

    public static Notification Create(
        Guid userId,
        NotificationType type,
        string title,
        string message,
        Guid? issueId,
        DateTime nowUtc)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainException("A notification requires a recipient.");
        }

        var trimmedTitle = title?.Trim() ?? string.Empty;
        var trimmedMessage = message?.Trim() ?? string.Empty;
        if (trimmedTitle.Length is < 1 or > TitleMaxLength)
        {
            throw new DomainException($"Notification title must be between 1 and {TitleMaxLength} characters.");
        }

        if (trimmedMessage.Length is < 1 or > MessageMaxLength)
        {
            throw new DomainException($"Notification message must be between 1 and {MessageMaxLength} characters.");
        }

        return new Notification
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Type = type,
            Title = trimmedTitle,
            Message = trimmedMessage,
            IssueId = issueId,
            IsRead = false,
            CreatedAt = nowUtc
        };
    }

    public bool MarkRead(DateTime nowUtc)
    {
        if (IsRead)
        {
            return false;
        }

        IsRead = true;
        ReadAt = nowUtc;
        return true;
    }
}
