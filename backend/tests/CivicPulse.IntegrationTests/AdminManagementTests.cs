using System.Net;
using System.Text.Json;
using CivicPulse.Application.Common.Models;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Enums;
using CivicPulse.IntegrationTests.Infrastructure;

namespace CivicPulse.IntegrationTests;

public sealed class AdminManagementTests(CivicPulseApiFactory factory) : IClassFixture<CivicPulseApiFactory>
{
    private static string Suffix() => Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    [Fact]
    public async Task Every_admin_endpoint_is_restricted_to_administrators()
    {
        var actors = await WorkflowActors.CreateAsync(factory);
        var client = actors.Client;

        (HttpMethod Method, string Url)[] endpoints =
        [
            (HttpMethod.Get, "/api/v1/admin/users"),
            (HttpMethod.Get, "/api/v1/admin/departments"),
            (HttpMethod.Get, "/api/v1/admin/categories"),
            (HttpMethod.Get, "/api/v1/admin/settings"),
            (HttpMethod.Get, "/api/v1/admin/audit-logs"),
            (HttpMethod.Get, "/api/v1/admin/audit-logs/actions")
        ];

        foreach (var (method, url) in endpoints)
        {
            foreach (var token in new[] { actors.Citizen.AccessToken, actors.Staff.AccessToken, actors.Manager.AccessToken })
            {
                using var request = new HttpRequestMessage(method, url);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                var response = await client.SendAsync(request);
                await response.ExpectProblemAsync(HttpStatusCode.Forbidden);
            }

            using var anonymous = new HttpRequestMessage(method, url);
            await (await client.SendAsync(anonymous)).ExpectProblemAsync(HttpStatusCode.Unauthorized);
        }

        // Mutating endpoints are equally protected (policy runs before model binding/handler execution).
        await (await client.PostJsonAsync("/api/v1/admin/users", new { firstName = "No", lastName = "Access", email = "no@civicpulse.test", password = TestApi.DefaultPassword, role = "Citizen" }, actors.Manager.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.Forbidden);
        await (await client.PostJsonAsync("/api/v1/admin/departments", new { name = "No Access", code = "NOACCESS" }, actors.Manager.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.Forbidden);
        await (await client.PostJsonAsync("/api/v1/admin/categories", new { name = "No Access" }, actors.Staff.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.Forbidden);
        await (await client.PutJsonAsync("/api/v1/admin/settings", new { values = new[] { new { key = "Issues.MaxImagesPerIssue", value = "9" } } }, actors.Manager.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.Forbidden);

        // The bootstrap administrator can reach all of them.
        foreach (var (method, url) in endpoints)
        {
            using var request = new HttpRequestMessage(method, url);
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", actors.Admin.AccessToken);
            var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    [Fact]
    public async Task Admin_user_management_enforces_role_department_and_self_protection_rules()
    {
        using var client = factory.CreateApiClient();
        var admin = await client.LoginAdminAsync();
        var adminToken = admin.AccessToken;
        var departments = await client.GetDepartmentsAsync(adminToken);
        var department = departments[0];
        var suffix = Suffix();

        // --- Validation errors carry a structured errors dictionary ----------------
        var missingDepartment = await client.PostJsonAsync("/api/v1/admin/users", new { firstName = "Nora", lastName = "Newstaff", email = TestApi.UniqueEmail("staff"), password = TestApi.DefaultPassword, role = "Staff" }, adminToken);
        await missingDepartment.ExpectProblemAsync(HttpStatusCode.BadRequest, "must be assigned to a department");

        var citizenWithDepartment = await client.PostJsonAsync("/api/v1/admin/users", new { firstName = "Carl", lastName = "Citizen", email = TestApi.UniqueEmail("citizen"), password = TestApi.DefaultPassword, role = "Citizen", departmentId = department.Id }, adminToken);
        await citizenWithDepartment.ExpectProblemAsync(HttpStatusCode.BadRequest, "Only staff and department managers");

        var unknownRole = await client.PostJsonAsync("/api/v1/admin/users", new { firstName = "Uma", lastName = "Unknown", email = TestApi.UniqueEmail("unknown"), password = TestApi.DefaultPassword, role = "SuperUser" }, adminToken);
        var unknownRoleProblem = await unknownRole.ExpectProblemAsync(HttpStatusCode.BadRequest, "Validation");
        Assert.True(unknownRoleProblem.GetProperty("errors").TryGetProperty("role", out _));

        var weakPassword = await client.PostJsonAsync("/api/v1/admin/users", new { firstName = "Wendy", lastName = "Weak", email = TestApi.UniqueEmail("weak"), password = "weak", role = "Citizen" }, adminToken);
        var weakProblem = await weakPassword.ExpectProblemAsync(HttpStatusCode.BadRequest, "Validation");
        Assert.True(weakProblem.GetProperty("errors").TryGetProperty("password", out _));

        var badEmail = await client.PostJsonAsync("/api/v1/admin/users", new { firstName = "Eddie", lastName = "Email", email = "not-an-email", password = TestApi.DefaultPassword, role = "Citizen" }, adminToken);
        var badEmailProblem = await badEmail.ExpectProblemAsync(HttpStatusCode.BadRequest, "Validation");
        Assert.True(badEmailProblem.GetProperty("errors").TryGetProperty("email", out _));

        var missingDepartmentRecord = await client.PostJsonAsync("/api/v1/admin/users", new { firstName = "Mia", lastName = "Missing", email = TestApi.UniqueEmail("missing"), password = TestApi.DefaultPassword, role = "Staff", departmentId = Guid.NewGuid() }, adminToken);
        await missingDepartmentRecord.ExpectProblemAsync(HttpStatusCode.BadRequest, "department does not exist");

        // --- Inactive departments cannot receive new staff --------------------------
        var temporaryDepartment = await client.CreateDepartmentAsync(adminToken, $"Temporary Unit {suffix}", $"TMP{suffix}");
        var deactivated = await client.PutJsonAsync($"/api/v1/admin/departments/{temporaryDepartment.Id}", new
        {
            name = temporaryDepartment.Name,
            code = temporaryDepartment.Code,
            description = temporaryDepartment.Description,
            contactEmail = temporaryDepartment.ContactEmail,
            contactPhone = temporaryDepartment.ContactPhone,
            isActive = false
        }, adminToken);
        await deactivated.ExpectAsync<DepartmentDto>(HttpStatusCode.OK);
        var staffIntoInactive = await client.PostJsonAsync("/api/v1/admin/users", new { firstName = "Ian", lastName = "Inactive", email = TestApi.UniqueEmail("inactive"), password = TestApi.DefaultPassword, role = "Staff", departmentId = temporaryDepartment.Id }, adminToken);
        await staffIntoInactive.ExpectProblemAsync(HttpStatusCode.BadRequest, "inactive");

        // --- Create staff, duplicate email, listing and filtering -------------------
        var staffEmail = $"staff.{suffix.ToLowerInvariant()}@civicpulse.test";
        var created = await client.CreateUserAsync(adminToken, staffEmail, "Staff", department.Id, firstName: "Saman", lastName: "Perera");
        Assert.Equal("Staff", created.Role);
        Assert.Equal(department.Id, created.DepartmentId);
        Assert.Equal(department.Name, created.DepartmentName);
        Assert.True(created.IsActive);
        Assert.Equal("Saman Perera", created.FullName);

        var duplicate = await client.PostJsonAsync("/api/v1/admin/users", new { firstName = "Saman", lastName = "Perera", email = staffEmail.ToUpperInvariant(), password = TestApi.DefaultPassword, role = "Staff", departmentId = department.Id }, adminToken);
        await duplicate.ExpectProblemAsync(HttpStatusCode.Conflict);

        var staffSession = await client.LoginAsync(staffEmail);
        Assert.Equal("Staff", staffSession.User.Role);
        Assert.Equal(department.Id, staffSession.User.DepartmentId);

        var filtered = await (await client.GetAsync($"/api/v1/admin/users?role=Staff&search={Uri.EscapeDataString(suffix)}", adminToken))
            .ExpectAsync<PagedResult<AdminUserDto>>(HttpStatusCode.OK);
        var found = Assert.Single(filtered.Items);
        Assert.Equal(created.Id, found.Id);
        Assert.Equal(staffEmail, found.Email);

        var byDepartment = await (await client.GetAsync($"/api/v1/admin/users?departmentId={department.Id}&pageSize=100", adminToken))
            .ExpectAsync<PagedResult<AdminUserDto>>(HttpStatusCode.OK);
        Assert.Contains(byDepartment.Items, user => user.Id == created.Id);
        Assert.All(byDepartment.Items, user => Assert.Equal(department.Id, user.DepartmentId));
        Assert.DoesNotContain(byDepartment.Items, user => user.Role == "Citizen");

        var activeOnly = await (await client.GetAsync("/api/v1/admin/users?isActive=true&pageSize=100", adminToken))
            .ExpectAsync<PagedResult<AdminUserDto>>(HttpStatusCode.OK);
        Assert.All(activeOnly.Items, user => Assert.True(user.IsActive));
        Assert.Equal(activeOnly.TotalCount, activeOnly.Items.Count);

        // --- Role change: DepartmentManager needs a department, Citizen must not have one
        var managerMissingDepartment = await client.PutJsonAsync($"/api/v1/admin/users/{created.Id}", new
        {
            firstName = "Saman",
            lastName = "Perera",
            role = "DepartmentManager",
            departmentId = (Guid?)null,
            isActive = true,
            phoneNumber = (string?)null
        }, adminToken);
        await managerMissingDepartment.ExpectProblemAsync(HttpStatusCode.BadRequest, "must be assigned to a department");

        var citizenWithDepartmentOnUpdate = await client.PutJsonAsync($"/api/v1/admin/users/{created.Id}", new
        {
            firstName = "Saman",
            lastName = "Perera",
            role = "Citizen",
            departmentId = department.Id,
            isActive = true,
            phoneNumber = (string?)null
        }, adminToken);
        await citizenWithDepartmentOnUpdate.ExpectProblemAsync(HttpStatusCode.BadRequest, "Only staff and department managers");

        var promote = await client.PutJsonAsync($"/api/v1/admin/users/{created.Id}", new
        {
            firstName = "Saman",
            lastName = "Perera",
            role = "DepartmentManager",
            departmentId = department.Id,
            isActive = true,
            phoneNumber = "+94 76 123 4567"
        }, adminToken);
        var promoted = await promote.ExpectAsync<AdminUserDto>(HttpStatusCode.OK);
        Assert.Equal("DepartmentManager", promoted.Role);
        Assert.Equal("+94 76 123 4567", promoted.PhoneNumber);

        // Privilege change invalidates previously issued tokens.
        await (await client.GetAsync("/api/v1/auth/me", staffSession.AccessToken)).ExpectProblemAsync(HttpStatusCode.Unauthorized);
        var managerSession = await client.LoginAsync(staffEmail);
        Assert.Equal("DepartmentManager", managerSession.User.Role);
        var me = await (await client.GetAsync("/api/v1/auth/me", managerSession.AccessToken)).ExpectAsync<UserProfileDto>(HttpStatusCode.OK);
        Assert.Equal("DepartmentManager", me.Role);

        // Demote to citizen (no department allowed) and confirm the admin list reflects it.
        var demote = await client.PutJsonAsync($"/api/v1/admin/users/{created.Id}", new
        {
            firstName = "Saman",
            lastName = "Perera",
            role = "Citizen",
            departmentId = (Guid?)null,
            isActive = true,
            phoneNumber = (string?)null
        }, adminToken);
        var demoted = await demote.ExpectAsync<AdminUserDto>(HttpStatusCode.OK);
        Assert.Equal("Citizen", demoted.Role);
        Assert.Null(demoted.DepartmentId);
        await (await client.GetAsync("/api/v1/auth/me", managerSession.AccessToken)).ExpectProblemAsync(HttpStatusCode.Unauthorized);

        // --- Self-protection and missing users --------------------------------------
        var selfDemote = await client.PutJsonAsync($"/api/v1/admin/users/{admin.User.Id}", new
        {
            firstName = admin.User.FirstName,
            lastName = admin.User.LastName,
            role = "DepartmentManager",
            departmentId = department.Id,
            isActive = true,
            phoneNumber = (string?)null
        }, adminToken);
        await selfDemote.ExpectProblemAsync(HttpStatusCode.BadRequest, "cannot change your own administrator role");

        var selfDeactivate = await client.PutJsonAsync($"/api/v1/admin/users/{admin.User.Id}", new
        {
            firstName = admin.User.FirstName,
            lastName = admin.User.LastName,
            role = "Admin",
            departmentId = (Guid?)null,
            isActive = false,
            phoneNumber = (string?)null
        }, adminToken);
        await selfDeactivate.ExpectProblemAsync(HttpStatusCode.BadRequest, "cannot deactivate your own account");

        var missingUser = await client.PutJsonAsync($"/api/v1/admin/users/{Guid.NewGuid()}", new
        {
            firstName = "Ghost",
            lastName = "User",
            role = "Citizen",
            departmentId = (Guid?)null,
            isActive = true,
            phoneNumber = (string?)null
        }, adminToken);
        await missingUser.ExpectProblemAsync(HttpStatusCode.NotFound);

        var updateValidation = await client.PutJsonAsync($"/api/v1/admin/users/{created.Id}", new
        {
            firstName = "X",
            lastName = "Perera",
            role = "Citizen",
            departmentId = (Guid?)null,
            isActive = true,
            phoneNumber = "abc-not-a-phone"
        }, adminToken);
        var updateProblem = await updateValidation.ExpectProblemAsync(HttpStatusCode.BadRequest, "Validation");
        Assert.True(updateProblem.GetProperty("errors").TryGetProperty("firstName", out _));
        Assert.True(updateProblem.GetProperty("errors").TryGetProperty("phoneNumber", out _));
    }

    [Fact]
    public async Task Admin_manages_departments_and_categories_with_uniqueness_and_validation()
    {
        using var client = factory.CreateApiClient();
        var admin = await client.LoginAdminAsync();
        var token = admin.AccessToken;
        var suffix = Suffix();

        // --- Departments -------------------------------------------------------------
        var create = await client.PostJsonAsync("/api/v1/admin/departments", new
        {
            name = $"Sanitation Unit {suffix}",
            code = $"san{suffix}",
            description = "Waste collection and street cleaning",
            contactEmail = $"san.{suffix.ToLowerInvariant()}@civicpulse.test",
            contactPhone = "+94 11 222 3333"
        }, token);
        var department = await create.ExpectAsync<DepartmentDto>(HttpStatusCode.Created);
        Assert.Equal($"Sanitation Unit {suffix}", department.Name);
        Assert.Equal($"SAN{suffix}", department.Code);
        Assert.True(department.IsActive);
        Assert.Equal(0, department.StaffCount);

        await (await client.PostJsonAsync("/api/v1/admin/departments", new { name = department.Name.ToLowerInvariant(), code = $"OTH{suffix}" }, token))
            .ExpectProblemAsync(HttpStatusCode.Conflict, "name already exists");
        await (await client.PostJsonAsync("/api/v1/admin/departments", new { name = $"Other Unit {suffix}", code = department.Code.ToLowerInvariant() }, token))
            .ExpectProblemAsync(HttpStatusCode.Conflict, "code already exists");
        var invalidCode = await (await client.PostJsonAsync("/api/v1/admin/departments", new { name = $"Bad Code {suffix}", code = "no spaces!" }, token))
            .ExpectProblemAsync(HttpStatusCode.BadRequest, "Validation");
        Assert.True(invalidCode.GetProperty("errors").TryGetProperty("code", out _));
        var invalidEmail = await (await client.PostJsonAsync("/api/v1/admin/departments", new { name = $"Bad Email {suffix}", code = $"BEM{suffix}", contactEmail = "not-an-email" }, token))
            .ExpectProblemAsync(HttpStatusCode.BadRequest, "Validation");
        Assert.True(invalidEmail.GetProperty("errors").TryGetProperty("contactEmail", out _));
        var shortName = await (await client.PostJsonAsync("/api/v1/admin/departments", new { name = "A", code = $"SHT{suffix}" }, token))
            .ExpectProblemAsync(HttpStatusCode.BadRequest, "Validation");
        Assert.True(shortName.GetProperty("errors").TryGetProperty("name", out _));

        var update = await client.PutJsonAsync($"/api/v1/admin/departments/{department.Id}", new
        {
            name = $"Sanitation and Waste Unit {suffix}",
            code = department.Code,
            description = "Updated description",
            contactEmail = department.ContactEmail,
            contactPhone = "+94 11 222 4444",
            isActive = false
        }, token);
        var updated = await update.ExpectAsync<DepartmentDto>(HttpStatusCode.OK);
        Assert.Equal($"Sanitation and Waste Unit {suffix}", updated.Name);
        Assert.False(updated.IsActive);
        Assert.Equal("+94 11 222 4444", updated.ContactPhone);

        var seededDepartments = await client.GetDepartmentsAsync(token);
        var seeded = seededDepartments[0];
        await (await client.PutJsonAsync($"/api/v1/admin/departments/{department.Id}", new
        {
            name = seeded.Name,
            code = department.Code,
            description = department.Description,
            contactEmail = department.ContactEmail,
            contactPhone = department.ContactPhone,
            isActive = false
        }, token)).ExpectProblemAsync(HttpStatusCode.Conflict, "name already exists");

        await (await client.PutJsonAsync($"/api/v1/admin/departments/{Guid.NewGuid()}", new
        {
            name = "Missing Department",
            code = "MISS01",
            description = (string?)null,
            contactEmail = (string?)null,
            contactPhone = (string?)null,
            isActive = true
        }, token)).ExpectProblemAsync(HttpStatusCode.NotFound);

        // --- Categories ----------------------------------------------------------------
        var createCategory = await client.PostJsonAsync("/api/v1/admin/categories", new { name = $"Stray Animals {suffix}", description = "Reports about stray or injured animals" }, token);
        var category = await createCategory.ExpectAsync<AdminCategoryDto>(HttpStatusCode.Created);
        Assert.Equal(0, category.IssueCount);
        Assert.True(category.IsActive);

        await (await client.PostJsonAsync("/api/v1/admin/categories", new { name = $"stray animals {suffix}" }, token))
            .ExpectProblemAsync(HttpStatusCode.Conflict, "name already exists");
        var invalidCategory = await (await client.PostJsonAsync("/api/v1/admin/categories", new { name = "C" }, token))
            .ExpectProblemAsync(HttpStatusCode.BadRequest, "Validation");
        Assert.True(invalidCategory.GetProperty("errors").TryGetProperty("name", out _));

        var updateCategory = await client.PutJsonAsync($"/api/v1/admin/categories/{category.Id}", new
        {
            name = $"Stray and Injured Animals {suffix}",
            description = "Updated category description",
            isActive = false
        }, token);
        var updatedCategory = await updateCategory.ExpectAsync<AdminCategoryDto>(HttpStatusCode.OK);
        Assert.Equal($"Stray and Injured Animals {suffix}", updatedCategory.Name);
        Assert.False(updatedCategory.IsActive);

        await (await client.PutJsonAsync($"/api/v1/admin/categories/{Guid.NewGuid()}", new { name = "Missing Category", description = (string?)null, isActive = true }, token))
            .ExpectProblemAsync(HttpStatusCode.NotFound);

        // Lists include the new records with their current active state.
        var allDepartments = await (await client.GetAsync("/api/v1/admin/departments", token)).ExpectAsync<List<DepartmentDto>>(HttpStatusCode.OK);
        Assert.Contains(allDepartments, item => item.Id == department.Id && !item.IsActive);
        var allCategories = await (await client.GetAsync("/api/v1/admin/categories", token)).ExpectAsync<List<AdminCategoryDto>>(HttpStatusCode.OK);
        Assert.Contains(allCategories, item => item.Id == category.Id && !item.IsActive);
        Assert.Equal(allCategories.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).Select(item => item.Id), allCategories.Select(item => item.Id));
    }

    [Fact]
    public async Task Admin_settings_are_validated_audited_and_applied_to_business_rules()
    {
        using var client = factory.CreateApiClient();
        var admin = await client.LoginAdminAsync();
        var token = admin.AccessToken;

        // --- Defaults are visible ------------------------------------------------------
        var initial = await (await client.GetAsync("/api/v1/admin/settings", token)).ExpectAsync<List<SystemSettingDto>>(HttpStatusCode.OK);
        Assert.Equal(7, initial.Count);
        var byKey = initial.ToDictionary(setting => setting.Key, setting => setting.Value);
        Assert.Equal("150", byKey["DuplicateDetection.MaxDistanceMeters"]);
        Assert.Equal("0.45", byKey["DuplicateDetection.MinTextSimilarity"]);
        Assert.Equal("90", byKey["DuplicateDetection.CandidateWindowDays"]);
        Assert.Equal("5", byKey["DuplicateDetection.MaxCandidates"]);
        Assert.Equal("5", byKey["Issues.MaxImagesPerIssue"]);
        Assert.Equal("5", byKey["Issues.MaxImageSizeMb"]);
        Assert.Equal("14", byKey["Issues.ReopenWindowDays"]);
        Assert.All(initial, setting =>
        {
            Assert.False(string.IsNullOrWhiteSpace(setting.Description));
            Assert.Contains(setting.ValueType, new[] { "int", "double" });
        });

        // --- Validation failures ----------------------------------------------------------
        async Task<JsonElement> ExpectInvalidAsync(object[] values, string messagePart)
        {
            var response = await client.PutJsonAsync("/api/v1/admin/settings", new { values }, token);
            return await response.ExpectProblemAsync(HttpStatusCode.BadRequest, messagePart);
        }

        await ExpectInvalidAsync([], "Validation");
        var unknownKeyProblem = await ExpectInvalidAsync([new { key = "Made.Up.Key", value = "1" }], "Validation");
        // FluentValidation reports child-rule paths as "Values[0].Key"; the middleware camel-cases only the first character.
        Assert.True(unknownKeyProblem.GetProperty("errors").TryGetProperty("values[0].Key", out _));
        await ExpectInvalidAsync([new { key = "Issues.ReopenWindowDays", value = "not-a-number" }], "whole number");
        await ExpectInvalidAsync([new { key = "Issues.ReopenWindowDays", value = "0" }], "between 1 and 90");
        await ExpectInvalidAsync([new { key = "Issues.ReopenWindowDays", value = "91" }], "between 1 and 90");
        await ExpectInvalidAsync([new { key = "Issues.MaxImagesPerIssue", value = "11" }], "between 1 and 10");
        await ExpectInvalidAsync([new { key = "DuplicateDetection.MinTextSimilarity", value = "1.5" }], "between 0.05 and 0.95");
        await ExpectInvalidAsync([new { key = "DuplicateDetection.MinTextSimilarity", value = "abc" }], "decimal number");

        // Nothing was changed by the rejected updates.
        var afterFailures = await (await client.GetAsync("/api/v1/admin/settings", token)).ExpectAsync<List<SystemSettingDto>>(HttpStatusCode.OK);
        Assert.Equal("14", afterFailures.Single(setting => setting.Key == "Issues.ReopenWindowDays").Value);
        Assert.Equal("5", afterFailures.Single(setting => setting.Key == "Issues.MaxImagesPerIssue").Value);

        // --- Valid update (whitespace trimmed and numbers normalised) ----------------------
        var update = await client.PutJsonAsync("/api/v1/admin/settings", new
        {
            values = new object[]
            {
                new { key = "Issues.MaxImagesPerIssue", value = " 2 " },
                new { key = "Issues.ReopenWindowDays", value = "7" },
                new { key = "DuplicateDetection.MinTextSimilarity", value = "0.60" }
            }
        }, token);
        var updated = await update.ExpectAsync<List<SystemSettingDto>>(HttpStatusCode.OK);
        var updatedByKey = updated.ToDictionary(setting => setting.Key, setting => setting.Value);
        Assert.Equal("2", updatedByKey["Issues.MaxImagesPerIssue"]);
        Assert.Equal("7", updatedByKey["Issues.ReopenWindowDays"]);
        Assert.Equal("0.6", updatedByKey["DuplicateDetection.MinTextSimilarity"]);
        Assert.Equal("150", updatedByKey["DuplicateDetection.MaxDistanceMeters"]);

        // Persisted (fresh read) and the change was audited.
        var persisted = await (await client.GetAsync("/api/v1/admin/settings", token)).ExpectAsync<List<SystemSettingDto>>(HttpStatusCode.OK);
        Assert.Equal("2", persisted.Single(setting => setting.Key == "Issues.MaxImagesPerIssue").Value);
        var auditLogs = await (await client.GetAsync("/api/v1/admin/audit-logs?action=admin.settings_updated", token)).ExpectAsync<PagedResult<AuditLogDto>>(HttpStatusCode.OK);
        var entry = auditLogs.Items.First();
        Assert.False(string.IsNullOrWhiteSpace(entry.UserName));
        Assert.Equal(admin.User.Id, entry.UserId);
        Assert.Equal("SystemSetting", entry.EntityType);
        Assert.Contains("Issues.MaxImagesPerIssue", entry.Details);

        // --- The new limit is enforced by the image upload business rule --------------------
        var category = (await client.GetCategoriesAsync(token))[0];
        var citizen = await client.RegisterAsync(TestApi.UniqueEmail("settings"));
        var createIssue = await client.PostJsonAsync("/api/v1/issues", new
        {
            title = "Setting enforcement check on Park Street",
            description = "This report exists only to verify that the configured maximum number of images is enforced by the API.",
            categoryId = category.Id,
            priority = "Low",
            latitude = 6.8991,
            longitude = 79.8991,
            address = "Park Street, Colombo 02"
        }, citizen.AccessToken);
        var issueId = (await createIssue.ExpectAsync<CreateIssueResult>(HttpStatusCode.Created)).Issue.Id;

        using (var form = TestApi.CreateFileForm(
                   ("one.png", "image/png", TestApi.ImageBytes.Png()),
                   ("two.png", "image/png", TestApi.ImageBytes.Png()),
                   ("three.png", "image/png", TestApi.ImageBytes.Png())))
        {
            var multipart = await client.PostMultipartAsync($"/api/v1/issues/{issueId}/images", form, citizen.AccessToken);
            await multipart.ExpectProblemAsync(HttpStatusCode.BadRequest, "at most 2 images");
        }

        using (var form = TestApi.CreateFileForm(
                   ("one.png", "image/png", TestApi.ImageBytes.Png()),
                   ("two.png", "image/png", TestApi.ImageBytes.Png())))
        {
            var multipart = await client.PostMultipartAsync($"/api/v1/issues/{issueId}/images", form, citizen.AccessToken);
            var detail = await multipart.ExpectAsync<IssueDetailDto>(HttpStatusCode.OK);
            Assert.Equal(2, detail.Images.Count);
        }

        // Restore the defaults so this test leaves the shared system settings as it found them.
        var restore = await client.PutJsonAsync("/api/v1/admin/settings", new
        {
            values = new object[]
            {
                new { key = "Issues.MaxImagesPerIssue", value = "5" },
                new { key = "Issues.ReopenWindowDays", value = "14" },
                new { key = "DuplicateDetection.MinTextSimilarity", value = "0.45" }
            }
        }, token);
        await restore.ExpectAsync<List<SystemSettingDto>>(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Audit_logs_record_sensitive_actions_and_support_filters_pagination_and_action_list()
    {
        var actors = await WorkflowActors.CreateAsync(factory);
        var client = actors.Client;
        var suffix = Suffix();

        var department = await client.CreateDepartmentAsync(actors.Admin.AccessToken, $"Audit Unit {suffix}", $"AUD{suffix}");

        var created = await actors.ReportIssueAsync(
            actors.Citizen,
            $"Audit trail check on Kandy Road {suffix}",
            "This report exists to verify that issue lifecycle actions are recorded in the administrative audit log.",
            latitude: 6.9501,
            longitude: 79.8701,
            address: "Kandy Road, Colombo 08");
        var issueId = created.Issue.Id;

        await actors.ChangeStatusAsync(issueId, "UnderReview", actors.Manager, "Starting the audit trail test");
        await actors.ChangeStatusAsync(issueId, "Rejected", actors.Manager, "Closing the audit trail test");

        // Filter by action: every returned item matches, and our status change is present with full context.
        var statusLogs = await (await client.GetAsync("/api/v1/admin/audit-logs?action=issue.status_changed&pageSize=100", actors.Admin.AccessToken))
            .ExpectAsync<PagedResult<AuditLogDto>>(HttpStatusCode.OK);
        Assert.NotEmpty(statusLogs.Items);
        Assert.All(statusLogs.Items, log => Assert.Equal("issue.status_changed", log.Action));
        var underReviewEntry = Assert.Single(statusLogs.Items, log => log.EntityId == issueId && log.Details.Contains("Submitted -> UnderReview", StringComparison.Ordinal));
        Assert.Equal("Issue", underReviewEntry.EntityType);
        Assert.Equal("Maya Manager", underReviewEntry.UserName);
        Assert.Equal(actors.Manager.User.Id, underReviewEntry.UserId);
        Assert.Contains(created.Issue.ReferenceNumber, underReviewEntry.Details);
        Assert.NotNull(underReviewEntry.CreatedAt);

        // Filter by entity type + search term (the reference number appears in the created and status-changed entries).
        var reference = Uri.EscapeDataString(created.Issue.ReferenceNumber);
        var issueLogs = await (await client.GetAsync($"/api/v1/admin/audit-logs?entityType=Issue&search={reference}&pageSize=100", actors.Admin.AccessToken))
            .ExpectAsync<PagedResult<AuditLogDto>>(HttpStatusCode.OK);
        Assert.Equal(3, issueLogs.TotalCount);
        Assert.All(issueLogs.Items, log => Assert.Equal("Issue", log.EntityType));
        Assert.Contains(issueLogs.Items, log => log.Action == "issue.created" && log.EntityId == issueId);
        Assert.Equal(2, issueLogs.Items.Count(log => log.Action == "issue.status_changed" && log.EntityId == issueId));
        // Newest first.
        Assert.Equal(issueLogs.Items.OrderByDescending(log => log.CreatedAt).ThenByDescending(log => log.Id).Select(log => log.Id), issueLogs.Items.Select(log => log.Id));

        // Search by actor name finds the manager's actions.
        var byActor = await (await client.GetAsync("/api/v1/admin/audit-logs?search=Maya%20Manager&action=issue.status_changed&pageSize=100", actors.Admin.AccessToken))
            .ExpectAsync<PagedResult<AuditLogDto>>(HttpStatusCode.OK);
        Assert.Contains(byActor.Items, log => log.EntityId == issueId);

        // Search by department name finds the creation entry.
        var departmentLogs = await (await client.GetAsync($"/api/v1/admin/audit-logs?search={Uri.EscapeDataString(suffix)}&action=admin.department_created", actors.Admin.AccessToken))
            .ExpectAsync<PagedResult<AuditLogDto>>(HttpStatusCode.OK);
        var departmentEntry = Assert.Single(departmentLogs.Items);
        Assert.Equal("Department", departmentEntry.EntityType);
        Assert.Equal(department.Id, departmentEntry.EntityId);
        Assert.Contains(department.Name, departmentEntry.Details);

        // Pagination metadata.
        var firstPage = await (await client.GetAsync($"/api/v1/admin/audit-logs?entityType=Issue&search={reference}&page=1&pageSize=2", actors.Admin.AccessToken))
            .ExpectAsync<PagedResult<AuditLogDto>>(HttpStatusCode.OK);
        Assert.Equal(3, firstPage.TotalCount);
        Assert.Equal(2, firstPage.TotalPages);
        Assert.Equal(2, firstPage.Items.Count);
        Assert.True(firstPage.HasNextPage);
        Assert.False(firstPage.HasPreviousPage);
        var secondPage = await (await client.GetAsync($"/api/v1/admin/audit-logs?entityType=Issue&search={reference}&page=2&pageSize=2", actors.Admin.AccessToken))
            .ExpectAsync<PagedResult<AuditLogDto>>(HttpStatusCode.OK);
        var lastItem = Assert.Single(secondPage.Items);
        Assert.Equal("issue.created", lastItem.Action);
        Assert.Equal(actors.Citizen.User.Id, lastItem.UserId);
        Assert.False(secondPage.HasNextPage);
        Assert.True(secondPage.HasPreviousPage);

        // Date filters exclude everything outside the range.
        var future = DateTime.UtcNow.AddDays(2).ToString("O");
        var futureLogs = await (await client.GetAsync($"/api/v1/admin/audit-logs?from={Uri.EscapeDataString(future)}", actors.Admin.AccessToken))
            .ExpectAsync<PagedResult<AuditLogDto>>(HttpStatusCode.OK);
        Assert.Equal(0, futureLogs.TotalCount);
        Assert.Empty(futureLogs.Items);

        // Distinct action list for filter dropdowns.
        var actions = await (await client.GetAsync("/api/v1/admin/audit-logs/actions", actors.Admin.AccessToken)).ExpectAsync<List<string>>(HttpStatusCode.OK);
        Assert.Contains("issue.created", actions);
        Assert.Contains("issue.status_changed", actions);
        Assert.Contains("admin.department_created", actions);
        Assert.Equal(actions.OrderBy(action => action, StringComparer.Ordinal), actions);
        Assert.Equal(actions.Distinct(StringComparer.Ordinal), actions);
    }
}
