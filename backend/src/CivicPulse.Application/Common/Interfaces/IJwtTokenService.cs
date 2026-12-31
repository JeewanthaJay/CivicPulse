using CivicPulse.Domain.Entities;

namespace CivicPulse.Application.Common.Interfaces;

public sealed record AccessTokenResult(string Token, DateTime ExpiresAtUtc);

public interface IJwtTokenService
{
    /// <summary>Creates a signed short-lived JWT access token carrying the user id, role and security stamp.</summary>
    AccessTokenResult CreateAccessToken(ApplicationUser user, string role, DateTime nowUtc);

    /// <summary>Generates a cryptographically random refresh token together with the hash that is persisted.</summary>
    (string RawToken, string TokenHash) CreateRefreshToken();

    /// <summary>Hashes a raw refresh token with SHA-256 (hex).</summary>
    string HashRefreshToken(string rawToken);
}
