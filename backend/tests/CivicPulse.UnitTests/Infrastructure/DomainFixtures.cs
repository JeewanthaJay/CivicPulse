using CivicPulse.Domain.Entities;
using CivicPulse.Domain.Enums;
using CivicPulse.Domain.ValueObjects;

namespace CivicPulse.UnitTests.Infrastructure;

/// <summary>Deterministic entities and identifiers shared by the domain unit tests.</summary>
internal static class DomainFixtures
{
    public static readonly Guid CategoryId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    public static readonly Guid OtherCategoryId = Guid.Parse("10000000-0000-0000-0000-000000000002");
    public static readonly Guid ReporterId = Guid.Parse("20000000-0000-0000-0000-000000000001");
    public static readonly Guid OtherCitizenId = Guid.Parse("20000000-0000-0000-0000-000000000002");
    public static readonly Guid ManagerId = Guid.Parse("30000000-0000-0000-0000-000000000001");
    public static readonly Guid OtherManagerId = Guid.Parse("30000000-0000-0000-0000-000000000002");
    public static readonly Guid StaffId = Guid.Parse("40000000-0000-0000-0000-000000000001");
    public static readonly Guid SecondStaffId = Guid.Parse("40000000-0000-0000-0000-000000000002");
    public static readonly Guid DepartmentId = Guid.Parse("50000000-0000-0000-0000-000000000001");
    public static readonly Guid OtherDepartmentId = Guid.Parse("50000000-0000-0000-0000-000000000002");

    public const string Title = "Large pothole on Main Street";
    public const string Description = "A large pothole has opened in front of the market and vehicles are swerving to avoid it every morning.";
    public const string Address = "Main Street, Colombo 01";

    public static readonly DateTime Now = new(2026, 3, 1, 9, 0, 0, DateTimeKind.Utc);

    public static GeoCoordinate Coordinate => new(6.9271, 79.8612);

    public static Issue NewIssue(
        string title = Title,
        string description = Description,
        string address = Address,
        string reference = "cp-2026-000001",
        Guid? categoryId = null,
        Guid? reporterId = null,
        IssuePriority priority = IssuePriority.Medium,
        DateTime? nowUtc = null,
        GeoCoordinate? coordinate = null) =>
        Issue.Create(
            reference,
            title,
            description,
            categoryId ?? CategoryId,
            priority,
            coordinate ?? Coordinate,
            address,
            reporterId ?? ReporterId,
            nowUtc ?? Now);

    /// <summary>Builds an issue in the requested workflow state using only the public domain methods.</summary>
    public static Issue IssueInStatus(IssueStatus status)
    {
        if (status == IssueStatus.Submitted)
        {
            return NewIssue();
        }

        var issue = NewIssue();
        if (status == IssueStatus.Rejected)
        {
            issue.ChangeStatus(IssueStatus.Rejected, ManagerId, "Duplicate of an existing report", Now.AddMinutes(1));
            return issue;
        }

        issue.ChangeStatus(IssueStatus.UnderReview, ManagerId, "Reviewing the report", Now.AddMinutes(1));
        if (status == IssueStatus.UnderReview)
        {
            return issue;
        }

        issue.ChangeStatus(IssueStatus.Approved, ManagerId, "Approved for repair", Now.AddMinutes(2));
        if (status == IssueStatus.Approved)
        {
            return issue;
        }

        issue.Assign(DepartmentId, StaffId, ManagerId, "Assigned to the road crew", Now.AddMinutes(3));
        if (status == IssueStatus.Assigned)
        {
            return issue;
        }

        issue.ChangeStatus(IssueStatus.InProgress, StaffId, "Crew on site", Now.AddMinutes(4));
        if (status == IssueStatus.InProgress)
        {
            return issue;
        }

        issue.ChangeStatus(IssueStatus.Resolved, StaffId, "Pothole patched", Now.AddMinutes(5));
        if (status == IssueStatus.Resolved)
        {
            return issue;
        }

        issue.ChangeStatus(IssueStatus.Reopened, ReporterId, "The patch has sunk again", Now.AddMinutes(6));
        if (status == IssueStatus.Reopened)
        {
            return issue;
        }

        throw new ArgumentOutOfRangeException(nameof(status), status, "Unsupported fixture status.");
    }
}
