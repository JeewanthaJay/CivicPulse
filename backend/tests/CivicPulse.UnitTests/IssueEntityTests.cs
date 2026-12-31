using CivicPulse.Domain.Entities;
using CivicPulse.Domain.Enums;
using CivicPulse.Domain.Exceptions;
using CivicPulse.Domain.ValueObjects;
using CivicPulse.UnitTests.Infrastructure;

namespace CivicPulse.UnitTests;

public sealed class IssueEntityTests
{
    [Fact]
    public void Create_normalizes_input_and_records_the_initial_history_entry()
    {
        var issue = Issue.Create(
            "  cp-2026-000042  ",
            "  " + DomainFixtures.Title + "  ",
            "  " + DomainFixtures.Description + "  ",
            DomainFixtures.CategoryId,
            IssuePriority.High,
            DomainFixtures.Coordinate,
            "  " + DomainFixtures.Address + "  ",
            DomainFixtures.ReporterId,
            DomainFixtures.Now);

        Assert.NotEqual(Guid.Empty, issue.Id);
        Assert.Equal("CP-2026-000042", issue.ReferenceNumber);
        Assert.Equal(DomainFixtures.Title, issue.Title);
        Assert.Equal(DomainFixtures.Description, issue.Description);
        Assert.Equal(DomainFixtures.Address, issue.Address);
        Assert.Equal(DomainFixtures.CategoryId, issue.CategoryId);
        Assert.Equal(IssuePriority.High, issue.Priority);
        Assert.Equal(IssueStatus.Submitted, issue.Status);
        Assert.Equal(DomainFixtures.ReporterId, issue.ReporterId);
        Assert.Equal(DomainFixtures.Coordinate.Latitude, issue.Latitude);
        Assert.Equal(DomainFixtures.Coordinate.Longitude, issue.Longitude);
        Assert.Equal(DomainFixtures.Now, issue.CreatedAt);
        Assert.Equal(DomainFixtures.Now, issue.UpdatedAt);
        Assert.Equal(0, issue.Version);
        Assert.False(issue.HasActiveAssignment);
        Assert.False(issue.IsResolutionConfirmed);
        Assert.Null(issue.ResolvedAt);
        Assert.Null(issue.ResolutionConfirmedAt);
        Assert.Null(issue.RejectedAt);

        var history = Assert.Single(issue.StatusHistory);
        Assert.Equal(issue.Id, history.IssueId);
        Assert.Null(history.FromStatus);
        Assert.Equal(IssueStatus.Submitted, history.ToStatus);
        Assert.Equal(DomainFixtures.ReporterId, history.ChangedById);
        Assert.Equal(DomainFixtures.Now, history.ChangedAt);
        Assert.Equal("Issue reported", history.Remarks);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("     ")]
    public void Create_rejects_titles_that_are_too_short_or_blank(string title)
    {
        var exception = Assert.Throws<DomainException>(() => DomainFixtures.NewIssue(title: title));
        Assert.Contains("Title must be between 5 and 150", exception.Message);
    }

    [Fact]
    public void Create_rejects_titles_descriptions_and_addresses_beyond_their_limits()
    {
        Assert.Contains("Title must be between 5 and 150", Assert.Throws<DomainException>(() => DomainFixtures.NewIssue(title: new string('t', 151))).Message);
        Assert.Contains("Description must be between 20 and 4000", Assert.Throws<DomainException>(() => DomainFixtures.NewIssue(description: "too short")).Message);
        Assert.Contains("Description must be between 20 and 4000", Assert.Throws<DomainException>(() => DomainFixtures.NewIssue(description: new string('d', 4001))).Message);
        Assert.Contains("Address must be between 3 and 300", Assert.Throws<DomainException>(() => DomainFixtures.NewIssue(address: "ab")).Message);
        Assert.Contains("Address must be between 3 and 300", Assert.Throws<DomainException>(() => DomainFixtures.NewIssue(address: "   ")).Message);
        Assert.Contains("Address must be between 3 and 300", Assert.Throws<DomainException>(() => DomainFixtures.NewIssue(address: new string('a', 301))).Message);

        // Exact boundary values are accepted.
        var atBounds = DomainFixtures.NewIssue(
            title: new string('t', 150),
            description: new string('d', 4000),
            address: new string('a', 300));
        Assert.Equal(150, atBounds.Title.Length);
        Assert.Equal(4000, atBounds.Description.Length);
        Assert.Equal(300, atBounds.Address.Length);
        Assert.Equal(20, DomainFixtures.NewIssue(description: new string('d', 20)).Description.Length);
    }

