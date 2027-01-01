using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using CivicPulse.Application.Common.Interfaces;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CivicPulse.Infrastructure.Email;

/// <summary>
/// Sends transactional email through Resend's HTTPS API (https://resend.com). Managed platforms such as Railway's
/// free plan block outbound SMTP ports, so an HTTPS API is used whenever <c>Email:Resend:ApiKey</c> is configured.
/// If no API key is present the reset link is logged only in the Development environment.
/// </summary>
public sealed class ResendEmailService(
    IOptions<EmailOptions> options,
    IHostEnvironment environment,
    ILogger<ResendEmailService> logger,
    HttpClient? httpClient = null) : IEmailService
{
    private static readonly HttpClient SharedHttpClient = new() { Timeout = TimeSpan.FromSeconds(15) };
    private readonly HttpClient _httpClient = httpClient ?? SharedHttpClient;

    public async Task<bool> SendPasswordResetAsync(string toEmail, string displayName, string resetLink, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.Resend.ApiKey))
        {
            PasswordResetEmail.LogDeliveryUnavailable(logger, environment, toEmail, resetLink);
            return false;
        }

        var endpoint = string.IsNullOrWhiteSpace(settings.Resend.ApiUrl)
            ? "https://api.resend.com/emails"
            : settings.Resend.ApiUrl;
        var payload = new ResendEmailRequest(
            $"{settings.FromName} <{settings.FromAddress}>",
            [toEmail],
            PasswordResetEmail.Subject,
            PasswordResetEmail.BuildText(displayName, resetLink),
            PasswordResetEmail.BuildHtml(displayName, resetLink));

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.Resend.ApiKey);
        request.Content = JsonContent.Create(payload);

        try
        {
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return true;
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            logger.LogError(
                "Resend rejected the password reset email for {Email} with HTTP {StatusCode}: {ResponseBody}",
                toEmail,
                (int)response.StatusCode,
                body.Length > 500 ? body[..500] : body);
            return false;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // Network or provider failures must not turn the forgot-password request into a 500 response.
            logger.LogError(exception, "Resend delivery of the password reset email for {Email} failed.", toEmail);
            return false;
        }
    }

    private sealed record ResendEmailRequest(
        [property: JsonPropertyName("from")] string From,
        [property: JsonPropertyName("to")] IReadOnlyList<string> To,
        [property: JsonPropertyName("subject")] string Subject,
        [property: JsonPropertyName("text")] string Text,
        [property: JsonPropertyName("html")] string Html);
}
