using CivicPulse.Domain.Exceptions;

namespace CivicPulse.Domain.Entities;

/// <summary>
/// A comment on an issue. Internal notes (<see cref="IsInternal"/> = true) are staff-only and are
/// filtered out of every citizen-facing projection in the application layer.
/// </summary>
public class IssueComment
{
    public const int BodyMaxLength = 2000;

    public Guid Id { get; private set; }
    public Guid IssueId { get; private set; }
    public Issue? Issue { get; private set; }
    public Guid AuthorId { get; private set; }
    public ApplicationUser? Author { get; private set; }
    public string Body { get; private set; } = string.Empty;
    public bool IsInternal { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    private IssueComment()
    {
    }

    public static IssueComment Create(Guid issueId, Guid authorId, string body, bool isInternal, DateTime nowUtc)
    {
        if (issueId == Guid.Empty || authorId == Guid.Empty)
        {
            throw new DomainException("A comment requires an issue and an author.");
        }

        var trimmed = body?.Trim() ?? string.Empty;
        if (trimmed.Length is < 1 or > BodyMaxLength)
        {
            throw new DomainException($"A comment must be between 1 and {BodyMaxLength} characters.");
        }

        return new IssueComment
        {
            Id = Guid.NewGuid(),
            IssueId = issueId,
            AuthorId = authorId,
            Body = trimmed,
            IsInternal = isInternal,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
    }
}