    [Fact]
    public void Create_rejects_missing_identifiers_reference_priority_and_non_utc_timestamps()
    {
        Assert.Contains("reference number", Assert.Throws<DomainException>(() => DomainFixtures.NewIssue(reference: "  ")).Message);
        Assert.Contains("category", Assert.Throws<DomainException>(() => DomainFixtures.NewIssue(categoryId: Guid.Empty)).Message);
        Assert.Contains("reporter", Assert.Throws<DomainException>(() => DomainFixtures.NewIssue(reporterId: Guid.Empty)).Message);
        Assert.Contains("valid issue priority", Assert.Throws<DomainException>(() => DomainFixtures.NewIssue(priority: (IssuePriority)0)).Message);
        Assert.Contains("valid issue priority", Assert.Throws<DomainException>(() => DomainFixtures.NewIssue(priority: (IssuePriority)99)).Message);

        foreach (var kind in new[] { DateTimeKind.Local, DateTimeKind.Unspecified })
        {
            var timestamp = DateTime.SpecifyKind(DomainFixtures.Now, kind);
            var exception = Assert.Throws<DomainException>(() => DomainFixtures.NewIssue(nowUtc: timestamp));
            Assert.Contains("UTC", exception.Message);
        }
    }

    [Fact]
    public void UpdateDetails_changes_content_while_submitted_and_bumps_the_version()
    {
        var issue = DomainFixtures.NewIssue();
        var later = DomainFixtures.Now.AddMinutes(5);

        issue.UpdateDetails(
            "  Large pothole beside the market entrance  ",
            "  A deep pothole beside the market entrance is damaging vehicles and needs urgent repair.  ",
            DomainFixtures.OtherCategoryId,
            IssuePriority.Critical,
            later);

        Assert.Equal("Large pothole beside the market entrance", issue.Title);
        Assert.Equal("A deep pothole beside the market entrance is damaging vehicles and needs urgent repair.", issue.Description);
        Assert.Equal(DomainFixtures.OtherCategoryId, issue.CategoryId);
        Assert.Equal(IssuePriority.Critical, issue.Priority);
        Assert.Equal(later, issue.UpdatedAt);
        Assert.Equal(DomainFixtures.Now, issue.CreatedAt);
        Assert.Equal(1, issue.Version);
        // Editing content is not a workflow step, so no history row is added and the address is untouched.
        Assert.Single(issue.StatusHistory);
        Assert.Equal(DomainFixtures.Address, issue.Address);
    }

