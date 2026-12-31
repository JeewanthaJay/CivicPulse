namespace CivicPulse.Domain.Enums;

/// <summary>
/// Lifecycle states of a reported community issue.
/// Values are explicit so they remain stable in the database and API.
/// </summary>
public enum IssueStatus
{
    Submitted = 1,
    UnderReview = 2,
    Approved = 3,
    Assigned = 4,
    InProgress = 5,
    Resolved = 6,
    Rejected = 7,
    Reopened = 8
}
