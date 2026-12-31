using CivicPulse.Application.Common.Configuration;
using CivicPulse.Application.Common.Exceptions;
using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Application.Common.Services;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CivicPulse.Application.Features.Auth;

/// <summary>
/// Rotates a refresh token. Reuse of an already-rotated or revoked token is treated as token theft:
/// the entire token family is revoked and the caller must sign in again.
/// </summary>
public sealed class RefreshTokenCommandHandler(
    IAppDbContext db,
    IJwtTokenService jwtTokenService,
    UserProfileLoader profileLoader,
    ICurrentUser currentUser,
    IOptions<JwtOptions> jwtOptions,
    AuditService audit,
    TimeProvider clock) : Common.Messaging.IRequestHandler<RefreshRequest, AuthResponse>
{
    public async Task<AuthResponse> Handle(RefreshRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            throw new UnauthorizedException("Refresh token is missing.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var tokenHash = jwtTokenService.HashRefreshToken(request.RefreshToken);
        var token = await db.RefreshTokens
            .Include(stored => stored.User)
            .FirstOrDefaultAsync(stored => stored.TokenHash == tokenHash, cancellationToken);

        if (token is null)
        {
            throw new UnauthorizedException("Refresh token is invalid.");
        }

        if (token.RevokedAt is not null)
        {
            await RevokeFamilyAsync(token.FamilyId, now, "ReuseDetected", cancellationToken);
            audit.Log(
                "auth.refresh_reuse_detected",
                "RefreshTokenFamily",
                token.FamilyId,
                "A rotated or revoked refresh token was presented again; the token family was revoked.",
                actorId: token.UserId,
                actorName: token.User?.Email);
            await db.SaveChangesAsync(cancellationToken);
            throw new UnauthorizedException("Refresh token is no longer valid. Please sign in again.");
        }

        if (token.ExpiresAt <= now)
        {
            throw new UnauthorizedException("Refresh token has expired. Please sign in again.");
        }

        var user = token.User;
        if (user is null || !user.IsActive)
        {
            throw new UnauthorizedException("This account is no longer available.");
        }

        var role = await profileLoader.LoadPrimaryRoleAsync(user);
        var profile = await profileLoader.LoadAsync(user, cancellationToken);
        var accessToken = jwtTokenService.CreateAccessToken(user, role, now);

        var (newRawToken, newTokenHash) = jwtTokenService.CreateRefreshToken();
        var replacement = RefreshToken.Create(
            user.Id,
            newTokenHash,
            token.FamilyId,
            now,
            now.AddDays(jwtOptions.Value.RefreshTokenDays),
            currentUser.IpAddress);

        token.Revoke(now, "Rotated", newTokenHash);
        db.RefreshTokens.Add(replacement);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another request rotated the same token concurrently: treat as reuse and revoke the family.
            await RevokeFamilyAsync(token.FamilyId, now, "ConcurrentReuseDetected", cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            throw new UnauthorizedException("Refresh token is no longer valid. Please sign in again.");
        }

        return new AuthResponse(accessToken.Token, accessToken.ExpiresAtUtc, profile, newRawToken);
    }

    private async Task RevokeFamilyAsync(Guid familyId, DateTime nowUtc, string reason, CancellationToken cancellationToken)
    {
        var activeTokens = await db.RefreshTokens
            .Where(stored => stored.FamilyId == familyId && stored.RevokedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var stored in activeTokens)
        {
            stored.Revoke(nowUtc, reason);
        }
    }
}

/// <summary>Revokes the caller's refresh-token family and rotates the security stamp, invalidating outstanding access tokens.</summary>
public sealed class LogoutCommandHandler(
    IAppDbContext db,
    IJwtTokenService jwtTokenService,
    UserManager<ApplicationUser> userManager,
    ICurrentUser currentUser,
    AuditService audit,
    TimeProvider clock) : Common.Messaging.IRequestHandler<LogoutRequest, bool>
{
    public async Task<bool> Handle(LogoutRequest request, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;

        if (!string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            var tokenHash = jwtTokenService.HashRefreshToken(request.RefreshToken);
            var token = await db.RefreshTokens.FirstOrDefaultAsync(stored => stored.TokenHash == tokenHash, cancellationToken);
            if (token is not null)
            {
                var familyTokens = await db.RefreshTokens
                    .Where(stored => stored.FamilyId == token.FamilyId && stored.RevokedAt == null)
                    .ToListAsync(cancellationToken);

                foreach (var stored in familyTokens)
                {
                    stored.Revoke(now, "Logout");
                }

                audit.Log("auth.logout", "User", token.UserId, "Refresh token family revoked on logout.", actorId: token.UserId);
            }
        }

        if (currentUser.UserId is { } userId)
        {
            var user = await userManager.FindByIdAsync(userId.ToString());
            if (user is not null)
            {
                // Rotating the security stamp makes every access token issued before logout fail validation.
                await userManager.UpdateSecurityStampAsync(user);
                audit.Log("auth.logout", "User", userId, "Security stamp rotated on logout.", actorId: userId);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