    [Fact]
    public void UpdateDetails_is_rejected_once_the_issue_has_left_submitted_or_for_invalid_input()
    {
        foreach (var status in Enum.GetValues<IssueStatus>().Where(status => status != IssueStatus.Submitted))
        {
            var issue = DomainFixtures.IssueInStatus(status);
            var versionBefore = issue.Version;
            var exception = Assert.Throws<DomainException>(() => issue.UpdateDetails("A brand new title", "A brand new description that is definitely long enough.", DomainFixtures.CategoryId, IssuePriority.Low, DomainFixtures.Now.AddDays(1)));
            Assert.Contains("awaiting review", exception.Message);
            Assert.Equal(versionBefore, issue.Version);
        }

        var submitted = DomainFixtures.NewIssue();
        Assert.Contains("category", Assert.Throws<DomainException>(() => submitted.UpdateDetails("Valid title", DomainFixtures.Description, Guid.Empty, IssuePriority.Low, DomainFixtures.Now)).Message);
        Assert.Contains("priority", Assert.Throws<DomainException>(() => submitted.UpdateDetails("Valid title", DomainFixtures.Description, DomainFixtures.CategoryId, (IssuePriority)0, DomainFixtures.Now)).Message);
        Assert.Contains("Title", Assert.Throws<DomainException>(() => submitted.UpdateDetails("x", DomainFixtures.Description, DomainFixtures.CategoryId, IssuePriority.Low, DomainFixtures.Now)).Message);
        Assert.Contains("UTC", Assert.Throws<DomainException>(() => submitted.UpdateDetails("Valid title", DomainFixtures.Description, DomainFixtures.CategoryId, IssuePriority.Low, DateTime.SpecifyKind(DomainFixtures.Now, DateTimeKind.Unspecified))).Message);
        // None of the failed updates mutated the aggregate.
        Assert.Equal(DomainFixtures.Title, submitted.Title);
        Assert.Equal(0, submitted.Version);
    }

    [Fact]
    public void ChangeStatus_enforces_the_transition_table_and_records_history()
    {
        var issue = DomainFixtures.NewIssue();

        // Submitted -> Resolved is not a legal jump and surfaces the dedicated conflict exception.
        var invalid = Assert.Throws<InvalidStatusTransitionException>(() => issue.ChangeStatus(IssueStatus.Resolved, DomainFixtures.ManagerId, null, DomainFixtures.Now.AddMinutes(1)));
        Assert.Equal(IssueStatus.Submitted, invalid.From);
        Assert.Equal(IssueStatus.Resolved, invalid.To);
        Assert.Contains("Submitted", invalid.Message);
        Assert.Contains("Resolved", invalid.Message);
        Assert.Equal(IssueStatus.Submitted, issue.Status);
        Assert.Equal(0, issue.Version);

        var reviewTime = DomainFixtures.Now.AddMinutes(2);
        issue.ChangeStatus(IssueStatus.UnderReview, DomainFixtures.ManagerId, "  Inspecting the report  ", reviewTime);
        Assert.Equal(IssueStatus.UnderReview, issue.Status);
        Assert.Equal(reviewTime, issue.UpdatedAt);
        Assert.Equal(1, issue.Version);

        var approveTime = reviewTime.AddMinutes(3);
        issue.ChangeStatus(IssueStatus.Approved, DomainFixtures.ManagerId, "   ", approveTime);
        Assert.Equal(IssueStatus.Approved, issue.Status);
        Assert.Equal(2, issue.Version);
        Assert.Equal(3, issue.StatusHistory.Count);

        var history = issue.StatusHistory.ToList();
        Assert.Equal((IssueStatus.Submitted, IssueStatus.UnderReview), (history[1].FromStatus!.Value, history[1].ToStatus));
        Assert.Equal("Inspecting the report", history[1].Remarks);
        Assert.Equal(DomainFixtures.ManagerId, history[1].ChangedById);
        Assert.Equal(reviewTime, history[1].ChangedAt);
        Assert.Equal((IssueStatus.UnderReview, IssueStatus.Approved), (history[2].FromStatus!.Value, history[2].ToStatus));
        // Whitespace-only remarks are stored as null rather than blank text.
        Assert.Null(history[2].Remarks);
    }

