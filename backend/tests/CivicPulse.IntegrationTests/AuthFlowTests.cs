using System.Net;
using System.Text.Json;
using CivicPulse.Application.Dtos;
using CivicPulse.IntegrationTests.Infrastructure;

namespace CivicPulse.IntegrationTests;

public sealed class AuthFlowTests(CivicPulseApiFactory factory) : IClassFixture<CivicPulseApiFactory>
{
    [Fact]
    public async Task Register_returns_access_token_HttpOnly_cookie_and_never_leaks_refresh_token_in_body()
    {
        using var client = factory.CreateApiClient();
        var email = TestApi.UniqueEmail("register");

        var response = await client.PostJsonAsync("/api/v1/auth/register", new
        {
            firstName = "Nimal",
            lastName = "Perera",
            email,
            password = TestApi.DefaultPassword,
            phoneNumber = "+94 77 123 4567"
        });

        var raw = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(raw);
        var root = document.RootElement;
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("accessToken").GetString()));
        Assert.False(root.TryGetProperty("refreshToken", out _), "The refresh token must only travel in the HttpOnly cookie.");
        Assert.Equal("Citizen", root.GetProperty("user").GetProperty("role").GetString());
        Assert.Equal(email, root.GetProperty("user").GetProperty("email").GetString());

        var setCookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), header => header.StartsWith("civicpulse_rt=", StringComparison.Ordinal));
        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/api/v1/auth", setCookie, StringComparison.OrdinalIgnoreCase);

        var session = new AuthSession(root.GetProperty("accessToken").GetString()!, response.ExtractRefreshToken()!, root.GetProperty("user").Deserialize<UserProfileDto>(TestApi.Json)!);
        var me = await (await client.GetAsync("/api/v1/auth/me", session.AccessToken)).ExpectAsync<UserProfileDto>(HttpStatusCode.OK);
        Assert.Equal(email, me.Email);
        Assert.Equal("Citizen", me.Role);
        Assert.Equal("Nimal Perera", me.FullName);
    }

    [Fact]
    public async Task Register_rejects_duplicate_email_with_409_and_weak_password_with_400_validation_errors()
    {
        using var client = factory.CreateApiClient();
        var email = TestApi.UniqueEmail("duplicate");

        await client.RegisterAsync(email);

        var duplicate = await client.PostJsonAsync("/api/v1/auth/register", new
        {
            firstName = "Another",
            lastName = "Person",
            email,
            password = TestApi.DefaultPassword
        });
        await duplicate.ExpectProblemAsync(HttpStatusCode.Conflict);

        var weak = await client.PostJsonAsync("/api/v1/auth/register", new
        {
            firstName = "Weak",
            lastName = "Password",
            email = TestApi.UniqueEmail("weak"),
            password = "weak"
        });
        var problem = await weak.ExpectProblemAsync(HttpStatusCode.BadRequest, "Validation");
        Assert.True(problem.TryGetProperty("errors", out var errors));
        Assert.True(errors.TryGetProperty("password", out var passwordErrors));
        Assert.NotEmpty(passwordErrors.EnumerateArray());
    }

    [Fact]
    public async Task Login_fails_with_generic_401_for_wrong_password_or_unknown_email()
    {
        using var client = factory.CreateApiClient();
        var email = TestApi.UniqueEmail("login");
        await client.RegisterAsync(email);

        var wrongPassword = await client.PostJsonAsync("/api/v1/auth/login", new { email, password = "Wr0ng#Password!" });
        var wrongProblem = await wrongPassword.ExpectProblemAsync(HttpStatusCode.Unauthorized);
        Assert.DoesNotContain("password is", wrongProblem.GetProperty("detail").GetString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);

        var unknownEmail = await client.PostJsonAsync("/api/v1/auth/login", new { email = TestApi.UniqueEmail("ghost"), password = TestApi.DefaultPassword });
        var unknownProblem = await unknownEmail.ExpectProblemAsync(HttpStatusCode.Unauthorized);
        Assert.Equal(
            wrongProblem.GetProperty("detail").GetString(),
            unknownProblem.GetProperty("detail").GetString());

        var session = await client.LoginAsync(email);
        Assert.Equal("Citizen", session.User.Role);
    }

    [Fact]
    public async Task Refresh_rotates_the_token_and_reusing_a_rotated_token_revokes_the_whole_family()
    {
        using var client = factory.CreateApiClient();
        var email = TestApi.UniqueEmail("refresh");
        var session = await client.RegisterAsync(email);

        // First refresh with the original token succeeds and rotates.
        var firstRefresh = await client.PostJsonAsync("/api/v1/auth/refresh", new { refreshToken = session.RefreshToken });
        var firstBody = await firstRefresh.ExpectAsync<AuthResponse>(HttpStatusCode.OK);
        var rotatedToken = firstRefresh.ExtractRefreshToken();
        Assert.False(string.IsNullOrWhiteSpace(rotatedToken));
        Assert.NotEqual(session.RefreshToken, rotatedToken);
        Assert.Null(firstBody.RefreshToken);

        var me = await client.GetAsync("/api/v1/auth/me", firstBody.AccessToken);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);

        // Presenting the already-rotated token again is treated as theft: 401 and the family is revoked.
        var reuse = await client.PostJsonAsync("/api/v1/auth/refresh", new { refreshToken = session.RefreshToken });
        await reuse.ExpectProblemAsync(HttpStatusCode.Unauthorized);

        // The legitimate rotated token is now revoked as well.
        var afterReuse = await client.PostJsonAsync("/api/v1/auth/refresh", new { refreshToken = rotatedToken });
        await afterReuse.ExpectProblemAsync(HttpStatusCode.Unauthorized);

        // And the user can recover by signing in again.
        await client.LoginAsync(email);
    }

    [Fact]
    public async Task Refresh_can_read_the_HttpOnly_cookie_and_rotates_it_for_an_empty_body()
    {
        using var client = factory.CreateApiClient(handleCookies: true);
        var email = TestApi.UniqueEmail("cookie");
        await client.RegisterAsync(email);

        var refresh = await client.PostJsonAsync("/api/v1/auth/refresh");
        var body = await refresh.ExpectAsync<AuthResponse>(HttpStatusCode.OK);
        Assert.False(string.IsNullOrWhiteSpace(body.AccessToken));

        // The rotated cookie was stored by the handler and works on the next refresh.
        var secondRefresh = await client.PostJsonAsync("/api/v1/auth/refresh");
        Assert.Equal(HttpStatusCode.OK, secondRefresh.StatusCode);

        // Authenticated call still works with the newest access token, and the old one is not needed.
        var me = await client.GetAsync("/api/v1/auth/me", (await secondRefresh.ExpectAsync<AuthResponse>(HttpStatusCode.OK)).AccessToken);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task Refresh_without_any_token_returns_401()
    {
        using var client = factory.CreateApiClient();
        var response = await client.PostJsonAsync("/api/v1/auth/refresh");
        await response.ExpectProblemAsync(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_revokes_the_refresh_family_and_invalidates_existing_access_tokens()
    {
        using var client = factory.CreateApiClient();
        var email = TestApi.UniqueEmail("logout");
        var session = await client.RegisterAsync(email);

        var logout = await client.PostJsonAsync("/api/v1/auth/logout", new { refreshToken = session.RefreshToken }, session.AccessToken);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        var me = await client.GetAsync("/api/v1/auth/me", session.AccessToken);
        await me.ExpectProblemAsync(HttpStatusCode.Unauthorized);

        var refresh = await client.PostJsonAsync("/api/v1/auth/refresh", new { refreshToken = session.RefreshToken });
        await refresh.ExpectProblemAsync(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Change_password_requires_current_password_and_revokes_old_sessions()
    {
        using var client = factory.CreateApiClient();
        var email = TestApi.UniqueEmail("changepw");
        var session = await client.RegisterAsync(email);

        var wrongCurrent = await client.PostJsonAsync("/api/v1/auth/change-password", new
        {
            currentPassword = "Wr0ng#Current1",
            newPassword = "N3w#Password!2026"
        }, session.AccessToken);
        await wrongCurrent.ExpectProblemAsync(HttpStatusCode.BadRequest);

        var samePassword = await client.PostJsonAsync("/api/v1/auth/change-password", new
        {
            currentPassword = TestApi.DefaultPassword,
            newPassword = TestApi.DefaultPassword
        }, session.AccessToken);
        await samePassword.ExpectProblemAsync(HttpStatusCode.BadRequest, "Validation");

        var changed = await client.PostJsonAsync("/api/v1/auth/change-password", new
        {
            currentPassword = TestApi.DefaultPassword,
            newPassword = "N3w#Password!2026"
        }, session.AccessToken);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);

        // Old password and old sessions no longer work.
        var oldLogin = await client.PostJsonAsync("/api/v1/auth/login", new { email, password = TestApi.DefaultPassword });
        await oldLogin.ExpectProblemAsync(HttpStatusCode.Unauthorized);

        var oldRefresh = await client.PostJsonAsync("/api/v1/auth/refresh", new { refreshToken = session.RefreshToken });
        await oldRefresh.ExpectProblemAsync(HttpStatusCode.Unauthorized);

        var oldAccessToken = await client.GetAsync("/api/v1/auth/me", session.AccessToken);
        await oldAccessToken.ExpectProblemAsync(HttpStatusCode.Unauthorized);

        // New password works.
        await client.LoginAsync(email, "N3w#Password!2026");
    }

    [Fact]
    public async Task Forgot_and_reset_password_round_trip_in_development_and_does_not_enumerate_accounts()
    {
        using var client = factory.CreateApiClient();
        var email = TestApi.UniqueEmail("reset");
        await client.RegisterAsync(email);

        var unknown = await client.PostJsonAsync("/api/v1/auth/forgot-password", new { email = TestApi.UniqueEmail("nobody") });
        var unknownJson = await unknown.ExpectJsonAsync(HttpStatusCode.OK);
        // Null properties are omitted from JSON; an unknown email must never receive a reset link.
        Assert.True(!unknownJson.TryGetProperty("resetLink", out var unknownLink) || unknownLink.ValueKind == JsonValueKind.Null);
        Assert.False(string.IsNullOrWhiteSpace(unknownJson.GetProperty("message").GetString()));

        var forgot = await client.PostJsonAsync("/api/v1/auth/forgot-password", new { email });
        var forgotJson = await forgot.ExpectJsonAsync(HttpStatusCode.OK);
        var resetLink = forgotJson.GetProperty("resetLink").GetString();
        Assert.False(string.IsNullOrWhiteSpace(resetLink));
        Assert.StartsWith("http://localhost:5173/reset-password?", resetLink);

        var query = System.Web.HttpUtility.ParseQueryString(new Uri(resetLink!).Query);
        var token = query["token"];
        Assert.False(string.IsNullOrWhiteSpace(token));
        Assert.Equal(email, query["email"]);

        var invalidToken = await client.PostJsonAsync("/api/v1/auth/reset-password", new
        {
            email,
            token = "definitely-not-a-valid-token",
            newPassword = "Res3t#Password!2026"
        });
        await invalidToken.ExpectProblemAsync(HttpStatusCode.BadRequest);

        var reset = await client.PostJsonAsync("/api/v1/auth/reset-password", new
        {
            email,
            token,
            newPassword = "Res3t#Password!2026"
        });
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);

        var oldLogin = await client.PostJsonAsync("/api/v1/auth/login", new { email, password = TestApi.DefaultPassword });
        await oldLogin.ExpectProblemAsync(HttpStatusCode.Unauthorized);
        await client.LoginAsync(email, "Res3t#Password!2026");
    }

    [Fact]
    public async Task Update_profile_persists_names_and_validates_phone_number()
    {
        using var client = factory.CreateApiClient();
        var email = TestApi.UniqueEmail("profile");
        var session = await client.RegisterAsync(email);

        var invalid = await client.PutJsonAsync("/api/v1/auth/profile", new { firstName = "Kasun", lastName = "Silva", phoneNumber = "not-a-phone" }, session.AccessToken);
        await invalid.ExpectProblemAsync(HttpStatusCode.BadRequest, "Validation");

        var updated = await client.PutJsonAsync("/api/v1/auth/profile", new { firstName = "Kasun", lastName = "Silva", phoneNumber = "+94 71 555 0101" }, session.AccessToken);
        var profile = await updated.ExpectAsync<UserProfileDto>(HttpStatusCode.OK);
        Assert.Equal("Kasun Silva", profile.FullName);
        Assert.Equal("+94 71 555 0101", profile.PhoneNumber);

        var me = await (await client.GetAsync("/api/v1/auth/me", session.AccessToken)).ExpectAsync<UserProfileDto>(HttpStatusCode.OK);
        Assert.Equal("Kasun", me.FirstName);
        Assert.Equal("+94 71 555 0101", me.PhoneNumber);
    }

    [Fact]
    public async Task Protected_endpoints_require_a_valid_bearer_token()
    {
        using var client = factory.CreateApiClient();

        await (await client.GetAsync("/api/v1/auth/me")).ExpectProblemAsync(HttpStatusCode.Unauthorized);
        await (await client.GetAsync("/api/v1/issues")).ExpectProblemAsync(HttpStatusCode.Unauthorized);
        await (await client.GetAsync("/api/v1/auth/me", "not.a.real.token")).ExpectProblemAsync(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Deactivated_user_cannot_sign_in_and_existing_tokens_are_rejected()
    {
        using var client = factory.CreateApiClient();
        var admin = await client.LoginAdminAsync();
        var email = TestApi.UniqueEmail("deactivate");
        var user = await client.CreateUserAsync(admin.AccessToken, email, "Citizen");
        var session = await client.LoginAsync(email);

        var update = await client.PutJsonAsync($"/api/v1/admin/users/{user.Id}", new
        {
            firstName = user.FirstName,
            lastName = user.LastName,
            role = "Citizen",
            departmentId = (Guid?)null,
            isActive = false,
            phoneNumber = (string?)null
        }, admin.AccessToken);
        await update.ExpectAsync<AdminUserDto>(HttpStatusCode.OK);

        await (await client.GetAsync("/api/v1/auth/me", session.AccessToken)).ExpectProblemAsync(HttpStatusCode.Unauthorized);
        await (await client.PostJsonAsync("/api/v1/auth/login", new { email, password = TestApi.DefaultPassword }))
            .ExpectProblemAsync(HttpStatusCode.Forbidden);
        await (await client.PostJsonAsync("/api/v1/auth/refresh", new { refreshToken = session.RefreshToken }))
            .ExpectProblemAsync(HttpStatusCode.Unauthorized);
    }
}
