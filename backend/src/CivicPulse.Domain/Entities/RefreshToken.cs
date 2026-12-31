using CivicPulse.Domain.Exceptions;

namespace CivicPulse.Domain.Entities;

/// <summary>
/// A hashed, rotating refresh token. Raw token values are never stored.
/// Tokens issued from the same login share a <see cref="FamilyId"/> so that replay of a rotated
/// token can revoke the whole family.
/// </summary>
public class RefreshToken
{
    public const int TokenHashLength = 64;

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public ApplicationUser? User { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public Guid FamilyId { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime ExpiresAt { get; private set; }
    public string? CreatedByIp { get; private set; }
    public DateTime? RevokedAt { get; private set; }
    public string? RevokedReason { get; private set; }
    public string? ReplacedByTokenHash { get; private set; }

    private RefreshToken()
    {
    }

    public static RefreshToken Create(Guid userId, string tokenHash, Guid familyId, DateTime nowUtc, DateTime expiresAtUtc, string? createdByIp)
    {
        if (userId == Guid.Empty || familyId == Guid.Empty)
        {
            throw new DomainException("A refresh token requires a user and a family.");
        }

        if (string.IsNullOrWhiteSpace(tokenHash) || tokenHash.Length != TokenHashLength)
        {
            throw new DomainException("Refresh token hash is invalid.");
        }

        if (expiresAtUtc <= nowUtc)
        {
            throw new DomainException("Refresh token expiry must be in the future.");
        }

        return new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TokenHash = tokenHash,
            FamilyId = familyId,
            CreatedAt = nowUtc,
            ExpiresAt = expiresAtUtc,
            CreatedByIp = createdByIp
        };
    }

    public bool IsActive(DateTime nowUtc) => RevokedAt is null && ExpiresAt > nowUtc;

    public void Revoke(DateTime nowUtc, string reason, string? replacedByTokenHash = null)
    {
        if (RevokedAt is not null)
        {
            return;
        }

        RevokedAt = nowUtc;
        RevokedReason = reason;
        ReplacedByTokenHash = replacedByTokenHash;
    }
}
