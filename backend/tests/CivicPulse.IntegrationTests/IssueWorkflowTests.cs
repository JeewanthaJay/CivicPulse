using System.Net;
using CivicPulse.Application.Common.Models;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Enums;
using CivicPulse.IntegrationTests.Infrastructure;

namespace CivicPulse.IntegrationTests;

public sealed class IssueWorkflowTests(CivicPulseApiFactory factory) : IClassFixture<CivicPulseApiFactory>
{
    [Fact]
    public async Task Full_lifecycle_from_report_to_resolution_confirmation_with_assignments_reopen_and_history()
    {
        var actors = await WorkflowActors.CreateAsync(factory);
        var client = actors.Client;

        // --- Report ---------------------------------------------------------
        var created = await actors.ReportIssueAsync(
            actors.Citizen,
            "Large pothole on Main Street near the market",
            "There is a very large pothole in front of the central market causing vehicles to swerve dangerously every morning.",
            priority: "High");
        var issueId = created.Issue.Id;

        Assert.Equal(IssueStatus.Submitted, created.Issue.Status);
        Assert.StartsWith($"CP-{DateTime.UtcNow.Year}-", created.Issue.ReferenceNumber);
        Assert.Equal(actors.Citizen.User.Id, created.Issue.ReporterId);
        Assert.True(created.Issue.Permissions.IsReporter);
        Assert.True(created.Issue.Permissions.CanEdit);
        Assert.True(created.Issue.Permissions.CanComment);
        Assert.True(created.Issue.Permissions.CanUploadImages);
        Assert.False(created.Issue.Permissions.CanChangeStatus);
        Assert.False(created.Issue.Permissions.CanAssign);
        Assert.Empty(created.Issue.AllowedTransitions);
        Assert.DoesNotContain(created.PossibleDuplicates, candidate => candidate.IssueId == issueId);
        Assert.Equal(IssuePriority.High, created.Issue.Priority);
        Assert.Empty(created.Issue.Images);

        // Triage notifications reach managers and admins, not staff.
        var managerNotifications = await (await client.GetAsync("/api/v1/notifications", actors.Manager.AccessToken)).ExpectAsync<NotificationPageDto>(HttpStatusCode.OK);
        Assert.Contains(managerNotifications.Items, notification => notification.IssueId == issueId && notification.Type == NotificationType.IssueSubmitted);
        var staffNotifications = await (await client.GetAsync("/api/v1/notifications", actors.Staff.AccessToken)).ExpectAsync<NotificationPageDto>(HttpStatusCode.OK);
        Assert.DoesNotContain(staffNotifications.Items, notification => notification.IssueId == issueId);

        // --- Visibility rules ----------------------------------------------
        await (await client.GetAsync($"/api/v1/issues/{issueId}", actors.OtherCitizen.AccessToken)).ExpectProblemAsync(HttpStatusCode.Forbidden);
        await (await client.GetAsync($"/api/v1/issues/{issueId}", actors.Staff.AccessToken)).ExpectProblemAsync(HttpStatusCode.Forbidden);
        await (await client.GetAsync($"/api/v1/issues/{issueId}", actors.Manager.AccessToken)).ExpectAsync<IssueDetailDto>(HttpStatusCode.OK);
        await (await client.GetAsync($"/api/v1/issues/{issueId}", actors.OtherManager.AccessToken)).ExpectAsync<IssueDetailDto>(HttpStatusCode.OK);

        // --- Reporter edits while Submitted ---------------------------------
        var updated = await client.PutJsonAsync($"/api/v1/issues/{issueId}", new
        {
            title = "Large pothole on Main Street beside the central market",
            description = "There is a very large and deep pothole on Main Street in front of the central market entrance, forcing vehicles to swerve every morning.",
            categoryId = actors.CategoryId,
            priority = "Critical"
        }, actors.Citizen.AccessToken);
        var updatedIssue = await updated.ExpectAsync<IssueDetailDto>(HttpStatusCode.OK);
        Assert.Equal(IssuePriority.Critical, updatedIssue.Priority);
        Assert.Contains("beside the central market", updatedIssue.Title);

        var otherCitizenEdit = await client.PutJsonAsync($"/api/v1/issues/{issueId}", new
        {
            title = "Hijacked report title",
            description = "This attempt should be rejected because the caller is not the reporter of this issue.",
            categoryId = actors.CategoryId,
            priority = "Low"
        }, actors.OtherCitizen.AccessToken);
        await otherCitizenEdit.ExpectProblemAsync(HttpStatusCode.Forbidden);

        // --- Invalid transitions and role restrictions ---------------------
        // Citizen cannot move Submitted -> UnderReview even though the transition exists in the workflow table.
        await (await client.PostJsonAsync($"/api/v1/issues/{issueId}/status", new { newStatus = "UnderReview" }, actors.Citizen.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.Forbidden);
        // A transition that does not exist in the workflow table is a 409 conflict.
        await (await client.PostJsonAsync($"/api/v1/issues/{issueId}/status", new { newStatus = "Resolved" }, actors.Manager.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.Conflict, "Invalid status transition");
        // Staff cannot triage an unassigned issue.
        await (await client.PostJsonAsync($"/api/v1/issues/{issueId}/status", new { newStatus = "UnderReview" }, actors.Staff.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.Forbidden);

        // --- Triage: Submitted -> UnderReview -> Approved -------------------
        var underReview = await actors.ChangeStatusAsync(issueId, "UnderReview", actors.Manager, "Inspecting the report");
        Assert.Equal(IssueStatus.UnderReview, underReview.Status);
        Assert.Contains(IssueStatus.Approved, underReview.AllowedTransitions);
        Assert.Contains(IssueStatus.Rejected, underReview.AllowedTransitions);

        // The reporter can no longer edit once staff started processing.
        var lateEdit = await client.PutJsonAsync($"/api/v1/issues/{issueId}", new
        {
            title = "Too late to edit this report",
            description = "Reports under review must not be editable by citizens any more.",
            categoryId = actors.CategoryId,
            priority = "Low"
        }, actors.Citizen.AccessToken);
        await lateEdit.ExpectProblemAsync(HttpStatusCode.Forbidden);

        // Staff still cannot act before assignment.
        await (await client.PostJsonAsync($"/api/v1/issues/{issueId}/status", new { newStatus = "Approved" }, actors.Staff.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.Forbidden);

        var approved = await actors.ChangeStatusAsync(issueId, "Approved", actors.Manager, "Approved for repair");
        Assert.Equal(IssueStatus.Approved, approved.Status);

        // Approved -> Assigned must go through the assignment workflow.
        await (await client.PostJsonAsync($"/api/v1/issues/{issueId}/status", new { newStatus = "Assigned" }, actors.Manager.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.BadRequest, "assignment workflow");

        // --- Assignment -----------------------------------------------------
        // Staff and citizens cannot create assignments.
        await (await client.PostJsonAsync("/api/v1/assignments", new { issueId, departmentId = actors.DepartmentId, assignedToId = actors.Staff.User.Id }, actors.Staff.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.Forbidden);
        await (await client.PostJsonAsync("/api/v1/assignments", new { issueId, departmentId = actors.DepartmentId, assignedToId = actors.Staff.User.Id }, actors.Citizen.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.Forbidden);

        // Managers may only assign within their own department.
        await (await client.PostJsonAsync("/api/v1/assignments", new { issueId, departmentId = actors.OtherDepartmentId, assignedToId = actors.OtherDeptStaff.User.Id }, actors.Manager.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.Forbidden);

        // The assignee must belong to the chosen department and actually hold the Staff role.
        await (await client.PostJsonAsync("/api/v1/assignments", new { issueId, departmentId = actors.DepartmentId, assignedToId = actors.OtherDeptStaff.User.Id }, actors.Manager.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.BadRequest, "belong to the chosen department");
        await (await client.PostJsonAsync("/api/v1/assignments", new { issueId, departmentId = actors.DepartmentId, assignedToId = actors.Citizen.User.Id }, actors.Manager.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.BadRequest);
        await (await client.PostJsonAsync("/api/v1/assignments", new { issueId, departmentId = Guid.NewGuid(), assignedToId = actors.Staff.User.Id }, actors.Manager.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.BadRequest, "department does not exist");

        var assignment = await actors.AssignAsync(created.Issue);
        Assert.True(assignment.IsActive);
        Assert.Equal(issueId, assignment.IssueId);
        Assert.Equal(actors.Staff.User.Id, assignment.AssignedToId);
        Assert.Equal("Sam Staff", assignment.AssignedToName);
        Assert.Equal("Maya Manager", assignment.AssignedByName);
        Assert.Equal(actors.DepartmentId, assignment.DepartmentId);
        Assert.Null(assignment.EndedAt);

        var assignedIssue = await client.GetIssueAsync(actors.Staff.AccessToken, issueId);
        Assert.Equal(IssueStatus.Assigned, assignedIssue.Status);
        Assert.Equal(actors.DepartmentId, assignedIssue.DepartmentId);
        Assert.Equal(actors.Staff.User.Id, assignedIssue.AssignedToId);
        Assert.Equal([IssueStatus.InProgress], assignedIssue.AllowedTransitions);
        Assert.True(assignedIssue.Permissions.IsAssignedStaff);
        Assert.False(assignedIssue.Permissions.CanAssign);
        Assert.False(assignedIssue.Permissions.CanEdit);

        var secondStaffView = await client.GetAsync($"/api/v1/issues/{issueId}", actors.SecondStaff.AccessToken);
        await secondStaffView.ExpectProblemAsync(HttpStatusCode.Forbidden);

        // The issue now belongs to the manager's department, so a manager from another department loses access.
        await (await client.GetAsync($"/api/v1/issues/{issueId}", actors.OtherManager.AccessToken)).ExpectProblemAsync(HttpStatusCode.Forbidden);

        // Assignee and reporter were notified about the assignment.
        var staffAfterAssign = await (await client.GetAsync("/api/v1/notifications", actors.Staff.AccessToken)).ExpectAsync<NotificationPageDto>(HttpStatusCode.OK);
        Assert.Contains(staffAfterAssign.Items, notification => notification.IssueId == issueId && notification.Type == NotificationType.IssueAssigned);
        var citizenAfterAssign = await (await client.GetAsync("/api/v1/notifications", actors.Citizen.AccessToken)).ExpectAsync<NotificationPageDto>(HttpStatusCode.OK);
        Assert.Contains(citizenAfterAssign.Items, notification => notification.IssueId == issueId && notification.Type == NotificationType.IssueAssigned);

        // --- Staff executes the work: Assigned -> InProgress -> Resolved -----
        await (await client.PostJsonAsync($"/api/v1/issues/{issueId}/status", new { newStatus = "Resolved" }, actors.Staff.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.Conflict);

        var inProgress = await actors.ChangeStatusAsync(issueId, "InProgress", actors.Staff, "Crew dispatched with asphalt");
        Assert.Equal(IssueStatus.InProgress, inProgress.Status);
        Assert.Equal([IssueStatus.Resolved], inProgress.AllowedTransitions);

        // Managers cannot skip the staff progress steps either... only valid transitions are allowed, so InProgress -> Reopened is rejected.
        await (await client.PostJsonAsync($"/api/v1/issues/{issueId}/status", new { newStatus = "Reopened" }, actors.Manager.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.Conflict);

        var resolved = await actors.ChangeStatusAsync(issueId, "Resolved", actors.Staff, "Pothole patched and compacted");
        Assert.Equal(IssueStatus.Resolved, resolved.Status);
        Assert.NotNull(resolved.ResolvedAt);
        Assert.Null(resolved.ResolutionConfirmedAt);
        // Permissions are computed for the caller: the staff member cannot confirm or reopen.
        Assert.False(resolved.Permissions.CanConfirmResolution);
        Assert.False(resolved.Permissions.CanReopen);
        var citizenResolvedView = await client.GetIssueAsync(actors.Citizen.AccessToken, issueId);
        Assert.True(citizenResolvedView.Permissions.CanConfirmResolution);
        Assert.True(citizenResolvedView.Permissions.CanReopen);

        var citizenResolvedNotifications = await (await client.GetAsync("/api/v1/notifications", actors.Citizen.AccessToken)).ExpectAsync<NotificationPageDto>(HttpStatusCode.OK);
        Assert.Contains(citizenResolvedNotifications.Items, notification => notification.IssueId == issueId && notification.Type == NotificationType.IssueResolved);

        // Staff cannot reopen or confirm.
        await (await client.PostJsonAsync($"/api/v1/issues/{issueId}/status", new { newStatus = "Reopened" }, actors.Staff.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.Forbidden);
        await (await client.PostJsonAsync($"/api/v1/issues/{issueId}/confirm-resolution", null, actors.Staff.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.Forbidden);

        // --- Citizen reopens the issue --------------------------------------
        var reopened = await actors.ChangeStatusAsync(issueId, "Reopened", actors.Citizen, "The patch has already sunk again");
        Assert.Equal(IssueStatus.Reopened, reopened.Status);
        Assert.Null(reopened.ResolvedAt);
        Assert.Null(reopened.ResolutionConfirmedAt);
        // The reporting citizen cannot move the issue any further; the manager may re-triage or re-assign it.
        Assert.Empty(reopened.AllowedTransitions);
        Assert.False(reopened.Permissions.CanReopen);
        var reopenedManagerView = await client.GetIssueAsync(actors.Manager.AccessToken, issueId);
        Assert.Equal([IssueStatus.UnderReview, IssueStatus.Assigned], reopenedManagerView.AllowedTransitions);

        // Other citizens cannot reopen someone else's issue.
        await (await client.PostJsonAsync($"/api/v1/issues/{issueId}/status", new { newStatus = "UnderReview" }, actors.OtherCitizen.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.Forbidden);

        // --- Manager re-approves and reassigns ------------------------------
        var secondReview = await actors.ChangeStatusAsync(issueId, "UnderReview", actors.Manager, "Re-evaluating the reopened issue");
        Assert.Equal(IssueStatus.UnderReview, secondReview.Status);
        var secondApproval = await actors.ChangeStatusAsync(issueId, "Approved", actors.Manager, "Second repair approved");
        Assert.Equal(IssueStatus.Approved, secondApproval.Status);

        var secondAssignmentResponse = await client.PostJsonAsync("/api/v1/assignments", new
        {
            issueId,
            departmentId = actors.DepartmentId,
            assignedToId = actors.SecondStaff.User.Id,
            remarks = "Reassigning to a different crew"
        }, actors.Manager.AccessToken);
        var secondAssignment = await secondAssignmentResponse.ExpectAsync<AssignmentDto>(HttpStatusCode.Created);
        Assert.NotEqual(assignment.Id, secondAssignment.Id);
        Assert.Equal(actors.SecondStaff.User.Id, secondAssignment.AssignedToId);

        // History of assignments keeps the closed record; only the new one is active.
        var assignments = await (await client.GetAsync($"/api/v1/assignments?issueId={issueId}&pageSize=50", actors.Manager.AccessToken))
            .ExpectAsync<PagedResult<AssignmentDto>>(HttpStatusCode.OK);
        Assert.Equal(2, assignments.TotalCount);
        Assert.Single(assignments.Items, item => item.IsActive && item.Id == secondAssignment.Id);
        var closed = Assert.Single(assignments.Items, item => item.Id == assignment.Id);
        Assert.False(closed.IsActive);
        Assert.NotNull(closed.EndedAt);

        // The previous assignee lost access; the new assignee and staff dashboard reflect the change.
        await (await client.GetAsync($"/api/v1/issues/{issueId}", actors.Staff.AccessToken)).ExpectProblemAsync(HttpStatusCode.Forbidden);

        var oldStaffNotifications = await (await client.GetAsync("/api/v1/notifications", actors.Staff.AccessToken)).ExpectAsync<NotificationPageDto>(HttpStatusCode.OK);
        Assert.Contains(oldStaffNotifications.Items, notification => notification.IssueId == issueId && notification.Message.Contains("reassigned", StringComparison.OrdinalIgnoreCase));

        var secondInProgress = await actors.ChangeStatusAsync(issueId, "InProgress", actors.SecondStaff, "Second crew on site");
        Assert.Equal([IssueStatus.Resolved], secondInProgress.AllowedTransitions);
        var secondResolved = await actors.ChangeStatusAsync(issueId, "Resolved", actors.SecondStaff, "Repaired with reinforced base");
        Assert.Equal(IssueStatus.Resolved, secondResolved.Status);

        // --- Confirm resolution ---------------------------------------------
        var confirmedResponse = await client.PostJsonAsync($"/api/v1/issues/{issueId}/confirm-resolution", null, actors.Citizen.AccessToken);
        var confirmed = await confirmedResponse.ExpectAsync<IssueDetailDto>(HttpStatusCode.OK);
        Assert.NotNull(confirmed.ResolutionConfirmedAt);
        Assert.False(confirmed.Permissions.CanConfirmResolution);

        // Confirming twice is rejected by the domain rule.
        await (await client.PostJsonAsync($"/api/v1/issues/{issueId}/confirm-resolution", null, actors.Citizen.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.BadRequest);

        // --- History ---------------------------------------------------------
        var history = await (await client.GetAsync($"/api/v1/issues/{issueId}/history", actors.Citizen.AccessToken))
            .ExpectAsync<List<IssueHistoryDto>>(HttpStatusCode.OK);
        IssueStatus[] expectedSequence =
        [
            IssueStatus.Submitted,
            IssueStatus.UnderReview,
            IssueStatus.Approved,
            IssueStatus.Assigned,
            IssueStatus.InProgress,
            IssueStatus.Resolved,
            IssueStatus.Reopened,
            IssueStatus.UnderReview,
            IssueStatus.Approved,
            IssueStatus.Assigned,
            IssueStatus.InProgress,
            IssueStatus.Resolved
        ];
        Assert.Equal(expectedSequence, history.Select(entry => entry.ToStatus).ToArray());
        Assert.Null(history[0].FromStatus);
        Assert.Equal("Pothole patched and compacted", history[5].Remarks);
        Assert.Equal("Maya Manager", history[1].ChangedByName);
    }

    [Fact]
    public async Task Rejected_issue_is_terminal_and_manager_scope_is_limited_to_own_department_or_unassigned()
    {
        var actors = await WorkflowActors.CreateAsync(factory);
        var client = actors.Client;

        var created = await actors.ReportIssueAsync(
            actors.Citizen,
            "Overflowing garbage bin near the school gate",
            "The public bin beside the school gate has been overflowing for several days and waste is spilling onto the pavement.",
            categoryId: actors.OtherCategoryId,
            latitude: 6.9012,
            longitude: 79.8543,
            address: "School Lane, Colombo 02");

        var rejected = await actors.ChangeStatusAsync(created.Issue.Id, "Rejected", actors.Manager, "Duplicate of an already scheduled collection");
        Assert.Equal(IssueStatus.Rejected, rejected.Status);
        Assert.NotNull(rejected.RejectedAt);
        Assert.Empty(rejected.AllowedTransitions);

        // Rejected is terminal.
        await (await client.PostJsonAsync($"/api/v1/issues/{created.Issue.Id}/status", new { newStatus = "UnderReview" }, actors.Admin.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.Conflict, "Invalid status transition");
        await (await client.PostJsonAsync($"/api/v1/issues/{created.Issue.Id}/status", new { newStatus = "UnderReview" }, actors.Manager.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.Conflict, "Invalid status transition");

        // Rejected issues cannot be edited or assigned.
        var edit = await client.PutJsonAsync($"/api/v1/issues/{created.Issue.Id}", new
        {
            title = "Trying to edit a rejected issue",
            description = "This should fail because rejected issues cannot be edited by the reporter.",
            categoryId = actors.OtherCategoryId,
            priority = "Low"
        }, actors.Citizen.AccessToken);
        await edit.ExpectProblemAsync(HttpStatusCode.Forbidden);
        await (await client.PostJsonAsync("/api/v1/assignments", new { issueId = created.Issue.Id, departmentId = actors.DepartmentId, assignedToId = actors.Staff.User.Id }, actors.Manager.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.Forbidden);

        // A second issue that is claimed by the first manager's department.
        var triageIssue = await actors.ReportIssueAsync(
            actors.Citizen,
            "Broken street light on Lake Road",
            "The street light on Lake Road has been completely dark for a week making the pedestrian crossing unsafe at night.",
            categoryId: actors.OtherCategoryId,
            latitude: 6.9155,
            longitude: 79.8601,
            address: "Lake Road, Colombo 03");
        await actors.ChangeStatusAsync(triageIssue.Issue.Id, "UnderReview", actors.Manager);
        await actors.ChangeStatusAsync(triageIssue.Issue.Id, "Approved", actors.Manager);

        // Other manager can see and triage unassigned issues...
        await (await client.GetAsync($"/api/v1/issues/{triageIssue.Issue.Id}", actors.OtherManager.AccessToken)).ExpectAsync<IssueDetailDto>(HttpStatusCode.OK);

        // ...but cannot assign them to a department other than their own.
        await (await client.PostJsonAsync("/api/v1/assignments", new { issueId = triageIssue.Issue.Id, departmentId = actors.DepartmentId, assignedToId = actors.Staff.User.Id }, actors.OtherManager.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.Forbidden);

        // Once the owning manager assigns it, the other manager loses access and it disappears from their list.
        await actors.AssignAsync(triageIssue.Issue);
        await (await client.GetAsync($"/api/v1/issues/{triageIssue.Issue.Id}", actors.OtherManager.AccessToken)).ExpectProblemAsync(HttpStatusCode.Forbidden);

        var otherManagerList = await (await client.GetAsync("/api/v1/issues?pageSize=100", actors.OtherManager.AccessToken))
            .ExpectAsync<PagedResult<IssueSummaryDto>>(HttpStatusCode.OK);
        Assert.DoesNotContain(otherManagerList.Items, issue => issue.Id == triageIssue.Issue.Id);
        Assert.All(otherManagerList.Items, issue => Assert.True(issue.DepartmentName is null || issue.DepartmentName == actors.OtherDepartmentName));

        var owningManagerList = await (await client.GetAsync("/api/v1/issues?pageSize=100", actors.Manager.AccessToken))
            .ExpectAsync<PagedResult<IssueSummaryDto>>(HttpStatusCode.OK);
        Assert.Contains(owningManagerList.Items, issue => issue.Id == triageIssue.Issue.Id);
        Assert.All(owningManagerList.Items, issue => Assert.True(issue.DepartmentName is null || issue.DepartmentName == actors.DepartmentName));

        // Staff lists are limited to their own assignments.
        var otherStaffList = await (await client.GetAsync("/api/v1/issues?pageSize=100", actors.SecondStaff.AccessToken))
            .ExpectAsync<PagedResult<IssueSummaryDto>>(HttpStatusCode.OK);
        Assert.Empty(otherStaffList.Items);
        var assignedStaffList = await (await client.GetAsync("/api/v1/issues?pageSize=100", actors.Staff.AccessToken))
            .ExpectAsync<PagedResult<IssueSummaryDto>>(HttpStatusCode.OK);
        Assert.Single(assignedStaffList.Items, issue => issue.Id == triageIssue.Issue.Id);
        Assert.All(assignedStaffList.Items, issue => Assert.Equal("Sam Staff", issue.AssignedToName));
    }

    [Fact]
    public async Task Issue_lists_support_scoping_filters_sorting_and_pagination()
    {
        var actors = await WorkflowActors.CreateAsync(factory);
        var client = actors.Client;
        var marker = $"Zebra-{Guid.NewGuid():N}"[..14];

        var first = await actors.ReportIssueAsync(
            actors.Citizen,
            $"{marker} Alpha pothole cluster on Station Road",
            "Several deep potholes have opened up along Station Road near the bus halt and are damaging vehicles daily.",
            categoryId: actors.CategoryId,
            priority: "High",
            latitude: 6.9311,
            longitude: 79.8622,
            address: "Station Road, Colombo 04");
        var second = await actors.ReportIssueAsync(
            actors.Citizen,
            $"{marker} Bravo broken drain cover on Temple Road",
            "The concrete drain cover on Temple Road is cracked and partially missing, creating a serious hazard for pedestrians.",
            categoryId: actors.OtherCategoryId,
            priority: "Low",
            latitude: 6.9322,
            longitude: 79.8633,
            address: "Temple Road, Colombo 04");
        var third = await actors.ReportIssueAsync(
            actors.Citizen,
            $"{marker} Charlie flickering street lamp on Park Avenue",
            "The street lamp on Park Avenue flickers all night and then goes completely dark around midnight.",
            categoryId: actors.CategoryId,
            priority: "Medium",
            latitude: 6.9333,
            longitude: 79.8644,
            address: "Park Avenue, Colombo 04");
        var foreign = await actors.ReportIssueAsync(
            actors.OtherCitizen,
            "Unrelated abandoned vehicle blocking Gully Lane",
            "An abandoned van has been parked on Gully Lane for over a month and is blocking the entire lane for residents.",
            categoryId: actors.CategoryId,
            priority: "High");

        // Citizen scoping: only own reports, regardless of query filters.
        var mine = await (await client.GetAsync("/api/v1/issues?pageSize=100", actors.Citizen.AccessToken))
            .ExpectAsync<PagedResult<IssueSummaryDto>>(HttpStatusCode.OK);
        Assert.All(mine.Items, issue => Assert.Equal("Chathura Citizen", issue.ReporterName));
        Assert.DoesNotContain(mine.Items, issue => issue.Id == foreign.Issue.Id);
        Assert.Contains(mine.Items, issue => issue.Id == first.Issue.Id);

        var mineSearch = await (await client.GetAsync($"/api/v1/issues?search={Uri.EscapeDataString(marker)}&pageSize=100", actors.Citizen.AccessToken))
            .ExpectAsync<PagedResult<IssueSummaryDto>>(HttpStatusCode.OK);
        Assert.Equal(3, mineSearch.TotalCount);

        // Search + category filter + priority filter.
        var categoryFilter = await (await client.GetAsync($"/api/v1/issues?search={Uri.EscapeDataString(marker)}&categoryId={actors.CategoryId}", actors.Citizen.AccessToken))
            .ExpectAsync<PagedResult<IssueSummaryDto>>(HttpStatusCode.OK);
        Assert.Equal(2, categoryFilter.TotalCount);
        Assert.All(categoryFilter.Items, issue => Assert.Equal(actors.CategoryId, issue.CategoryId));

        var priorityFilter = await (await client.GetAsync($"/api/v1/issues?search={Uri.EscapeDataString(marker)}&priority=Low", actors.Citizen.AccessToken))
            .ExpectAsync<PagedResult<IssueSummaryDto>>(HttpStatusCode.OK);
        var low = Assert.Single(priorityFilter.Items);
        Assert.Equal(second.Issue.Id, low.Id);
        Assert.Equal("Temple Road, Colombo 04", low.Address);

        var statusFilter = await (await client.GetAsync($"/api/v1/issues?search={Uri.EscapeDataString(marker)}&status=UnderReview", actors.Citizen.AccessToken))
            .ExpectAsync<PagedResult<IssueSummaryDto>>(HttpStatusCode.OK);
        Assert.Empty(statusFilter.Items);

        // Sorting by title ascending and descending.
        var ascending = await (await client.GetAsync($"/api/v1/issues?search={Uri.EscapeDataString(marker)}&sortBy=title&sortDirection=asc", actors.Citizen.AccessToken))
            .ExpectAsync<PagedResult<IssueSummaryDto>>(HttpStatusCode.OK);
        Assert.Equal([first.Issue.Id, second.Issue.Id, third.Issue.Id], ascending.Items.Select(issue => issue.Id).ToArray());

        var descending = await (await client.GetAsync($"/api/v1/issues?search={Uri.EscapeDataString(marker)}&sortBy=title&sortDirection=desc", actors.Citizen.AccessToken))
            .ExpectAsync<PagedResult<IssueSummaryDto>>(HttpStatusCode.OK);
        Assert.Equal([third.Issue.Id, second.Issue.Id, first.Issue.Id], descending.Items.Select(issue => issue.Id).ToArray());

        // Pagination metadata.
        var page1 = await (await client.GetAsync($"/api/v1/issues?search={Uri.EscapeDataString(marker)}&sortBy=title&sortDirection=asc&page=1&pageSize=2", actors.Citizen.AccessToken))
            .ExpectAsync<PagedResult<IssueSummaryDto>>(HttpStatusCode.OK);
        Assert.Equal(3, page1.TotalCount);
        Assert.Equal(2, page1.TotalPages);
        Assert.Equal(2, page1.Items.Count);
        Assert.True(page1.HasNextPage);
        Assert.False(page1.HasPreviousPage);

        var page2 = await (await client.GetAsync($"/api/v1/issues?search={Uri.EscapeDataString(marker)}&sortBy=title&sortDirection=asc&page=2&pageSize=2", actors.Citizen.AccessToken))
            .ExpectAsync<PagedResult<IssueSummaryDto>>(HttpStatusCode.OK);
        var last = Assert.Single(page2.Items);
        Assert.Equal(third.Issue.Id, last.Id);
        Assert.False(page2.HasNextPage);
        Assert.True(page2.HasPreviousPage);

        // Out-of-range page sizes are normalised instead of failing.
        var normalised = await (await client.GetAsync($"/api/v1/issues?page=0&pageSize=9999&search={Uri.EscapeDataString(marker)}", actors.Citizen.AccessToken))
            .ExpectAsync<PagedResult<IssueSummaryDto>>(HttpStatusCode.OK);
        Assert.Equal(1, normalised.Page);
        Assert.Equal(100, normalised.PageSize);

        // Admin sees every issue, including other citizens' reports.
        var all = await (await client.GetAsync($"/api/v1/issues?pageSize=100", actors.Admin.AccessToken))
            .ExpectAsync<PagedResult<IssueSummaryDto>>(HttpStatusCode.OK);
        Assert.Contains(all.Items, issue => issue.Id == foreign.Issue.Id);
        Assert.Contains(all.Items, issue => issue.Id == first.Issue.Id);

        // Staff asking for someone else's assignments still only sees their own (scope wins over the filter).
        var staffForced = await (await client.GetAsync($"/api/v1/issues?assignedToId={actors.SecondStaff.User.Id}&pageSize=100", actors.Staff.AccessToken))
            .ExpectAsync<PagedResult<IssueSummaryDto>>(HttpStatusCode.OK);
        Assert.DoesNotContain(staffForced.Items, issue => issue.Id == first.Issue.Id);

        await (await client.GetAsync($"/api/v1/issues/{Guid.NewGuid()}", actors.Admin.AccessToken)).ExpectProblemAsync(HttpStatusCode.NotFound);
        await (await client.GetAsync($"/api/v1/issues/{first.Issue.Id}/history", actors.OtherCitizen.AccessToken)).ExpectProblemAsync(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Comments_internal_notes_and_notifications_respect_role_visibility()
    {
        var actors = await WorkflowActors.CreateAsync(factory);
        var client = actors.Client;

        var created = await actors.ReportIssueAsync(
            actors.Citizen,
            "Water leaking from burst pipe on Church Street",
            "Water has been gushing from a burst pipe on Church Street since last night and is flooding the shop entrances.",
            address: "Church Street, Colombo 05");
        var issueId = created.Issue.Id;
        await actors.ChangeStatusAsync(issueId, "UnderReview", actors.Admin);
        await actors.ChangeStatusAsync(issueId, "Approved", actors.Admin);
        await actors.AssignAsync(created.Issue, manager: actors.Admin);

        // Reporter posts a public comment; the assigned staff member is notified.
        var publicComment = await client.PostJsonAsync($"/api/v1/issues/{issueId}/comments", new { body = "Any update on when the crew will arrive?", isInternal = false }, actors.Citizen.AccessToken);
        var publicDto = await publicComment.ExpectAsync<IssueCommentDto>(HttpStatusCode.Created);
        Assert.False(publicDto.IsInternal);
        Assert.Equal("Chathura Citizen", publicDto.AuthorName);
        Assert.Equal("Citizen", publicDto.AuthorRole);

        var staffNotifications = await (await client.GetAsync("/api/v1/notifications", actors.Staff.AccessToken)).ExpectAsync<NotificationPageDto>(HttpStatusCode.OK);
        Assert.Contains(staffNotifications.Items, notification => notification.IssueId == issueId && notification.Type == NotificationType.IssueComment);

        // Staff posts an internal note; the reporter must not see it or be notified about it.
        var internalNote = await client.PostJsonAsync($"/api/v1/issues/{issueId}/comments", new { body = "Internal: bring the trench pump and notify the traffic police.", isInternal = true }, actors.Staff.AccessToken);
        var internalDto = await internalNote.ExpectAsync<IssueCommentDto>(HttpStatusCode.Created);
        Assert.True(internalDto.IsInternal);
        Assert.Equal("Staff", internalDto.AuthorRole);

        // Staff (assignee) replies publicly; the reporter is notified.
        var staffReply = await client.PostJsonAsync($"/api/v1/issues/{issueId}/comments", new { body = "A crew is on the way and should arrive within the hour.", isInternal = false }, actors.Staff.AccessToken);
        await staffReply.ExpectAsync<IssueCommentDto>(HttpStatusCode.Created);

        var citizenNotifications = await (await client.GetAsync("/api/v1/notifications", actors.Citizen.AccessToken)).ExpectAsync<NotificationPageDto>(HttpStatusCode.OK);
        Assert.Contains(citizenNotifications.Items, notification => notification.IssueId == issueId && notification.Type == NotificationType.IssueComment && notification.Message.Contains("crew is on the way", StringComparison.Ordinal));
        Assert.DoesNotContain(citizenNotifications.Items, notification => notification.Message.Contains("trench pump", StringComparison.Ordinal));

        // Visibility: citizen sees 2 public comments, staff and managers see all 3 (including internal).
        var citizenComments = await (await client.GetAsync($"/api/v1/issues/{issueId}/comments", actors.Citizen.AccessToken)).ExpectAsync<List<IssueCommentDto>>(HttpStatusCode.OK);
        Assert.Equal(2, citizenComments.Count);
        Assert.DoesNotContain(citizenComments, comment => comment.IsInternal);
        Assert.Equal(["Any update on when the crew will arrive?", "A crew is on the way and should arrive within the hour."], citizenComments.Select(comment => comment.Body).ToArray());

        var staffComments = await (await client.GetAsync($"/api/v1/issues/{issueId}/comments", actors.Staff.AccessToken)).ExpectAsync<List<IssueCommentDto>>(HttpStatusCode.OK);
        Assert.Equal(3, staffComments.Count);
        Assert.Contains(staffComments, comment => comment.IsInternal);

        var managerComments = await (await client.GetAsync($"/api/v1/issues/{issueId}/comments", actors.Manager.AccessToken)).ExpectAsync<List<IssueCommentDto>>(HttpStatusCode.OK);
        Assert.Equal(3, managerComments.Count);

        // Citizens cannot create internal notes; outsiders cannot comment or read comments at all.
        await (await client.PostJsonAsync($"/api/v1/issues/{issueId}/comments", new { body = "Trying to write an internal note as a citizen.", isInternal = true }, actors.Citizen.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.Forbidden);
        await (await client.PostJsonAsync($"/api/v1/issues/{issueId}/comments", new { body = "Outsider comment attempt on a private issue.", isInternal = false }, actors.OtherCitizen.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.Forbidden);
        await (await client.GetAsync($"/api/v1/issues/{issueId}/comments", actors.OtherCitizen.AccessToken)).ExpectProblemAsync(HttpStatusCode.Forbidden);
        await (await client.PostJsonAsync($"/api/v1/issues/{issueId}/comments", new { body = "   ", isInternal = false }, actors.Citizen.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.BadRequest, "Validation");
        await (await client.PostJsonAsync($"/api/v1/issues/{Guid.NewGuid()}/comments", new { body = "Comment on a missing issue.", isInternal = false }, actors.Citizen.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.NotFound);

        // --- Notification read state ---------------------------------------
        var unreadBefore = await (await client.GetAsync("/api/v1/notifications?unreadOnly=true", actors.Staff.AccessToken)).ExpectAsync<NotificationPageDto>(HttpStatusCode.OK);
        Assert.NotEmpty(unreadBefore.Items);
        Assert.True(unreadBefore.UnreadCount >= unreadBefore.Items.Count);
        var targetNotification = unreadBefore.Items[0];

        // Another user cannot mark someone else's notification (404, not 403, to avoid leaking ids).
        await (await client.PutJsonAsync($"/api/v1/notifications/{targetNotification.Id}/read", null, actors.Citizen.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.NotFound);

        var marked = await (await client.PutJsonAsync($"/api/v1/notifications/{targetNotification.Id}/read", null, actors.Staff.AccessToken)).ExpectAsync<NotificationDto>(HttpStatusCode.OK);
        Assert.True(marked.IsRead);
        Assert.NotNull(marked.ReadAt);

        var unreadAfterSingle = await (await client.GetAsync("/api/v1/notifications?unreadOnly=true", actors.Staff.AccessToken)).ExpectAsync<NotificationPageDto>(HttpStatusCode.OK);
        Assert.Equal(unreadBefore.UnreadCount - 1, unreadAfterSingle.UnreadCount);
        Assert.DoesNotContain(unreadAfterSingle.Items, notification => notification.Id == targetNotification.Id);

        var markAll = await (await client.PutJsonAsync("/api/v1/notifications/read-all", null, actors.Staff.AccessToken)).ExpectJsonAsync(HttpStatusCode.OK);
        Assert.True(markAll.GetProperty("updated").GetInt32() >= 0);

        var unreadFinal = await (await client.GetAsync("/api/v1/notifications?unreadOnly=true", actors.Staff.AccessToken)).ExpectAsync<NotificationPageDto>(HttpStatusCode.OK);
        Assert.Equal(0, unreadFinal.UnreadCount);
        Assert.Empty(unreadFinal.Items);

        // Marking a missing notification returns 404.
        await (await client.PutJsonAsync($"/api/v1/notifications/{Guid.NewGuid()}/read", null, actors.Staff.AccessToken)).ExpectProblemAsync(HttpStatusCode.NotFound);
    }
}