    [Fact]
    public void ChangeStatus_rejects_unknown_statuses_missing_actors_and_non_utc_times()
    {
        var issue = DomainFixtures.NewIssue();
        Assert.Contains("Unknown issue status", Assert.Throws<DomainException>(() => issue.ChangeStatus((IssueStatus)999, DomainFixtures.ManagerId, null, DomainFixtures.Now)).Message);
        Assert.Contains("requires an actor", Assert.Throws<DomainException>(() => issue.ChangeStatus(IssueStatus.UnderReview, Guid.Empty, null, DomainFixtures.Now)).Message);
        Assert.Contains("UTC", Assert.Throws<DomainException>(() => issue.ChangeStatus(IssueStatus.UnderReview, DomainFixtures.ManagerId, null, DateTime.SpecifyKind(DomainFixtures.Now, DateTimeKind.Local))).Message);
        Assert.Equal(IssueStatus.Submitted, issue.Status);
        Assert.Equal(0, issue.Version);

        // Rejected is terminal: no follow-up transition is possible even for an administrator.
        var rejected = DomainFixtures.IssueInStatus(IssueStatus.Rejected);
        var versionAfterReject = rejected.Version;
        foreach (var next in Enum.GetValues<IssueStatus>())
        {
            Assert.Throws<InvalidStatusTransitionException>(() => rejected.ChangeStatus(next, DomainFixtures.ManagerId, null, DomainFixtures.Now.AddDays(1)));
        }

        Assert.Equal(IssueStatus.Rejected, rejected.Status);
        Assert.Equal(versionAfterReject, rejected.Version);
    }

    [Fact]
    public void Status_timestamps_follow_resolution_reopen_and_rejection()
    {
        var resolved = DomainFixtures.IssueInStatus(IssueStatus.Resolved);
        Assert.Equal(DomainFixtures.Now.AddMinutes(5), resolved.ResolvedAt);
        Assert.Null(resolved.ResolutionConfirmedAt);
        Assert.False(resolved.IsResolutionConfirmed);
        Assert.Null(resolved.RejectedAt);
        var resolvedVersion = resolved.Version;

        var confirmTime = DomainFixtures.Now.AddHours(1);
        resolved.ConfirmResolution(DomainFixtures.ReporterId, confirmTime);
        Assert.Equal(confirmTime, resolved.ResolutionConfirmedAt);
        Assert.True(resolved.IsResolutionConfirmed);
        Assert.Equal(resolvedVersion + 1, resolved.Version);

        // Reopening clears both the resolution and its confirmation.
        var reopenTime = confirmTime.AddHours(2);
        resolved.ChangeStatus(IssueStatus.Reopened, DomainFixtures.ReporterId, "Still leaking", reopenTime);
        Assert.Equal(IssueStatus.Reopened, resolved.Status);
        Assert.Null(resolved.ResolvedAt);
        Assert.Null(resolved.ResolutionConfirmedAt);
        Assert.False(resolved.IsResolutionConfirmed);
        Assert.Equal(reopenTime, resolved.UpdatedAt);

        var rejected = DomainFixtures.IssueInStatus(IssueStatus.Rejected);
        Assert.Equal(DomainFixtures.Now.AddMinutes(1), rejected.RejectedAt);
        Assert.Null(rejected.ResolvedAt);
        Assert.Null(rejected.ResolutionConfirmedAt);

        // Moving through the workflow again after a reopen sets a fresh ResolvedAt and resets confirmation.
        var secondResolvedAt = reopenTime.AddMinutes(30);
        resolved.ChangeStatus(IssueStatus.UnderReview, DomainFixtures.ManagerId, null, secondResolvedAt);
        resolved.ChangeStatus(IssueStatus.Approved, DomainFixtures.ManagerId, null, secondResolvedAt.AddMinutes(1));
        resolved.Assign(DomainFixtures.DepartmentId, DomainFixtures.StaffId, DomainFixtures.ManagerId, null, secondResolvedAt.AddMinutes(2));
        resolved.ChangeStatus(IssueStatus.InProgress, DomainFixtures.StaffId, null, secondResolvedAt.AddMinutes(3));
        resolved.ChangeStatus(IssueStatus.Resolved, DomainFixtures.StaffId, null, secondResolvedAt.AddMinutes(4));
        Assert.Equal(secondResolvedAt.AddMinutes(4), resolved.ResolvedAt);
        Assert.Null(resolved.ResolutionConfirmedAt);
    }

