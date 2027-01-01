using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using CivicPulse.Infrastructure.Email;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CivicPulse.IntegrationTests;

public sealed class EmailServiceTests
{
    [Fact]
    public async Task ResendEmailService_posts_password_reset_to_https_api_and_returns_true_on_success()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK, """{"id":"email_123"}""");
        using var httpClient = new HttpClient(handler);
        var service = CreateService(apiKey: "re_test_key", environmentName: Environments.Production, httpClient: httpClient);

        var sent = await service.SendPasswordResetAsync(
            "nimali@example.com",
            "Nimali Perera",
            "https://civicpulse.example/reset-password?email=nimali%40example.com&token=abc123",
            CancellationToken.None);

        Assert.True(sent);
        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.Equal("https://api.resend.com/emails", handler.RequestUri?.ToString());
        Assert.Equal("Bearer", handler.Authorization?.Scheme);
        Assert.Equal("re_test_key", handler.Authorization?.Parameter);

        using var payload = JsonDocument.Parse(handler.RequestBody!);
        var root = payload.RootElement;
        Assert.Equal("CivicPulse <no-reply@civicpulse.test>", root.GetProperty("from").GetString());
        Assert.Equal("nimali@example.com", root.GetProperty("to")[0].GetString());
        Assert.Equal("Reset your CivicPulse password", root.GetProperty("subject").GetString());
        Assert.Contains("https://civicpulse.example/reset-password?", root.GetProperty("text").GetString(), StringComparison.Ordinal);
        Assert.Contains("https://civicpulse.example/reset-password?", root.GetProperty("html").GetString(), StringComparison.Ordinal);
        Assert.Contains("Nimali Perera", root.GetProperty("text").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ResendEmailService_returns_false_when_the_api_rejects_the_message()
    {
        var handler = new RecordingHandler(HttpStatusCode.UnprocessableEntity, """{"message":"Domain not verified"}""");
        using var httpClient = new HttpClient(handler);
        var service = CreateService(apiKey: "re_test_key", environmentName: Environments.Production, httpClient: httpClient);

        var sent = await service.SendPasswordResetAsync(
            "nimali@example.com",
            "Nimali Perera",
            "https://civicpulse.example/reset-password?token=abc123",
            CancellationToken.None);

        Assert.False(sent);
    }

    [Fact]
    public async Task ResendEmailService_returns_false_without_an_api_key_and_skips_the_http_call()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK, """{"id":"unused"}""");
        using var httpClient = new HttpClient(handler);
        var service = CreateService(apiKey: null, environmentName: Environments.Production, httpClient: httpClient);

        var sent = await service.SendPasswordResetAsync(
            "nimali@example.com",
            "Nimali Perera",
            "https://civicpulse.example/reset-password?token=abc123",
            CancellationToken.None);

        Assert.False(sent);
        Assert.Equal(0, handler.CallCount);
    }

    private static ResendEmailService CreateService(
        string? apiKey,
        string environmentName,
        HttpClient httpClient)
    {
        var options = Options.Create(new EmailOptions
        {
            FromAddress = "no-reply@civicpulse.test",
            FromName = "CivicPulse",
            Resend = new ResendEmailOptions
            {
                ApiKey = apiKey,
                ApiUrl = "https://api.resend.com/emails"
            }
        });

        return new ResendEmailService(
            options,
            new TestHostEnvironment(environmentName),
            NullLogger<ResendEmailService>.Instance,
            httpClient);
    }

    private sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;

        public string ApplicationName { get; set; } = "CivicPulse.Tests";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class RecordingHandler(HttpStatusCode statusCode, string responseBody) : HttpMessageHandler
    {
        public int CallCount { get; private set; }

        public HttpMethod? Method { get; private set; }

        public Uri? RequestUri { get; private set; }

        public AuthenticationHeaderValue? Authorization { get; private set; }

        public string? RequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            Method = request.Method;
            RequestUri = request.RequestUri;
            Authorization = request.Headers.Authorization;
            RequestBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(responseBody, Encoding.UTF8, "application/json")
            };
        }
    }
}
