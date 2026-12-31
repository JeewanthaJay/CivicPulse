using CivicPulse.Domain.Enums;
using CivicPulse.Domain.Exceptions;

namespace CivicPulse.Domain.Entities;

/// <summary>Immutable audit trail of every issue status transition.</summary>
public class IssueStatusHistory
{
    public const int RemarksMaxLength = 1000;

    public Guid Id { get; private set; }
    public Guid IssueId { get; private set; }
    public Issue? Issue { get; private set; }
    public IssueStatus? FromStatus { get; private set; }
    public IssueStatus ToStatus { get; private set; }
    public Guid ChangedById { get; private set; }
    public ApplicationUser? ChangedBy { get; private set; }
    public DateTime ChangedAt { get; private set; }
    public string? Remarks { get; private set; }

    private IssueStatusHistory()
    {
    }

    public static IssueStatusHistory Record(
        Guid issueId,
        IssueStatus? fromStatus,
        IssueStatus toStatus,
        Guid changedById,
        DateTime nowUtc,
        string? remarks)
    {
        if (issueId == Guid.Empty || changedById == Guid.Empty)
        {
            throw new DomainException("A status history entry requires an issue and an actor.");
        }

        var trimmedRemarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();
        if (trimmedRemarks is { Length: > RemarksMaxLength })
        {
            throw new DomainException($"Status remarks cannot exceed {RemarksMaxLength} characters.");
        }

        return new IssueStatusHistory
        {
            Id = Guid.NewGuid(),
            IssueId = issueId,
            FromStatus = fromStatus,
            ToStatus = toStatus,
            ChangedById = changedById,
            ChangedAt = nowUtc,
            Remarks = trimmedRemarks
        };
    }
}