    [Fact]
    public void Assign_moves_approved_and_reopened_issues_to_assigned_and_records_history()
    {
        var approved = DomainFixtures.IssueInStatus(IssueStatus.Approved);
        var versionBefore = approved.Version;
        var assignedAt = DomainFixtures.Now.AddMinutes(10);

        approved.Assign(DomainFixtures.DepartmentId, DomainFixtures.StaffId, DomainFixtures.ManagerId, "  Assigned to the road crew  ", assignedAt);

        Assert.Equal(IssueStatus.Assigned, approved.Status);
        Assert.Equal(DomainFixtures.DepartmentId, approved.DepartmentId);
        Assert.Equal(DomainFixtures.StaffId, approved.AssignedToId);
        Assert.True(approved.HasActiveAssignment);
        Assert.Equal(assignedAt, approved.UpdatedAt);
        Assert.Equal(versionBefore + 1, approved.Version);
        var entry = approved.StatusHistory.Last();
        Assert.Equal(IssueStatus.Approved, entry.FromStatus);
        Assert.Equal(IssueStatus.Assigned, entry.ToStatus);
        Assert.Equal(DomainFixtures.ManagerId, entry.ChangedById);
        Assert.Equal("Assigned to the road crew", entry.Remarks);

        // Reopened -> Assigned uses the default history remark when none is supplied.
        var reopened = DomainFixtures.IssueInStatus(IssueStatus.Reopened);
        reopened.Assign(DomainFixtures.OtherDepartmentId, DomainFixtures.SecondStaffId, DomainFixtures.ManagerId, null, assignedAt.AddMinutes(1));
        Assert.Equal(IssueStatus.Assigned, reopened.Status);
        Assert.Equal(DomainFixtures.OtherDepartmentId, reopened.DepartmentId);
        Assert.Equal(DomainFixtures.SecondStaffId, reopened.AssignedToId);
        var reopenEntry = reopened.StatusHistory.Last();
        Assert.Equal(IssueStatus.Reopened, reopenEntry.FromStatus);
        Assert.Equal(IssueStatus.Assigned, reopenEntry.ToStatus);
        Assert.Equal("Issue assigned", reopenEntry.Remarks);
    }

    [Fact]
    public void Assign_in_assigned_or_in_progress_only_reassigns_without_changing_status()
    {
        var inProgress = DomainFixtures.IssueInStatus(IssueStatus.InProgress);
        var historyBefore = inProgress.StatusHistory.Count;
        var versionBefore = inProgress.Version;
        var reassignedAt = DomainFixtures.Now.AddMinutes(20);

        inProgress.Assign(DomainFixtures.OtherDepartmentId, DomainFixtures.SecondStaffId, DomainFixtures.OtherManagerId, "Handing over", reassignedAt);

        Assert.Equal(IssueStatus.InProgress, inProgress.Status);
        Assert.Equal(DomainFixtures.OtherDepartmentId, inProgress.DepartmentId);
        Assert.Equal(DomainFixtures.SecondStaffId, inProgress.AssignedToId);
        Assert.Equal(reassignedAt, inProgress.UpdatedAt);
        Assert.Equal(versionBefore + 1, inProgress.Version);
        Assert.Equal(historyBefore, inProgress.StatusHistory.Count);

        var assigned = DomainFixtures.IssueInStatus(IssueStatus.Assigned);
        assigned.Assign(DomainFixtures.DepartmentId, DomainFixtures.SecondStaffId, DomainFixtures.ManagerId, null, reassignedAt);
        Assert.Equal(IssueStatus.Assigned, assigned.Status);
        Assert.Equal(DomainFixtures.SecondStaffId, assigned.AssignedToId);
    }

