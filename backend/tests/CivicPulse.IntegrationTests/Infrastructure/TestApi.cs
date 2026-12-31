using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CivicPulse.Application.Dtos;

namespace CivicPulse.IntegrationTests.Infrastructure;

/// <summary>Session returned by register/login: access token plus the raw refresh token from the HttpOnly cookie.</summary>
public sealed record AuthSession(string AccessToken, string RefreshToken, UserProfileDto User);

/// <summary>Small typed HTTP facade used by the integration tests.</summary>
public static class TestApi
{
    public const string DefaultPassword = "Cit1zen#Pass!2026";

    public static readonly JsonSerializerOptions Json = CreateJsonOptions();

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }

    public static HttpClient CreateApiClient(this CivicPulseApiFactory factory, bool handleCookies = false)
    {
        var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            HandleCookies = handleCookies,
            AllowAutoRedirect = false
        });
        return client;
    }

    public static async Task<HttpResponseMessage> PostJsonAsync(this HttpClient client, string url, object? body = null, string? bearer = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: Json);
        }

        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        return await client.SendAsync(request);
    }

    public static async Task<HttpResponseMessage> PutJsonAsync(this HttpClient client, string url, object? body = null, string? bearer = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: Json);
        }

        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        return await client.SendAsync(request);
    }

    /// <summary>Posts a multipart form (used by the evidence-image upload endpoint, which expects the field name "files").</summary>
    public static async Task<HttpResponseMessage> PostMultipartAsync(
        this HttpClient client,
        string url,
        MultipartFormDataContent form,
        string? bearer = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = form };
        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        return await client.SendAsync(request);
    }

    public static MultipartFormDataContent CreateFileForm(params (string FileName, string ContentType, byte[] Bytes)[] files)
    {
        var form = new MultipartFormDataContent();
        foreach (var file in files)
        {
            var content = new ByteArrayContent(file.Bytes);
            content.Headers.ContentType = new MediaTypeHeaderValue(file.ContentType);
            form.Add(content, "files", file.FileName);
        }

        return form;
    }

    /// <summary>Minimal byte payloads carrying a genuine image signature (the API validates magic bytes, type and extension).</summary>
    public static class ImageBytes
    {
        public static byte[] Png() => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52];

        public static byte[] Jpeg() => [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01];

        public static byte[] Webp() => [0x52, 0x49, 0x46, 0x46, 0x24, 0x00, 0x00, 0x00, 0x57, 0x45, 0x42, 0x50, 0x56, 0x50, 0x38];

        public static byte[] PlainText() => System.Text.Encoding.UTF8.GetBytes("this is definitely not an image payload");
    }

    public static async Task<HttpResponseMessage> GetAsync(this HttpClient client, string url, string? bearer = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        return await client.SendAsync(request);
    }

    public static async Task<T> ReadAsync<T>(this HttpResponseMessage response)
    {
        var payload = await response.Content.ReadAsStringAsync();
        var value = JsonSerializer.Deserialize<T>(payload, Json);
        return value ?? throw new InvalidOperationException($"Response body could not be deserialized as {typeof(T).Name}: {payload}");
    }

    /// <summary>Asserts the status code and returns the deserialized body, including the response text on mismatch.</summary>
    public static async Task<T> ExpectAsync<T>(this HttpResponseMessage response, HttpStatusCode expected)
    {
        var payload = await response.Content.ReadAsStringAsync();
        Assert.True(
            response.StatusCode == expected,
            $"Expected {(int)expected} {expected} but got {(int)response.StatusCode} {response.StatusCode}. Body: {payload}");
        return JsonSerializer.Deserialize<T>(payload, Json)
               ?? throw new InvalidOperationException($"Response body could not be deserialized as {typeof(T).Name}: {payload}");
    }

    public static async Task<JsonElement> ExpectJsonAsync(this HttpResponseMessage response, HttpStatusCode expected)
    {
        var payload = await response.Content.ReadAsStringAsync();
        Assert.True(
            response.StatusCode == expected,
            $"Expected {(int)expected} {expected} but got {(int)response.StatusCode} {response.StatusCode}. Body: {payload}");
        using var document = JsonDocument.Parse(payload);
        return document.RootElement.Clone();
    }

    public static async Task<JsonElement> ExpectProblemAsync(this HttpResponseMessage response, HttpStatusCode expected, string? titleContains = null)
    {
        var payload = await response.Content.ReadAsStringAsync();
        Assert.True(
            response.StatusCode == expected,
            $"Expected {(int)expected} {expected} but got {(int)response.StatusCode} {response.StatusCode}. Body: {payload}");
        Assert.StartsWith("application/problem+json", response.Content.Headers.ContentType?.MediaType ?? string.Empty, StringComparison.OrdinalIgnoreCase);

        using var document = JsonDocument.Parse(payload);
        var root = document.RootElement.Clone();
        Assert.Equal((int)expected, root.GetProperty("status").GetInt32());
        Assert.True(root.TryGetProperty("traceId", out _), "ProblemDetails must include a traceId.");
        Assert.False(root.TryGetProperty("stackTrace", out _), "ProblemDetails must never leak stack traces.");

        if (titleContains is not null)
        {
            var text = root.GetProperty("title").GetString() ?? string.Empty;
            var detail = root.TryGetProperty("detail", out var detailElement) ? detailElement.GetString() ?? string.Empty : string.Empty;
            Assert.True(
                text.Contains(titleContains, StringComparison.OrdinalIgnoreCase) || detail.Contains(titleContains, StringComparison.OrdinalIgnoreCase),
                $"Expected problem title/detail to contain '{titleContains}' but got title '{text}', detail '{detail}'.");
        }

        return root;
    }

    public static string? ExtractRefreshToken(this HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var setCookies))
        {
            return null;
        }

        foreach (var header in setCookies)
        {
            var firstSegment = header.Split(';', 2)[0];
            var separator = firstSegment.IndexOf('=');
            if (separator <= 0)
            {
                continue;
            }

            var name = firstSegment[..separator].Trim();
            if (!string.Equals(name, "civicpulse_rt", StringComparison.Ordinal))
            {
                continue;
            }

            var value = Uri.UnescapeDataString(firstSegment[(separator + 1)..]);
            if (!string.IsNullOrEmpty(value))
            {
                return value;
            }
        }

        return null;
    }

    public static string? ExtractCookieHeader(this HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var setCookies))
        {
            return null;
        }

        return setCookies.FirstOrDefault(header => header.StartsWith("civicpulse_rt=", StringComparison.Ordinal))?.Split(';', 2)[0];
    }

    public static async Task<AuthSession> RegisterAsync(
        this HttpClient client,
        string email,
        string password = DefaultPassword,
        string firstName = "Test",
        string lastName = "Citizen")
    {
        var response = await client.PostJsonAsync("/api/v1/auth/register", new
        {
            firstName,
            lastName,
            email,
            password
        });
        var body = await response.ExpectAsync<AuthResponse>(HttpStatusCode.Created);
        var refreshToken = response.ExtractRefreshToken();
        Assert.False(string.IsNullOrWhiteSpace(refreshToken), "Register must set the HttpOnly refresh cookie.");
        return new AuthSession(body.AccessToken, refreshToken!, body.User);
    }

    public static async Task<AuthSession> LoginAsync(this HttpClient client, string email, string password = DefaultPassword)
    {
        var response = await client.PostJsonAsync("/api/v1/auth/login", new { email, password });
        var body = await response.ExpectAsync<AuthResponse>(HttpStatusCode.OK);
        var refreshToken = response.ExtractRefreshToken();
        Assert.False(string.IsNullOrWhiteSpace(refreshToken), "Login must set the HttpOnly refresh cookie.");
        return new AuthSession(body.AccessToken, refreshToken!, body.User);
    }

    public static async Task<AuthSession> LoginAdminAsync(this HttpClient client) =>
        await client.LoginAsync(CivicPulseApiFactory.AdminEmail, CivicPulseApiFactory.AdminPassword);

    public static string UniqueEmail(string prefix) => $"{prefix}.{Guid.NewGuid():N}@civicpulse.test";

    public static async Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync(this HttpClient client, string? bearer = null)
    {
        var response = await client.GetAsync("/api/v1/categories", bearer);
        return await response.ExpectAsync<List<CategoryDto>>(HttpStatusCode.OK);
    }

    public static async Task<IReadOnlyList<DepartmentDto>> GetDepartmentsAsync(this HttpClient client, string? bearer = null)
    {
        var response = await client.GetAsync("/api/v1/departments", bearer);
        return await response.ExpectAsync<List<DepartmentDto>>(HttpStatusCode.OK);
    }

    public static async Task<AdminUserDto> CreateUserAsync(
        this HttpClient adminClient,
        string bearer,
        string email,
        string role,
        Guid? departmentId = null,
        string password = DefaultPassword,
        string firstName = "Seed",
        string lastName = "User")
    {
        var response = await adminClient.PostJsonAsync("/api/v1/admin/users", new
        {
            firstName,
            lastName,
            email,
            password,
            role,
            departmentId
        }, bearer);
        return await response.ExpectAsync<AdminUserDto>(HttpStatusCode.Created);
    }

    public static async Task<DepartmentDto> CreateDepartmentAsync(this HttpClient adminClient, string bearer, string name, string code)
    {
        var response = await adminClient.PostJsonAsync("/api/v1/admin/departments", new
        {
            name,
            code,
            description = $"{name} department used by tests.",
            contactEmail = $"{code.ToLowerInvariant()}@civicpulse.test",
            contactPhone = "+94 11 000 0000"
        }, bearer);
        return await response.ExpectAsync<DepartmentDto>(HttpStatusCode.Created);
    }
}
