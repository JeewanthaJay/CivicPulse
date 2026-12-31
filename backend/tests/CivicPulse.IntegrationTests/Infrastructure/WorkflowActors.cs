using System.Net;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Enums;

namespace CivicPulse.IntegrationTests.Infrastructure;

/// <summary>
/// A fresh set of users covering every role and two departments, seeded through the public admin API so the
/// tests exercise the same provisioning path operators use. Each test builds its own actors so tests never
/// depend on the ordering of other tests in the class.
/// </summary>
public sealed class WorkflowActors
{
    public required HttpClient Client { get; init; }
    public required AuthSession Admin { get; init; }
    public required AuthSession Manager { get; init; }
    public required AuthSession OtherManager { get; init; }
    public required AuthSession Staff { get; init; }
    public required AuthSession SecondStaff { get; init; }
    public required AuthSession OtherDeptStaff { get; init; }
    public required AuthSession Citizen { get; init; }
    public required AuthSession OtherCitizen { get; init; }
    public required Guid DepartmentId { get; init; }
    public required string DepartmentName { get; init; }
    public required Guid OtherDepartmentId { get; init; }
    public required string OtherDepartmentName { get; init; }
    public required Guid CategoryId { get; init; }
    public required string CategoryName { get; init; }
    public required Guid OtherCategoryId { get; init; }
    public required string OtherCategoryName { get; init; }

    public static async Task<WorkflowActors> CreateAsync(CivicPulseApiFactory factory)
    {
        var client = factory.CreateApiClient();
        var admin = await client.LoginAdminAsync();

        var departments = await client.GetDepartmentsAsync(admin.AccessToken);
        Assert.True(departments.Count >= 2, "At least two seeded departments are required for these tests.");
        var department = departments[0];
        var otherDepartment = departments[1];

        var categories = await client.GetCategoriesAsync(admin.AccessToken);
        Assert.True(categories.Count >= 2, "At least two seeded categories are required for these tests.");
        var category = categories[0];
        var otherCategory = categories[1];

        var managerEmail = TestApi.UniqueEmail("manager");
        var otherManagerEmail = TestApi.UniqueEmail("othermanager");
        var staffEmail = TestApi.UniqueEmail("staff");
        var secondStaffEmail = TestApi.UniqueEmail("staff2");
        var otherDeptStaffEmail = TestApi.UniqueEmail("otherstaff");

        await client.CreateUserAsync(admin.AccessToken, managerEmail, "DepartmentManager", department.Id, firstName: "Maya", lastName: "Manager");
        await client.CreateUserAsync(admin.AccessToken, otherManagerEmail, "DepartmentManager", otherDepartment.Id, firstName: "Omar", lastName: "Other");
        await client.CreateUserAsync(admin.AccessToken, staffEmail, "Staff", department.Id, firstName: "Sam", lastName: "Staff");
        await client.CreateUserAsync(admin.AccessToken, secondStaffEmail, "Staff", department.Id, firstName: "Sara", lastName: "Second");
        await client.CreateUserAsync(admin.AccessToken, otherDeptStaffEmail, "Staff", otherDepartment.Id, firstName: "Otto", lastName: "Elsewhere");

        var citizen = await client.RegisterAsync(TestApi.UniqueEmail("citizen"), firstName: "Chathura", lastName: "Citizen");
        var otherCitizen = await client.RegisterAsync(TestApi.UniqueEmail("citizen2"), firstName: "Nadee", lastName: "Neighbour");

        return new WorkflowActors
        {
            Client = client,
            Admin = admin,
            Manager = await client.LoginAsync(managerEmail),
            OtherManager = await client.LoginAsync(otherManagerEmail),
            Staff = await client.LoginAsync(staffEmail),
            SecondStaff = await client.LoginAsync(secondStaffEmail),
            OtherDeptStaff = await client.LoginAsync(otherDeptStaffEmail),
            Citizen = citizen,
            OtherCitizen = otherCitizen,
            DepartmentId = department.Id,
            DepartmentName = department.Name,
            OtherDepartmentId = otherDepartment.Id,
            OtherDepartmentName = otherDepartment.Name,
            CategoryId = category.Id,
            CategoryName = category.Name,
            OtherCategoryId = otherCategory.Id,
            OtherCategoryName = otherCategory.Name
        };
    }

    public Task<CreateIssueResult> ReportIssueAsync(
        AuthSession reporter,
        string title,
        string description,
        Guid? categoryId = null,
        double latitude = 6.9271,
        double longitude = 79.8612,
        string priority = "Medium",
        string address = "Main Street, Colombo 01")
    {
        return Client.PostIssueAsync(reporter.AccessToken, new
        {
            title,
            description,
            categoryId = categoryId ?? CategoryId,
            priority,
            latitude,
            longitude,
            address
        });
    }

    public async Task<IssueDetailDto> CreateApprovedIssueAsync(string title, string description, AuthSession? reporter = null)
    {
        var created = await ReportIssueAsync(reporter ?? Citizen, title, description);
        var approveResponse = await Client.PostJsonAsync($"/api/v1/issues/{created.Issue.Id}/status", new { newStatus = "UnderReview", remarks = "Triaging" }, Admin.AccessToken);
        await approveResponse.ExpectAsync<IssueDetailDto>(HttpStatusCode.OK);
        var approved = await Client.PostJsonAsync($"/api/v1/issues/{created.Issue.Id}/status", new { newStatus = "Approved", remarks = "Approved for work" }, Admin.AccessToken);
        return await approved.ExpectAsync<IssueDetailDto>(HttpStatusCode.OK);
    }

    public async Task<AssignmentDto> AssignAsync(IssueDetailDto issue, AuthSession? manager = null, AuthSession? staff = null, Guid? departmentId = null)
    {
        var response = await Client.PostJsonAsync("/api/v1/assignments", new
        {
            issueId = issue.Id,
            departmentId = departmentId ?? DepartmentId,
            assignedToId = (staff ?? Staff).User.Id,
            remarks = "Please handle this week"
        }, (manager ?? Manager).AccessToken);
        return await response.ExpectAsync<AssignmentDto>(HttpStatusCode.Created);
    }

    public async Task<IssueDetailDto> ChangeStatusAsync(Guid issueId, string newStatus, AuthSession actor, string? remarks = null)
    {
        var response = await Client.PostJsonAsync($"/api/v1/issues/{issueId}/status", new { newStatus, remarks }, actor.AccessToken);
        return await response.ExpectAsync<IssueDetailDto>(HttpStatusCode.OK);
    }
}

public static class WorkflowApiExtensions
{
    public static async Task<CreateIssueResult> PostIssueAsync(this HttpClient client, string bearer, object body)
    {
        var response = await client.PostJsonAsync("/api/v1/issues", body, bearer);
        return await response.ExpectAsync<CreateIssueResult>(HttpStatusCode.Created);
    }

    public static async Task<IssueDetailDto> GetIssueAsync(this HttpClient client, string bearer, Guid issueId)
    {
        var response = await client.GetAsync($"/api/v1/issues/{issueId}", bearer);
        return await response.ExpectAsync<IssueDetailDto>(HttpStatusCode.OK);
    }

    public static async Task<IssueDetailDto> ChangeStatusExpectingAsync(this HttpClient client, string bearer, Guid issueId, IssueStatus newStatus, string? remarks = null)
    {
        var response = await client.PostJsonAsync($"/api/v1/issues/{issueId}/status", new { newStatus = newStatus.ToString(), remarks }, bearer);
        return await response.ExpectAsync<IssueDetailDto>(HttpStatusCode.OK);
    }
}