    [Fact]
    public void Assign_rejects_issues_that_are_not_ready_for_assignment_or_have_incomplete_targets()
    {
        foreach (var status in new[] { IssueStatus.Submitted, IssueStatus.UnderReview, IssueStatus.Resolved, IssueStatus.Rejected })
        {
            var issue = DomainFixtures.IssueInStatus(status);
            var departmentBefore = issue.DepartmentId;
            var assigneeBefore = issue.AssignedToId;
            var versionBefore = issue.Version;
            var notReady = Assert.Throws<DomainException>(() => issue.Assign(DomainFixtures.OtherDepartmentId, DomainFixtures.SecondStaffId, DomainFixtures.ManagerId, null, DomainFixtures.Now.AddDays(1)));
            Assert.Contains("cannot be assigned", notReady.Message);
            // A rejected assignment attempt leaves the aggregate untouched (including any earlier assignment on a resolved issue).
            Assert.Equal(departmentBefore, issue.DepartmentId);
            Assert.Equal(assigneeBefore, issue.AssignedToId);
            Assert.Equal(versionBefore, issue.Version);
            Assert.Equal(status, issue.Status);
        }

        // Issues that were never assigned keep both target fields empty.
        Assert.Null(DomainFixtures.IssueInStatus(IssueStatus.Submitted).DepartmentId);
        Assert.Null(DomainFixtures.IssueInStatus(IssueStatus.Submitted).AssignedToId);
        Assert.Null(DomainFixtures.IssueInStatus(IssueStatus.UnderReview).DepartmentId);
        Assert.Null(DomainFixtures.IssueInStatus(IssueStatus.UnderReview).AssignedToId);

        var approved = DomainFixtures.IssueInStatus(IssueStatus.Approved);
        Assert.Throws<DomainException>(() => approved.Assign(Guid.Empty, DomainFixtures.StaffId, DomainFixtures.ManagerId, null, DomainFixtures.Now));
        Assert.Throws<DomainException>(() => approved.Assign(DomainFixtures.DepartmentId, Guid.Empty, DomainFixtures.ManagerId, null, DomainFixtures.Now));
        Assert.Throws<DomainException>(() => approved.Assign(DomainFixtures.DepartmentId, DomainFixtures.StaffId, Guid.Empty, null, DomainFixtures.Now));
        Assert.Throws<DomainException>(() => approved.Assign(DomainFixtures.DepartmentId, DomainFixtures.StaffId, DomainFixtures.ManagerId, null, DateTime.SpecifyKind(DomainFixtures.Now, DateTimeKind.Unspecified)));
        Assert.Equal(IssueStatus.Approved, approved.Status);

        // Approved -> Assigned through ChangeStatus is refused because no assignee exists yet.
        var withoutAssignee = DomainFixtures.IssueInStatus(IssueStatus.Approved);
        var exception = Assert.Throws<DomainException>(() => withoutAssignee.ChangeStatus(IssueStatus.Assigned, DomainFixtures.ManagerId, null, DomainFixtures.Now));
        Assert.Contains("assignment workflow", exception.Message);
        Assert.Equal(IssueStatus.Approved, withoutAssignee.Status);
    }

    [Fact]
    public void ConfirmResolution_requires_the_reporter_a_resolved_issue_and_only_works_once()
    {
        // Wrong caller.
        var resolved = DomainFixtures.IssueInStatus(IssueStatus.Resolved);
        var wrongUser = Assert.Throws<DomainException>(() => resolved.ConfirmResolution(DomainFixtures.StaffId, DomainFixtures.Now.AddHours(1)));
        Assert.Contains("Only the citizen who reported", wrongUser.Message);
        Assert.Null(resolved.ResolutionConfirmedAt);

        // Right caller: the first confirmation succeeds.
        var firstConfirm = DomainFixtures.Now.AddHours(1);
        resolved.ConfirmResolution(DomainFixtures.ReporterId, firstConfirm);
        Assert.Equal(firstConfirm, resolved.ResolutionConfirmedAt);
        Assert.Equal(firstConfirm, resolved.UpdatedAt);

        // Second confirmation is rejected.
        var duplicate = Assert.Throws<DomainException>(() => resolved.ConfirmResolution(DomainFixtures.ReporterId, DomainFixtures.Now.AddHours(2)));
        Assert.Contains("already been confirmed", duplicate.Message);
        Assert.Equal(firstConfirm, resolved.ResolutionConfirmedAt);

        // Not resolved yet.
        var inProgress = DomainFixtures.IssueInStatus(IssueStatus.InProgress);
        Assert.Contains("Only resolved issues", Assert.Throws<DomainException>(() => inProgress.ConfirmResolution(DomainFixtures.ReporterId, DomainFixtures.Now)).Message);
        var rejected = DomainFixtures.IssueInStatus(IssueStatus.Rejected);
        Assert.Contains("Only resolved issues", Assert.Throws<DomainException>(() => rejected.ConfirmResolution(DomainFixtures.ReporterId, DomainFixtures.Now)).Message);

        // Non-UTC timestamp.
        Assert.Contains("UTC", Assert.Throws<DomainException>(() => DomainFixtures.IssueInStatus(IssueStatus.Resolved).ConfirmResolution(DomainFixtures.ReporterId, DateTime.SpecifyKind(DomainFixtures.Now, DateTimeKind.Local))).Message);
    }

