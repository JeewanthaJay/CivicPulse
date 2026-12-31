using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using CivicPulse.IntegrationTests.Infrastructure;

namespace CivicPulse.IntegrationTests;

public sealed class PlatformSecurityTests(CivicPulseApiFactory factory) : IClassFixture<CivicPulseApiFactory>
{
    [Fact]
    public async Task Health_endpoint_reports_database_status_without_authentication()
    {
        using var client = factory.CreateApiClient();

        var response = await client.GetAsync("/health");
        var body = await response.ExpectAsync<JsonElement>(HttpStatusCode.OK);

        Assert.Equal("Healthy", body.GetProperty("status").GetString());
        var checks = body.GetProperty("checks");
        var database = Assert.Single(checks.EnumerateArray(), check => check.GetProperty("name").GetString() == "database");
        Assert.Equal("Healthy", database.GetProperty("status").GetString());
        Assert.True(body.GetProperty("duration").GetDouble() >= 0);
        Assert.False(response.Headers.Contains("Server"));
        // The health payload exposes only aggregate statuses, never connection strings or exception messages.
        var raw = body.GetRawText();
        Assert.DoesNotContain("ConnectionStrings", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Password", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("exception", raw, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Security_headers_and_no_store_are_applied_consistently()
    {
        using var client = factory.CreateApiClient();
        var admin = await client.LoginAdminAsync();

        var responses = new List<HttpResponseMessage>
        {
            await client.GetAsync("/health"),
            await client.GetAsync("/api/v1/categories", admin.AccessToken),
            await client.GetAsync("/api/v1/auth/me"),
            await client.GetAsync("/api/v1/issues?page=1&pageSize=1", admin.AccessToken),
            await client.PostJsonAsync("/api/v1/auth/login", new { email = "nobody@civicpulse.test", password = "Wrong#Passw0rd!1" }),
            await client.PostJsonAsync("/api/v1/issues/check-duplicates", new { categoryId = Guid.Empty, latitude = 6.9, longitude = 79.8, title = "x", description = "y" })
        };

        foreach (var response in responses)
        {
            Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
            Assert.Equal("DENY", Assert.Single(response.Headers.GetValues("X-Frame-Options")));
            Assert.Equal("no-referrer", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
            Assert.Contains("camera=()", Assert.Single(response.Headers.GetValues("Permissions-Policy")));
            Assert.Equal("same-origin", Assert.Single(response.Headers.GetValues("Cross-Origin-Resource-Policy")));
        }

        // Every /api response (success or problem) is non-cacheable.
        foreach (var response in responses.Where(r => r.RequestMessage?.RequestUri?.AbsolutePath.StartsWith("/api", StringComparison.Ordinal) == true))
        {
            Assert.True(response.Headers.CacheControl?.NoStore, $"Expected Cache-Control: no-store on {response.RequestMessage?.RequestUri}.");
        }

        // Unauthenticated API requests still receive security headers on the generated 401 ProblemDetails.
        var unauthorized = responses[2];
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        Assert.StartsWith("application/problem+json", unauthorized.Content.Headers.ContentType?.MediaType);
        Assert.False(unauthorized.Headers.Contains("Server"));
    }

    [Fact]
    public async Task Cors_allows_only_configured_origins_and_permits_credentials()
    {
        using var client = factory.CreateApiClient();
        const string allowedOrigin = "http://localhost:5173";
        const string secondAllowedOrigin = "https://client.civicpulse.test";
        const string disallowedOrigin = "https://evil.example";

        // --- Preflight from an allowed origin -------------------------------------------------
        using (var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/v1/issues"))
        {
            preflight.Headers.Add("Origin", allowedOrigin);
            preflight.Headers.Add("Access-Control-Request-Method", "POST");
            preflight.Headers.Add("Access-Control-Request-Headers", "authorization,content-type");
            var response = await client.SendAsync(preflight);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            Assert.Equal(allowedOrigin, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
            Assert.Equal("true", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Credentials")));
            Assert.Contains("POST", string.Join(',', response.Headers.GetValues("Access-Control-Allow-Methods")));
            Assert.Contains("authorization", string.Join(',', response.Headers.GetValues("Access-Control-Allow-Headers")), StringComparison.OrdinalIgnoreCase);
            Assert.Contains("content-type", string.Join(',', response.Headers.GetValues("Access-Control-Allow-Headers")), StringComparison.OrdinalIgnoreCase);
        }

        // The second configured origin is allowed as well.
        using (var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/v1/auth/login"))
        {
            preflight.Headers.Add("Origin", secondAllowedOrigin);
            preflight.Headers.Add("Access-Control-Request-Method", "POST");
            preflight.Headers.Add("Access-Control-Request-Headers", "content-type");
            var response = await client.SendAsync(preflight);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            Assert.Equal(secondAllowedOrigin, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
        }

        // --- Preflight from a disallowed origin is rejected without CORS approval --------------
        using (var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/v1/issues"))
        {
            preflight.Headers.Add("Origin", disallowedOrigin);
            preflight.Headers.Add("Access-Control-Request-Method", "POST");
            preflight.Headers.Add("Access-Control-Request-Headers", "authorization,content-type");
            var response = await client.SendAsync(preflight);
            Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
            Assert.False(response.Headers.Contains("Access-Control-Allow-Credentials"));
        }

        // --- Actual requests reflect the same allow-list ---------------------------------------
        using (var allowed = new HttpRequestMessage(HttpMethod.Get, "/health"))
        {
            allowed.Headers.Add("Origin", allowedOrigin);
            var response = await client.SendAsync(allowed);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(allowedOrigin, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
            Assert.Equal("true", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Credentials")));
        }

        using (var disallowed = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me"))
        {
            disallowed.Headers.Add("Origin", disallowedOrigin);
            var response = await client.SendAsync(disallowed);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
        }
    }

    [Fact]
    public async Task Invalid_api_versions_and_unknown_routes_do_not_fall_through_to_success()
    {
        using var client = factory.CreateApiClient();
        var admin = await client.LoginAdminAsync();

        // Only /api/v1 is versioned; unversioned or unknown versions are not silently mapped to v1.
        // Framework-generated 404/405/415 responses share the ProblemDetails envelope with API errors.
        await (await client.GetAsync("/api/categories", admin.AccessToken)).ExpectProblemAsync(HttpStatusCode.NotFound);
        await (await client.GetAsync("/api/v2/categories", admin.AccessToken)).ExpectProblemAsync(HttpStatusCode.NotFound);
        await (await client.GetAsync("/api/v1/does-not-exist", admin.AccessToken)).ExpectProblemAsync(HttpStatusCode.NotFound);

        // A route with a malformed identifier does not match the guid route constraint.
        await (await client.GetAsync("/api/v1/issues/not-a-guid", admin.AccessToken)).ExpectProblemAsync(HttpStatusCode.NotFound);

        // A known route called with the wrong verb is a 405 ProblemDetails that still advertises the allowed verb.
        using var deleteRequest = new HttpRequestMessage(HttpMethod.Delete, "/api/v1/categories");
        deleteRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", admin.AccessToken);
        var wrongMethod = await client.SendAsync(deleteRequest);
        await wrongMethod.ExpectProblemAsync(HttpStatusCode.MethodNotAllowed);
        Assert.Contains("GET", string.Join(',', wrongMethod.Content.Headers.Allow));

        // An unsupported request content type is a 415 ProblemDetails.
        using (var wrongMediaType = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = new StringContent("email=a@b.c", System.Text.Encoding.UTF8, "text/plain")
        })
        {
            var response = await client.SendAsync(wrongMediaType);
            var problem = await response.ExpectProblemAsync(HttpStatusCode.UnsupportedMediaType);
            Assert.Equal("https://httpstatuses.io/415", problem.GetProperty("type").GetString());
        }

        // Malformed JSON is reported as a client error ProblemDetails, not a server error.
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = new StringContent("{ this is not valid json", System.Text.Encoding.UTF8, "application/json")
        };
        var malformed = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
        var payload = await malformed.Content.ReadAsStringAsync();
        Assert.DoesNotContain("System.Text.Json", payload, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("stackTrace", payload, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SignalR_notification_hub_requires_a_token_and_accepts_it_from_the_access_token_query_for_negotiation()
    {
        using var client = factory.CreateApiClient();
        var admin = await client.LoginAdminAsync();

        // Anonymous negotiate is rejected with ProblemDetails.
        await (await client.PostAsync("/hubs/notifications/negotiate?negotiateVersion=1", null))
            .ExpectProblemAsync(HttpStatusCode.Unauthorized);

        // A token in the query string is honoured only on the hub path.
        var viaQuery = await client.PostAsync($"/hubs/notifications/negotiate?negotiateVersion=1&access_token={Uri.EscapeDataString(admin.AccessToken)}", null);
        var negotiated = await viaQuery.ExpectAsync<JsonElement>(HttpStatusCode.OK);
        Assert.False(string.IsNullOrWhiteSpace(negotiated.GetProperty("connectionToken").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(negotiated.GetProperty("connectionId").GetString()));
        Assert.True(negotiated.GetProperty("availableTransports").GetArrayLength() > 0);

        // A valid token on an ordinary API endpoint is never accepted from the query string.
        await (await client.GetAsync($"/api/v1/auth/me?access_token={Uri.EscapeDataString(admin.AccessToken)}"))
            .ExpectProblemAsync(HttpStatusCode.Unauthorized);

        // An invalid token on the hub is rejected too.
        await (await client.PostAsync("/hubs/notifications/negotiate?negotiateVersion=1&access_token=not-a-real-token", null))
            .ExpectProblemAsync(HttpStatusCode.Unauthorized);

        // Standard bearer header works on negotiate as well.
        using var request = new HttpRequestMessage(HttpMethod.Post, "/hubs/notifications/negotiate?negotiateVersion=1");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", admin.AccessToken);
        var viaHeader = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, viaHeader.StatusCode);
    }
}

public sealed class ProductionHostTests(ProductionApiFactory factory) : IClassFixture<ProductionApiFactory>
{
    [Fact]
    public async Task Production_disables_swagger_and_never_exposes_password_reset_links()
    {
        using var client = factory.CreateApiClient();
        var admin = await client.LoginAdminAsync();

        // Swagger is a development-only surface.
        await (await client.GetAsync("/swagger/v1/swagger.json")).ExpectProblemAsync(HttpStatusCode.NotFound);
        await (await client.GetAsync("/swagger/index.html")).ExpectProblemAsync(HttpStatusCode.NotFound);
        // The API itself works normally in Production.
        var categories = await client.GetCategoriesAsync(admin.AccessToken);
        Assert.True(categories.Count >= 7);

        // Forgot password returns the same generic message for known and unknown emails...
        var knownEmail = TestApi.UniqueEmail("prodreset");
        var citizen = await client.RegisterAsync(knownEmail);
        Assert.Equal("Citizen", citizen.User.Role);

        var known = await client.PostJsonAsync("/api/v1/auth/forgot-password", new { email = knownEmail });
        var knownBody = await known.ExpectAsync<JsonElement>(HttpStatusCode.OK);
        var knownMessage = knownBody.GetProperty("message").GetString();
        Assert.False(string.IsNullOrWhiteSpace(knownMessage));
        // ...but in Production the reset link is never placed in the API response.
        Assert.False(knownBody.TryGetProperty("resetLink", out _), "Production must never return reset links in API responses.");
        Assert.DoesNotContain("token", knownBody.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("reset-password", knownBody.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("http://", knownBody.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("https://", knownBody.GetRawText(), StringComparison.OrdinalIgnoreCase);

        var unknown = await client.PostJsonAsync("/api/v1/auth/forgot-password", new { email = "never-registered@civicpulse.test" });
        var unknownBody = await unknown.ExpectAsync<JsonElement>(HttpStatusCode.OK);
        Assert.Equal(knownMessage, unknownBody.GetProperty("message").GetString());
        Assert.False(unknownBody.TryGetProperty("resetLink", out _));

        // Email delivery is not configured in this environment, yet the request still succeeds without leaking internals.
        await (await client.PostJsonAsync("/api/v1/auth/forgot-password", new { email = "not-an-email" }))
            .ExpectProblemAsync(HttpStatusCode.BadRequest, "Validation");

        // Security headers remain active in Production responses.
        var health = await client.GetAsync("/health");
        Assert.Equal("nosniff", Assert.Single(health.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("DENY", Assert.Single(health.Headers.GetValues("X-Frame-Options")));
    }
}

public sealed class RateLimitingTests(RateLimitedApiFactory factory) : IClassFixture<RateLimitedApiFactory>
{
    [Fact]
    public async Task Auth_endpoints_enforce_a_per_client_rate_limit_with_problem_details_429()
    {
        using var client = factory.CreateApiClient();
        var admin = await client.LoginAdminAsync(); // permit 1 of 3

        // Permits 2 and 3 are consumed by failed sign-in attempts, which still return the generic 401.
        await (await client.PostJsonAsync("/api/v1/auth/login", new { email = CivicPulseApiFactory.AdminEmail, password = "Wrong#Passw0rd!1" }))
            .ExpectProblemAsync(HttpStatusCode.Unauthorized);
        await (await client.PostJsonAsync("/api/v1/auth/login", new { email = "nobody@civicpulse.test", password = "Wrong#Passw0rd!1" }))
            .ExpectProblemAsync(HttpStatusCode.Unauthorized);

        // The fourth auth request within the window is rejected regardless of credentials.
        var limited = await client.PostJsonAsync("/api/v1/auth/login", new { email = CivicPulseApiFactory.AdminEmail, password = CivicPulseApiFactory.AdminPassword });
        var problem = await limited.ExpectProblemAsync(HttpStatusCode.TooManyRequests, "Too many attempts");
        Assert.Equal("https://httpstatuses.io/429", problem.GetProperty("type").GetString());
        Assert.False(problem.TryGetProperty("stackTrace", out _));

        // Other anonymous auth actions share the same limiter partition.
        await (await client.PostJsonAsync("/api/v1/auth/register", new { firstName = "Rate", lastName = "Limited", email = TestApi.UniqueEmail("ratelimited"), password = TestApi.DefaultPassword }))
            .ExpectProblemAsync(HttpStatusCode.TooManyRequests);
        await (await client.PostJsonAsync("/api/v1/auth/forgot-password", new { email = "someone@civicpulse.test" }))
            .ExpectProblemAsync(HttpStatusCode.TooManyRequests);
        await (await client.PostJsonAsync("/api/v1/auth/refresh", new { refreshToken = "irrelevant" }))
            .ExpectProblemAsync(HttpStatusCode.TooManyRequests);

        // The limiter is scoped to the auth endpoints: the access token obtained before the limit was hit still works,
        // and normal API endpoints plus the health probe are not throttled by it.
        for (var attempt = 0; attempt < 6; attempt++)
        {
            var categories = await client.GetAsync("/api/v1/categories", admin.AccessToken);
            Assert.Equal(HttpStatusCode.OK, categories.StatusCode);
            var health = await client.GetAsync("/health");
            Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        }

        // Authenticated non-auth endpoints such as /auth/me are outside the "auth" limiter as well.
        var me = await client.GetAsync("/api/v1/auth/me", admin.AccessToken);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }
}
