using CivicPulse.Application.Common.Interfaces;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;

namespace CivicPulse.Infrastructure.Email;

public sealed class EmailOptions
{
    public const string SectionName = "Email";

    /// <summary>SMTP host. When empty, email delivery is disabled and reset links are only logged in Development.</summary>
    public string? Host { get; set; }

    public int Port { get; set; } = 587;

    public string? UserName { get; set; }

    public string? Password { get; set; }

    public string FromAddress { get; set; } = "no-reply@civicpulse.local";

    public string FromName { get; set; } = "CivicPulse";

    public bool UseStartTls { get; set; } = true;
}

/// <summary>
/// Sends transactional email through SMTP using MailKit. If no SMTP host is configured the reset link is
/// logged only in the Development environment; production never writes reset links to logs or API responses.
/// </summary>
public sealed class SmtpEmailService(
    IOptions<EmailOptions> options,
    IHostEnvironment environment,
    ILogger<SmtpEmailService> logger) : IEmailService
{
    public async Task<bool> SendPasswordResetAsync(string toEmail, string displayName, string resetLink, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.Host))
        {
            if (environment.IsDevelopment())
            {
                logger.LogWarning(
                    "Email:Host is not configured. Development password reset link for {Email}: {ResetLink}",
                    toEmail,
                    resetLink);
            }
            else
            {
                logger.LogError("Email:Host is not configured; the password reset email for {Email} was not sent.", toEmail);
            }

            return false;
        }

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(settings.FromName, settings.FromAddress));
        message.To.Add(new MailboxAddress(displayName, toEmail));
        message.Subject = "Reset your CivicPulse password";
        message.Body = new BodyBuilder
        {
            TextBody =
                $"Hello {displayName},\n\n" +
                "We received a request to reset your CivicPulse password.\n" +
                $"Open this link to choose a new password (valid for a limited time):\n{resetLink}\n\n" +
                "If you did not request this, you can safely ignore this email.",
            HtmlBody =
                $"<p>Hello {System.Net.WebUtility.HtmlEncode(displayName)},</p>" +
                "<p>We received a request to reset your CivicPulse password.</p>" +
                $"<p><a href=\"{System.Net.WebUtility.HtmlEncode(resetLink)}\">Choose a new password</a></p>" +
                "<p>If you did not request this, you can safely ignore this email.</p>"
        }.ToMessageBody();

        using var client = new SmtpClient();
        await client.ConnectAsync(
            settings.Host,
            settings.Port,
            settings.UseStartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.Auto,
            cancellationToken);

        if (!string.IsNullOrWhiteSpace(settings.UserName))
        {
            await client.AuthenticateAsync(settings.UserName, settings.Password, cancellationToken);
        }

        // MailKit 5 exposes SendAsync(MimeMessage, ...) as an IMailTransport extension method.
        await IMailTransportExtensions.SendAsync(client, message, cancellationToken);
        await client.DisconnectAsync(true, cancellationToken);
        return true;
    }
}