    [Fact]
    public void AddImage_only_accepts_images_created_for_the_same_issue()
    {
        var issue = DomainFixtures.NewIssue();
        var image = IssueImage.Create(issue.Id, "stored-name.png", "../../evidence.png", "image/png", 2048, DomainFixtures.ReporterId, DomainFixtures.Now);

        issue.AddImage(image);
        var stored = Assert.Single(issue.Images);
        Assert.Equal(image.Id, stored.Id);
        Assert.Equal("evidence.png", stored.OriginalFileName);

        var foreign = IssueImage.Create(Guid.NewGuid(), "other.png", "other.png", "image/png", 10, DomainFixtures.ReporterId, DomainFixtures.Now);
        var exception = Assert.Throws<DomainException>(() => issue.AddImage(foreign));
        Assert.Contains("does not belong", exception.Message);
        Assert.Single(issue.Images);
        Assert.Throws<ArgumentNullException>(() => issue.AddImage(null!));
    }

    [Fact]
    public void Every_mutation_increments_the_optimistic_concurrency_version()
    {
        var issue = DomainFixtures.NewIssue();
        Assert.Equal(0, issue.Version);

        issue.UpdateDetails("A corrected title", "A corrected description for the pothole report that is long enough.", DomainFixtures.CategoryId, IssuePriority.High, DomainFixtures.Now.AddMinutes(1));
        Assert.Equal(1, issue.Version);

        issue.ChangeStatus(IssueStatus.UnderReview, DomainFixtures.ManagerId, null, DomainFixtures.Now.AddMinutes(2));
        Assert.Equal(2, issue.Version);

        issue.ChangeStatus(IssueStatus.Approved, DomainFixtures.ManagerId, null, DomainFixtures.Now.AddMinutes(3));
        Assert.Equal(3, issue.Version);

        issue.Assign(DomainFixtures.DepartmentId, DomainFixtures.StaffId, DomainFixtures.ManagerId, null, DomainFixtures.Now.AddMinutes(4));
        Assert.Equal(4, issue.Version);

        // Reassigning while already assigned is also a mutation.
        issue.Assign(DomainFixtures.DepartmentId, DomainFixtures.SecondStaffId, DomainFixtures.ManagerId, null, DomainFixtures.Now.AddMinutes(5));
        Assert.Equal(5, issue.Version);

        issue.ChangeStatus(IssueStatus.InProgress, DomainFixtures.SecondStaffId, null, DomainFixtures.Now.AddMinutes(6));
        Assert.Equal(6, issue.Version);

        issue.ChangeStatus(IssueStatus.Resolved, DomainFixtures.SecondStaffId, null, DomainFixtures.Now.AddMinutes(7));
        Assert.Equal(7, issue.Version);

        issue.ConfirmResolution(DomainFixtures.ReporterId, DomainFixtures.Now.AddMinutes(8));
        Assert.Equal(8, issue.Version);

        issue.ChangeStatus(IssueStatus.Reopened, DomainFixtures.ReporterId, null, DomainFixtures.Now.AddMinutes(9));
        Assert.Equal(9, issue.Version);
    }
}
