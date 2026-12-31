using System.Net;
using CivicPulse.Application.Common.Models;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Enums;
using CivicPulse.IntegrationTests.Infrastructure;

namespace CivicPulse.IntegrationTests;

public sealed class AssignmentTests(CivicPulseApiFactory factory) : IClassFixture<CivicPulseApiFactory>
{
    private static string Suffix() => Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    private static async Task<PagedResult<AssignmentDto>> GetAssignmentsAsync(HttpClient client, string token, string query = "")
    {
        var response = await client.GetAsync($"/api/v1/assignments?pageSize=100{query}", token);
        return await response.ExpectAsync<PagedResult<AssignmentDto>>(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Assignment_list_scoping_filters_and_pagination_follow_role_and_department_rules()
    {
        var actors = await WorkflowActors.CreateAsync(factory);
        var client = actors.Client;

        // One approved issue in the manager's department and one approved issue assigned by the admin to the other department.
        var ownIssue = await actors.CreateApprovedIssueAsync(
            "Tree branch hanging over the school crossing",
            "A heavy tree branch is hanging low over the school crossing and children have to duck underneath it every morning.");
        var ownAssignment = await actors.AssignAsync(ownIssue);

        var otherIssue = await actors.CreateApprovedIssueAsync(
            "Damaged fence around the neighbourhood park",
            "Several panels of the fence around the neighbourhood park are broken and the sharp edges are dangerous for children.");
        var adminAssign = await client.PostJsonAsync("/api/v1/assignments", new
        {
            issueId = otherIssue.Id,
            departmentId = actors.OtherDepartmentId,
            assignedToId = actors.OtherDeptStaff.User.Id,
            remarks = "Admin routed this to the other department"
        }, actors.Admin.AccessToken);
        var otherAssignment = await adminAssign.ExpectAsync<AssignmentDto>(HttpStatusCode.Created);
        Assert.Equal(actors.OtherDepartmentId, otherAssignment.DepartmentId);
        Assert.Equal("System Administrator", otherAssignment.AssignedByName);

        // A second approved issue which the manager reassigns from Sam to Sara, producing a closed + an active record.
        var reassignedIssue = await actors.CreateApprovedIssueAsync(
            "Broken kerb stone outside the clinic",
            "A broken kerb stone outside the clinic entrance is a trip hazard for elderly patients arriving for appointments.");
        var firstRecord = await actors.AssignAsync(reassignedIssue);
        var update = await client.PutJsonAsync($"/api/v1/assignments/{firstRecord.Id}", new
        {
            departmentId = actors.DepartmentId,
            assignedToId = actors.SecondStaff.User.Id,
            remarks = "Sara has the right equipment for this job"
        }, actors.Manager.AccessToken);
        var activeRecord = await update.ExpectAsync<AssignmentDto>(HttpStatusCode.OK);
        Assert.NotEqual(firstRecord.Id, activeRecord.Id);

        // --- Admin sees everything across departments and can filter --------------------
        var all = await GetAssignmentsAsync(client, actors.Admin.AccessToken);
        Assert.Equal(4, all.TotalCount);
        Assert.Contains(all.Items, item => item.Id == ownAssignment.Id && item.DepartmentId == actors.DepartmentId);
        Assert.Contains(all.Items, item => item.Id == otherAssignment.Id && item.DepartmentId == actors.OtherDepartmentId);
        Assert.Contains(all.Items, item => item.Id == firstRecord.Id && !item.IsActive);
        Assert.Contains(all.Items, item => item.Id == activeRecord.Id && item.IsActive);

        var byIssue = await GetAssignmentsAsync(client, actors.Admin.AccessToken, $"&issueId={reassignedIssue.Id}");
        Assert.Equal(2, byIssue.TotalCount);
        // Active records sort before closed ones.
        Assert.Equal(activeRecord.Id, byIssue.Items[0].Id);
        Assert.Equal(firstRecord.Id, byIssue.Items[1].Id);

        var byDepartment = await GetAssignmentsAsync(client, actors.Admin.AccessToken, $"&departmentId={actors.OtherDepartmentId}");
        var onlyOther = Assert.Single(byDepartment.Items);
        Assert.Equal(otherAssignment.Id, onlyOther.Id);

        var activeOnly = await GetAssignmentsAsync(client, actors.Admin.AccessToken, "&activeOnly=true");
        Assert.Equal(3, activeOnly.TotalCount);
        Assert.All(activeOnly.Items, item => Assert.True(item.IsActive));
        var closedOnly = await GetAssignmentsAsync(client, actors.Admin.AccessToken, "&activeOnly=false");
        var closed = Assert.Single(closedOnly.Items);
        Assert.Equal(firstRecord.Id, closed.Id);

        var byAssignee = await GetAssignmentsAsync(client, actors.Admin.AccessToken, $"&assignedToId={actors.SecondStaff.User.Id}");
        Assert.Equal(activeRecord.Id, Assert.Single(byAssignee.Items).Id);
        Assert.All(byAssignee.Items, item => Assert.Equal(actors.SecondStaff.User.Id, item.AssignedToId));
        var samHistory = await GetAssignmentsAsync(client, actors.Admin.AccessToken, $"&assignedToId={actors.Staff.User.Id}");
        Assert.Equal(2, samHistory.TotalCount);
        Assert.Contains(samHistory.Items, item => item.Id == ownAssignment.Id);
        Assert.Contains(samHistory.Items, item => item.Id == firstRecord.Id && !item.IsActive);

        // Pagination envelope.
        var firstPage = await (await client.GetAsync("/api/v1/assignments?page=1&pageSize=2", actors.Admin.AccessToken))
            .ExpectAsync<PagedResult<AssignmentDto>>(HttpStatusCode.OK);
        Assert.Equal(4, firstPage.TotalCount);
        Assert.Equal(2, firstPage.TotalPages);
        Assert.Equal(2, firstPage.Items.Count);
        Assert.True(firstPage.HasNextPage);
        Assert.False(firstPage.HasPreviousPage);
        var secondPage = await (await client.GetAsync("/api/v1/assignments?page=2&pageSize=2", actors.Admin.AccessToken))
            .ExpectAsync<PagedResult<AssignmentDto>>(HttpStatusCode.OK);
        Assert.Equal(2, secondPage.Items.Count);
        Assert.False(secondPage.HasNextPage);
        Assert.True(secondPage.HasPreviousPage);
        var seen = firstPage.Items.Concat(secondPage.Items).Select(item => item.Id).ToHashSet();
        Assert.Equal(4, seen.Count);
        Assert.Equal(all.Items.Select(item => item.Id), firstPage.Items.Concat(secondPage.Items).Select(item => item.Id));

        // --- Manager sees only assignments belonging to their own department -------------
        var managerAll = await GetAssignmentsAsync(client, actors.Manager.AccessToken);
        Assert.Equal(3, managerAll.TotalCount);
        Assert.All(managerAll.Items, item => Assert.Equal(actors.DepartmentId, item.DepartmentId));
        Assert.DoesNotContain(managerAll.Items, item => item.Id == otherAssignment.Id);
        // Asking for another department returns nothing rather than leaking it.
        var managerOtherDepartment = await GetAssignmentsAsync(client, actors.Manager.AccessToken, $"&departmentId={actors.OtherDepartmentId}");
        Assert.Equal(0, managerOtherDepartment.TotalCount);
        Assert.Empty(managerOtherDepartment.Items);

        var otherManagerAll = await GetAssignmentsAsync(client, actors.OtherManager.AccessToken);
        var otherManagerItem = Assert.Single(otherManagerAll.Items);
        Assert.Equal(otherAssignment.Id, otherManagerItem.Id);

        // --- Staff see only assignments addressed to them (including closed history) ------
        var samAssignments = await GetAssignmentsAsync(client, actors.Staff.AccessToken);
        Assert.Equal(2, samAssignments.TotalCount);
        Assert.All(samAssignments.Items, item => Assert.Equal(actors.Staff.User.Id, item.AssignedToId));
        Assert.Contains(samAssignments.Items, item => item.Id == ownAssignment.Id && item.IsActive);
        Assert.Contains(samAssignments.Items, item => item.Id == firstRecord.Id && !item.IsActive);

        // The assignedToId filter is ignored for staff and cannot widen their scope.
        var samSpoofedFilter = await GetAssignmentsAsync(client, actors.Staff.AccessToken, $"&assignedToId={actors.SecondStaff.User.Id}");
        Assert.Equal(2, samSpoofedFilter.TotalCount);
        Assert.All(samSpoofedFilter.Items, item => Assert.Equal(actors.Staff.User.Id, item.AssignedToId));

        var saraAssignments = await GetAssignmentsAsync(client, actors.SecondStaff.AccessToken);
        var saraItem = Assert.Single(saraAssignments.Items);
        Assert.Equal(activeRecord.Id, saraItem.Id);

        // A staff member in the other department has one assignment too.
        var otherStaffAssignments = await GetAssignmentsAsync(client, actors.OtherDeptStaff.AccessToken);
        Assert.Equal(otherAssignment.Id, Assert.Single(otherStaffAssignments.Items).Id);

        // --- Citizens can never list assignments -------------------------------------------
        await (await client.GetAsync("/api/v1/assignments", actors.Citizen.AccessToken)).ExpectProblemAsync(HttpStatusCode.Forbidden);
        await (await client.GetAsync("/api/v1/assignments")).ExpectProblemAsync(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Staff_candidates_endpoint_respects_department_scope_role_and_active_workload()
    {
        using var client = factory.CreateApiClient();
        var admin = await client.LoginAdminAsync();
        var suffix = Suffix();
        var department = await client.CreateDepartmentAsync(admin.AccessToken, $"Candidate Unit {suffix}", $"CND{suffix}");
        var otherDepartment = await client.CreateDepartmentAsync(admin.AccessToken, $"Candidate Other {suffix}", $"CNO{suffix}");

        var managerEmail = TestApi.UniqueEmail("candmanager");
        var staffEmail = TestApi.UniqueEmail("candstaff");
        var secondStaffEmail = TestApi.UniqueEmail("candstaff2");
        var inactiveStaffEmail = TestApi.UniqueEmail("candinactive");
        var otherStaffEmail = TestApi.UniqueEmail("candother");
        var managerUser = await client.CreateUserAsync(admin.AccessToken, managerEmail, "DepartmentManager", department.Id);
        var staffUser = await client.CreateUserAsync(admin.AccessToken, staffEmail, "Staff", department.Id, firstName: "Adam", lastName: "Alpha");
        await client.CreateUserAsync(admin.AccessToken, secondStaffEmail, "Staff", department.Id, firstName: "Bala", lastName: "Beta");
        var inactiveUser = await client.CreateUserAsync(admin.AccessToken, inactiveStaffEmail, "Staff", department.Id, firstName: "Cora", lastName: "Closed");
        var otherStaffUser = await client.CreateUserAsync(admin.AccessToken, otherStaffEmail, "Staff", otherDepartment.Id, firstName: "Dora", lastName: "Delta");
        // A manager from the other department must never be offered as an assignee.
        await client.CreateUserAsync(admin.AccessToken, TestApi.UniqueEmail("candothermanager"), "DepartmentManager", department.Id);

        // Deactivate one staff member (and rotate their security stamp by updating via admin).
        var deactivate = await client.PutJsonAsync($"/api/v1/admin/users/{inactiveUser.Id}", new
        {
            firstName = "Cora",
            lastName = "Closed",
            role = "Staff",
            departmentId = department.Id,
            isActive = false,
            phoneNumber = (string?)null
        }, admin.AccessToken);
        await deactivate.ExpectAsync<AdminUserDto>(HttpStatusCode.OK);

        var manager = await client.LoginAsync(managerEmail);
        var staff = await client.LoginAsync(staffEmail);
        var citizen = await client.RegisterAsync(TestApi.UniqueEmail("candcitizen"));
        var categories = await client.GetCategoriesAsync(admin.AccessToken);
        var category = categories[0];

        // Give Adam two active issues (one Assigned, one InProgress) and one resolved issue behind his name.
        async Task<IssueDetailDto> ApprovedIssueAsync(string title, string description)
        {
            var create = await client.PostJsonAsync("/api/v1/issues", new
            {
                title,
                description,
                categoryId = category.Id,
                priority = "Medium",
                latitude = 6.9331,
                longitude = 79.8661,
                address = "Candidate Lane, Colombo"
            }, citizen.AccessToken);
            var issue = (await create.ExpectAsync<CreateIssueResult>(HttpStatusCode.Created)).Issue;
            await client.PostJsonAsync($"/api/v1/issues/{issue.Id}/status", new { newStatus = "UnderReview" }, manager.AccessToken);
            var approve = await client.PostJsonAsync($"/api/v1/issues/{issue.Id}/status", new { newStatus = "Approved" }, manager.AccessToken);
            return await approve.ExpectAsync<IssueDetailDto>(HttpStatusCode.OK);
        }

        var assignedIssue = await ApprovedIssueAsync(
            "Cracked pavement outside the candidate office",
            "The pavement outside the candidate office has cracked and lifted, creating a tripping hazard for pedestrians.");
        var resolvedIssue = await ApprovedIssueAsync(
            "Graffiti on the candidate office sign",
            "Spray paint has been sprayed across the sign outside the candidate office and it needs to be cleaned off.");
        foreach (var issue in new[] { assignedIssue, resolvedIssue })
        {
            var assign = await client.PostJsonAsync("/api/v1/assignments", new { issueId = issue.Id, departmentId = department.Id, assignedToId = staffUser.Id }, manager.AccessToken);
            await assign.ExpectAsync<AssignmentDto>(HttpStatusCode.Created);
        }

        await client.PostJsonAsync($"/api/v1/issues/{assignedIssue.Id}/status", new { newStatus = "InProgress" }, staff.AccessToken);
        await client.PostJsonAsync($"/api/v1/issues/{resolvedIssue.Id}/status", new { newStatus = "InProgress" }, staff.AccessToken);
        await client.PostJsonAsync($"/api/v1/issues/{resolvedIssue.Id}/status", new { newStatus = "Resolved" }, staff.AccessToken);
        // A third issue lives in the other department only.
        var otherIssue = await ApprovedIssueAsync(
            "Loose signboard on the other department building",
            "A loose signboard on the other department building is swinging in the wind and could fall onto the pavement below.");
        var otherAssign = await client.PostJsonAsync("/api/v1/assignments", new { issueId = otherIssue.Id, departmentId = otherDepartment.Id, assignedToId = otherStaffUser.Id }, admin.AccessToken);
        await otherAssign.ExpectAsync<AssignmentDto>(HttpStatusCode.Created);

        // --- Manager scope: active staff of own department only ---------------------------
        var managerCandidates = await (await client.GetAsync("/api/v1/assignments/staff", manager.AccessToken))
            .ExpectAsync<List<AssignmentCandidateDto>>(HttpStatusCode.OK);
        Assert.Equal(3, managerCandidates.Count);
        Assert.DoesNotContain(managerCandidates, candidate => candidate.Id == otherStaffUser.Id);
        Assert.DoesNotContain(managerCandidates, candidate => candidate.Id == managerUser.Id);
        Assert.Equal(managerCandidates.OrderBy(candidate => candidate.FullName, StringComparer.Ordinal).Select(candidate => candidate.FullName), managerCandidates.Select(candidate => candidate.FullName));

        var adam = Assert.Single(managerCandidates, candidate => candidate.Id == staffUser.Id);
        Assert.Equal("Adam Alpha", adam.FullName);
        Assert.Equal(staffEmail, adam.Email);
        Assert.Equal(department.Id, adam.DepartmentId);
        Assert.Equal(department.Name, adam.DepartmentName);
        Assert.True(adam.IsActive);
        Assert.Equal(1, adam.ActiveAssignments);

        var bala = Assert.Single(managerCandidates, candidate => candidate.Id != staffUser.Id && candidate.FullName == "Bala Beta");
        Assert.Equal(0, bala.ActiveAssignments);
        var cora = Assert.Single(managerCandidates, candidate => candidate.Id == inactiveUser.Id);
        Assert.False(cora.IsActive);
        Assert.Equal(0, cora.ActiveAssignments);

        // Filtering by own department is allowed and explicit; filtering by another department yields nothing.
        var managerOwnFilter = await (await client.GetAsync($"/api/v1/assignments/staff?departmentId={department.Id}", manager.AccessToken))
            .ExpectAsync<List<AssignmentCandidateDto>>(HttpStatusCode.OK);
        Assert.Equal(3, managerOwnFilter.Count);
        var managerOtherFilter = await (await client.GetAsync($"/api/v1/assignments/staff?departmentId={otherDepartment.Id}", manager.AccessToken))
            .ExpectAsync<List<AssignmentCandidateDto>>(HttpStatusCode.OK);
        Assert.Empty(managerOtherFilter);

        // --- Admin scope: all departments, with optional department filter ----------------
        var adminCandidates = await (await client.GetAsync("/api/v1/assignments/staff", admin.AccessToken))
            .ExpectAsync<List<AssignmentCandidateDto>>(HttpStatusCode.OK);
        Assert.Contains(adminCandidates, candidate => candidate.Id == staffUser.Id && candidate.DepartmentName == department.Name);
        Assert.Contains(adminCandidates, candidate => candidate.Id == otherStaffUser.Id && candidate.DepartmentName == otherDepartment.Name);
        // Managers and citizens are never assignment candidates, even though they are active users in the same department.
        Assert.DoesNotContain(adminCandidates, candidate => candidate.Id == managerUser.Id);
        Assert.True(adminCandidates.Count >= 4);

        var adminFiltered = await (await client.GetAsync($"/api/v1/assignments/staff?departmentId={otherDepartment.Id}", admin.AccessToken))
            .ExpectAsync<List<AssignmentCandidateDto>>(HttpStatusCode.OK);
        var onlyOther = Assert.Single(adminFiltered);
        Assert.Equal(otherStaffUser.Id, onlyOther.Id);
        Assert.Equal(1, onlyOther.ActiveAssignments);

        // --- Staff and citizens are forbidden -------------------------------------------------
        await (await client.GetAsync("/api/v1/assignments/staff", staff.AccessToken)).ExpectProblemAsync(HttpStatusCode.Forbidden);
        await (await client.GetAsync("/api/v1/assignments/staff", citizen.AccessToken)).ExpectProblemAsync(HttpStatusCode.Forbidden);
        await (await client.GetAsync("/api/v1/assignments/staff")).ExpectProblemAsync(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Updating_an_assignment_keeps_history_when_the_target_changes_and_notifies_affected_people()
    {
        var actors = await WorkflowActors.CreateAsync(factory);
        var client = actors.Client;

        var issue = await actors.CreateApprovedIssueAsync(
            "Overgrown hedge blocking the footpath on Elm Street",
            "The hedge along Elm Street has grown over the whole footpath, forcing parents with prams to walk on the road.");
        var first = await actors.AssignAsync(issue);
        Assert.Equal(1, await CountNotificationsAsync(issue.Id, actors.Staff.AccessToken, NotificationType.IssueAssigned));
        Assert.Equal(1, await CountNotificationsAsync(issue.Id, actors.Citizen.AccessToken, NotificationType.IssueAssigned));

        // --- Same-target update only edits remarks; the record identity and history are stable ---
        var sameTarget = await client.PutJsonAsync($"/api/v1/assignments/{first.Id}", new
        {
            departmentId = actors.DepartmentId,
            assignedToId = actors.Staff.User.Id,
            remarks = "Updated instructions: bring the long-handled trimmer"
        }, actors.Manager.AccessToken);
        var same = await sameTarget.ExpectAsync<AssignmentDto>(HttpStatusCode.OK);
        Assert.Equal(first.Id, same.Id);
        Assert.True(same.IsActive);
        Assert.Equal("Updated instructions: bring the long-handled trimmer", same.Remarks);
        Assert.True(same.UpdatedAt >= first.UpdatedAt);
        Assert.Equal(first.AssignedAt, same.AssignedAt);
        Assert.Null(same.EndedAt);

        var historyAfterSame = await GetAssignmentsAsync(client, actors.Manager.AccessToken, $"&issueId={issue.Id}");
        var onlyRecord = Assert.Single(historyAfterSame.Items);
        Assert.Equal(first.Id, onlyRecord.Id);
        // No new assignment notification for a remarks-only edit.
        Assert.Equal(1, await CountNotificationsAsync(issue.Id, actors.Staff.AccessToken, NotificationType.IssueAssigned));

        // --- Changing the assignee closes the old record and creates a new active one ---
        var reassign = await client.PutJsonAsync($"/api/v1/assignments/{first.Id}", new
        {
            departmentId = actors.DepartmentId,
            assignedToId = actors.SecondStaff.User.Id,
            remarks = "Handing over to Sara"
        }, actors.Manager.AccessToken);
        var second = await reassign.ExpectAsync<AssignmentDto>(HttpStatusCode.OK);
        Assert.NotEqual(first.Id, second.Id);
        Assert.True(second.IsActive);
        Assert.Equal(actors.SecondStaff.User.Id, second.AssignedToId);
        Assert.Equal("Sara Second", second.AssignedToName);
        Assert.Equal("Maya Manager", second.AssignedByName);
        Assert.Equal("Handing over to Sara", second.Remarks);
        Assert.Null(second.EndedAt);
        Assert.Equal(second.AssignedAt, second.UpdatedAt);

        var history = await GetAssignmentsAsync(client, actors.Manager.AccessToken, $"&issueId={issue.Id}");
        Assert.Equal(2, history.TotalCount);
        var closed = Assert.Single(history.Items, item => item.Id == first.Id);
        Assert.False(closed.IsActive);
        Assert.NotNull(closed.EndedAt);
        Assert.Equal("Updated instructions: bring the long-handled trimmer", closed.Remarks);
        var active = Assert.Single(history.Items, item => item.IsActive);
        Assert.Equal(second.Id, active.Id);

        // The issue points at the new assignee and both staff members' access changed accordingly.
        var issueAfter = await client.GetIssueAsync(actors.SecondStaff.AccessToken, issue.Id);
        Assert.Equal(IssueStatus.Assigned, issueAfter.Status);
        Assert.Equal(actors.SecondStaff.User.Id, issueAfter.AssignedToId);
        Assert.Equal("Sara Second", issueAfter.AssignedToName);
        await (await client.GetAsync($"/api/v1/issues/{issue.Id}", actors.Staff.AccessToken)).ExpectProblemAsync(HttpStatusCode.Forbidden);

        // Notifications: new assignee told about the assignment, previous assignee told it was reassigned.
        Assert.Equal(1, await CountNotificationsAsync(issue.Id, actors.SecondStaff.AccessToken, NotificationType.IssueAssigned));
        Assert.Equal(1, await CountNotificationsAsync(issue.Id, actors.Staff.AccessToken, NotificationType.IssueStatusChanged, "reassigned"));
        // The reporter is not spammed again for an in-flight reassignment.
        Assert.Equal(1, await CountNotificationsAsync(issue.Id, actors.Citizen.AccessToken, NotificationType.IssueAssigned));

        // --- Guard rails ---------------------------------------------------------------------
        // A closed assignment cannot be edited, even when the request would otherwise be valid.
        var editClosed = await client.PutJsonAsync($"/api/v1/assignments/{first.Id}", new
        {
            departmentId = actors.DepartmentId,
            assignedToId = actors.Staff.User.Id,
            remarks = "Trying to revive a closed record"
        }, actors.Manager.AccessToken);
        await editClosed.ExpectProblemAsync(HttpStatusCode.BadRequest, "Closed assignments cannot be modified");

        await (await client.PutJsonAsync($"/api/v1/assignments/{Guid.NewGuid()}", new
        {
            departmentId = actors.DepartmentId,
            assignedToId = actors.Staff.User.Id
        }, actors.Manager.AccessToken)).ExpectProblemAsync(HttpStatusCode.NotFound);

        // Validation of empty targets.
        var emptyIds = await client.PutJsonAsync($"/api/v1/assignments/{second.Id}", new
        {
            departmentId = Guid.Empty,
            assignedToId = Guid.Empty
        }, actors.Manager.AccessToken);
        var validationProblem = await emptyIds.ExpectProblemAsync(HttpStatusCode.BadRequest, "Validation");
        Assert.True(validationProblem.GetProperty("errors").TryGetProperty("departmentId", out _));
        Assert.True(validationProblem.GetProperty("errors").TryGetProperty("assignedToId", out _));

        // Other department's manager cannot touch this assignment (not even visible).
        await (await client.PutJsonAsync($"/api/v1/assignments/{second.Id}", new
        {
            departmentId = actors.OtherDepartmentId,
            assignedToId = actors.OtherDeptStaff.User.Id
        }, actors.OtherManager.AccessToken)).ExpectProblemAsync(HttpStatusCode.Forbidden);

        // Manager cannot move work to another department or to ineligible users.
        await (await client.PutJsonAsync($"/api/v1/assignments/{second.Id}", new
        {
            departmentId = actors.OtherDepartmentId,
            assignedToId = actors.OtherDeptStaff.User.Id
        }, actors.Manager.AccessToken)).ExpectProblemAsync(HttpStatusCode.Forbidden);
        await (await client.PutJsonAsync($"/api/v1/assignments/{second.Id}", new
        {
            departmentId = actors.DepartmentId,
            assignedToId = actors.Staff.User.Id,
            remarks = new string('x', 1001)
        }, actors.Manager.AccessToken)).ExpectProblemAsync(HttpStatusCode.BadRequest, "Validation");
        // A department manager belongs to the department but does not hold the Staff role.
        await (await client.PutJsonAsync($"/api/v1/assignments/{second.Id}", new
        {
            departmentId = actors.DepartmentId,
            assignedToId = actors.Manager.User.Id
        }, actors.Manager.AccessToken)).ExpectProblemAsync(HttpStatusCode.BadRequest, "Staff role");
        // A citizen is not in any department, so the membership check rejects them before the role check.
        await (await client.PutJsonAsync($"/api/v1/assignments/{second.Id}", new
        {
            departmentId = actors.DepartmentId,
            assignedToId = actors.Citizen.User.Id
        }, actors.Manager.AccessToken)).ExpectProblemAsync(HttpStatusCode.BadRequest, "belong to the chosen department");
        await (await client.PutJsonAsync($"/api/v1/assignments/{second.Id}", new
        {
            departmentId = actors.DepartmentId,
            assignedToId = actors.OtherDeptStaff.User.Id
        }, actors.Manager.AccessToken)).ExpectProblemAsync(HttpStatusCode.BadRequest, "belong to the chosen department");
        await (await client.PutJsonAsync($"/api/v1/assignments/{second.Id}", new
        {
            departmentId = Guid.NewGuid(),
            assignedToId = actors.Staff.User.Id
        }, actors.Manager.AccessToken)).ExpectProblemAsync(HttpStatusCode.BadRequest, "department does not exist");
        await (await client.PutJsonAsync($"/api/v1/assignments/{second.Id}", new
        {
            departmentId = actors.DepartmentId,
            assignedToId = Guid.NewGuid()
        }, actors.Manager.AccessToken)).ExpectProblemAsync(HttpStatusCode.BadRequest, "staff member does not exist");

        // The failed attempts did not change the active assignment.
        var stillActive = Assert.Single((await GetAssignmentsAsync(client, actors.Admin.AccessToken, $"&issueId={issue.Id}&activeOnly=true")).Items);
        Assert.Equal(second.Id, stillActive.Id);
        Assert.Equal(actors.SecondStaff.User.Id, stillActive.AssignedToId);

        // Staff and citizens are blocked by policy from calling the update endpoint at all.
        await (await client.PutJsonAsync($"/api/v1/assignments/{second.Id}", new
        {
            departmentId = actors.DepartmentId,
            assignedToId = actors.Staff.User.Id
        }, actors.Staff.AccessToken)).ExpectProblemAsync(HttpStatusCode.Forbidden);
        await (await client.PutJsonAsync($"/api/v1/assignments/{second.Id}", new
        {
            departmentId = actors.DepartmentId,
            assignedToId = actors.Staff.User.Id
        }, actors.Citizen.AccessToken)).ExpectProblemAsync(HttpStatusCode.Forbidden);

        // --- Once work is InProgress a manager can still reassign; once Resolved it is locked --------
        await actors.ChangeStatusAsync(issue.Id, "InProgress", actors.SecondStaff, "Starting on the hedge");
        var inProgressReassign = await client.PutJsonAsync($"/api/v1/assignments/{second.Id}", new
        {
            departmentId = actors.DepartmentId,
            assignedToId = actors.Staff.User.Id,
            remarks = "Sam takes over while Sara is on leave"
        }, actors.Manager.AccessToken);
        var third = await inProgressReassign.ExpectAsync<AssignmentDto>(HttpStatusCode.OK);
        Assert.NotEqual(second.Id, third.Id);
        Assert.Equal(actors.Staff.User.Id, third.AssignedToId);
        // Sam receives a second "assigned to you" notification (the first was the original assignment),
        // Sara is told about the reassignment, and her assignment record is closed.
        Assert.Equal(2, await CountNotificationsAsync(issue.Id, actors.Staff.AccessToken, NotificationType.IssueAssigned, "has been assigned to you"));
        Assert.Equal(1, await CountNotificationsAsync(issue.Id, actors.SecondStaff.AccessToken, NotificationType.IssueStatusChanged, "reassigned"));
        var closedSecond = Assert.Single((await GetAssignmentsAsync(client, actors.Admin.AccessToken, $"&issueId={issue.Id}")).Items, item => item.Id == second.Id);
        Assert.False(closedSecond.IsActive);
        Assert.NotNull(closedSecond.EndedAt);

        // Adam can now finish the job, after which the active assignment can no longer be modified.
        await client.ChangeStatusExpectingAsync(actors.Staff.AccessToken, issue.Id, IssueStatus.Resolved, "Hedge trimmed back");
        var locked = await client.PutJsonAsync($"/api/v1/assignments/{third.Id}", new
        {
            departmentId = actors.DepartmentId,
            assignedToId = actors.SecondStaff.User.Id
        }, actors.Manager.AccessToken);
        await locked.ExpectProblemAsync(HttpStatusCode.Forbidden, "current state");
    }

    [Fact]
    public async Task Inactive_departments_and_inactive_staff_cannot_be_assignment_targets()
    {
        using var client = factory.CreateApiClient();
        var admin = await client.LoginAdminAsync();
        var suffix = Suffix();
        var department = await client.CreateDepartmentAsync(admin.AccessToken, $"Retiring Unit {suffix}", $"RET{suffix}");
        var staffEmail = TestApi.UniqueEmail("retiring");
        var staff = await client.CreateUserAsync(admin.AccessToken, staffEmail, "Staff", department.Id);
        var managerEmail = TestApi.UniqueEmail("retiremanager");
        await client.CreateUserAsync(admin.AccessToken, managerEmail, "DepartmentManager", department.Id);
        var manager = await client.LoginAsync(managerEmail);
        var citizen = await client.RegisterAsync(TestApi.UniqueEmail("retirecitizen"));
        var category = (await client.GetCategoriesAsync(admin.AccessToken))[0];

        var issueTitle = "Abandoned shopping trolley in the canal";
        var issueDescription = "A shopping trolley has been pushed into the canal and is collecting rubbish and blocking the flow of water.";
        var create = await client.PostJsonAsync("/api/v1/issues", new
        {
            title = issueTitle,
            description = issueDescription,
            categoryId = category.Id,
            priority = "Low",
            latitude = 6.9411,
            longitude = 79.8711,
            address = "Canal Road, Colombo"
        }, citizen.AccessToken);
        var issue = (await create.ExpectAsync<CreateIssueResult>(HttpStatusCode.Created)).Issue;
        await client.PostJsonAsync($"/api/v1/issues/{issue.Id}/status", new { newStatus = "UnderReview" }, manager.AccessToken);
        await client.PostJsonAsync($"/api/v1/issues/{issue.Id}/status", new { newStatus = "Approved" }, manager.AccessToken);

        // --- Deactivated staff member cannot receive new work -----------------------------
        var deactivateStaff = await client.PutJsonAsync($"/api/v1/admin/users/{staff.Id}", new
        {
            firstName = staff.FirstName,
            lastName = staff.LastName,
            role = "Staff",
            departmentId = department.Id,
            isActive = false,
            phoneNumber = (string?)null
        }, admin.AccessToken);
        await deactivateStaff.ExpectAsync<AdminUserDto>(HttpStatusCode.OK);

        var assignInactiveStaff = await client.PostJsonAsync("/api/v1/assignments", new { issueId = issue.Id, departmentId = department.Id, assignedToId = staff.Id }, manager.AccessToken);
        await assignInactiveStaff.ExpectProblemAsync(HttpStatusCode.BadRequest, "not active");

        // Reactivate the staff member, then deactivate the department: still no assignment.
        var reactivateStaff = await client.PutJsonAsync($"/api/v1/admin/users/{staff.Id}", new
        {
            firstName = staff.FirstName,
            lastName = staff.LastName,
            role = "Staff",
            departmentId = department.Id,
            isActive = true,
            phoneNumber = (string?)null
        }, admin.AccessToken);
        await reactivateStaff.ExpectAsync<AdminUserDto>(HttpStatusCode.OK);

        var deactivateDepartment = await client.PutJsonAsync($"/api/v1/admin/departments/{department.Id}", new
        {
            name = department.Name,
            code = department.Code,
            description = department.Description,
            contactEmail = department.ContactEmail,
            contactPhone = department.ContactPhone,
            isActive = false
        }, admin.AccessToken);
        await deactivateDepartment.ExpectAsync<DepartmentDto>(HttpStatusCode.OK);

        var assignInactiveDepartment = await client.PostJsonAsync("/api/v1/assignments", new { issueId = issue.Id, departmentId = department.Id, assignedToId = staff.Id }, manager.AccessToken);
        await assignInactiveDepartment.ExpectProblemAsync(HttpStatusCode.BadRequest, "inactive");

        // Even the admin cannot bypass target validation.
        var adminAssignInactive = await client.PostJsonAsync("/api/v1/assignments", new { issueId = issue.Id, departmentId = department.Id, assignedToId = staff.Id }, admin.AccessToken);
        await adminAssignInactive.ExpectProblemAsync(HttpStatusCode.BadRequest, "inactive");

        // The issue remains Approved and unassigned.
        var unchanged = await client.GetIssueAsync(admin.AccessToken, issue.Id);
        Assert.Equal(IssueStatus.Approved, unchanged.Status);
        Assert.Null(unchanged.AssignedToId);
        Assert.Null(unchanged.DepartmentId);

        // Validation on create: empty ids and oversized remarks are rejected.
        var invalid = await client.PostJsonAsync("/api/v1/assignments", new { issueId = Guid.Empty, departmentId = Guid.Empty, assignedToId = Guid.Empty, remarks = new string('r', 1001) }, admin.AccessToken);
        var problem = await invalid.ExpectProblemAsync(HttpStatusCode.BadRequest, "Validation");
        var errors = problem.GetProperty("errors");
        Assert.True(errors.TryGetProperty("issueId", out _));
        Assert.True(errors.TryGetProperty("departmentId", out _));
        Assert.True(errors.TryGetProperty("assignedToId", out _));
        Assert.True(errors.TryGetProperty("remarks", out _));

        // The issue is loaded and authorised before the assignment target is validated, so a ghost issue is a 404.
        await (await client.PostJsonAsync("/api/v1/assignments", new { issueId = Guid.NewGuid(), departmentId = department.Id, assignedToId = staff.Id }, admin.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.NotFound, "was not found");
    }

    /// <summary>Counts a user's notifications for one issue, optionally filtered by message text.</summary>
    private async Task<int> CountNotificationsAsync(Guid issueId, string token, NotificationType type, string? messageContains = null)
    {
        using var client = factory.CreateApiClient();
        var page = await (await client.GetAsync("/api/v1/notifications?pageSize=50", token))
            .ExpectAsync<NotificationPageDto>(HttpStatusCode.OK);
        return page.Items.Count(notification =>
            notification.IssueId == issueId
            && notification.Type == type
            && (messageContains is null || notification.Message.Contains(messageContains, StringComparison.OrdinalIgnoreCase)));
    }
}
