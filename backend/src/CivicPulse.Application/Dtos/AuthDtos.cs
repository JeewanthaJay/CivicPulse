namespace CivicPulse.Application.Dtos;

public sealed record AuthResponse(
    string AccessToken,
    DateTime ExpiresAtUtc,
    UserProfileDto User,
    string? RefreshToken = null);

public sealed record RegisterRequest(
    string FirstName,
    string LastName,
    string Email,
    string Password,
    string? PhoneNumber = null) : Common.Messaging.ICommand<AuthResponse>;

public sealed record LoginRequest(
    string Email,
    string Password) : Common.Messaging.ICommand<AuthResponse>;

public sealed record RefreshRequest(string? RefreshToken = null) : Common.Messaging.ICommand<AuthResponse>;

public sealed record LogoutRequest(string? RefreshToken = null) : Common.Messaging.ICommand<bool>;

public sealed record ForgotPasswordRequest(string Email) : Common.Messaging.ICommand<ForgotPasswordResult>;

public sealed record ResetPasswordRequest(
    string Email,
    string Token,
    string NewPassword) : Common.Messaging.ICommand<bool>;

public sealed record ChangePasswordRequest(
    string CurrentPassword,
    string NewPassword) : Common.Messaging.ICommand<bool>;

public sealed record UpdateProfileRequest(
    string FirstName,
    string LastName,
    string? PhoneNumber = null) : Common.Messaging.ICommand<UserProfileDto>;

/// <summary>
/// Result of the forgot-password workflow. The reset link is only populated when email delivery is disabled
/// (development/testing) so that the API can log it instead of sending an email.
/// </summary>
public sealed record ForgotPasswordResult(bool Accepted, string? ResetLinkForDevelopment = null);
