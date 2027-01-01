using CivicPulse.Application.Dtos;

namespace CivicPulse.Application.Common.Interfaces;

public interface IEmailService
{
    /// <summary>
    /// Sends a password-reset email and returns true when the message was accepted by the configured provider
    /// (SMTP server or HTTPS email API). Implementations return false when delivery is not configured or fails;
    /// in Development only, the link is logged so the flow can still be exercised locally.
    /// </summary>
    Task<bool> SendPasswordResetAsync(string toEmail, string displayName, string resetLink, CancellationToken cancellationToken);
}

public interface IFileStorage
{
    /// <summary>Stores a file under a relative path (for example "issues/{id}/{guid}.jpg") and returns the normalised relative path.</summary>
    Task<string> SaveAsync(string relativePath, Stream content, CancellationToken cancellationToken);

    Task DeleteAsync(string relativePath, CancellationToken cancellationToken);
}

public interface IRealtimeNotifier
{
    /// <summary>Pushes a notification to all active connections of a single user.</summary>
    Task NotifyUserAsync(Guid userId, NotificationDto notification, CancellationToken cancellationToken);
}

public interface IReferenceNumberGenerator
{
    /// <summary>Atomically returns the next sequential reference number for the given year, e.g. CP-2026-000123.</summary>
    Task<string> NextAsync(int year, CancellationToken cancellationToken);
}

public sealed record DuplicateDetectionSettings(int MaxDistanceMeters, double MinTextSimilarity, int CandidateWindowDays, int MaxCandidates);

public sealed record IssuePolicySettings(int MaxImagesPerIssue, int MaxImageSizeMb, int ReopenWindowDays);

public interface ISettingsService
{
    Task<DuplicateDetectionSettings> GetDuplicateDetectionSettingsAsync(CancellationToken cancellationToken);

    Task<IssuePolicySettings> GetIssuePolicySettingsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<SystemSettingDto>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>Validates and persists setting changes, then invalidates the cache.</summary>
    Task<IReadOnlyList<SystemSettingDto>> UpdateAsync(IReadOnlyDictionary<string, string> values, CancellationToken cancellationToken);
}
