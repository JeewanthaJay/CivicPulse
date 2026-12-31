using CivicPulse.Application.Common.Configuration;
using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Application.Common.Mapping;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CivicPulse.Application.Features.Auth;

/// <summary>Loads the canonical profile projection (role + department name) for a user.</summary>
public sealed class UserProfileLoader(IAppDbContext db, UserManager<ApplicationUser> userManager)
{
    public async Task<UserProfileDto> LoadAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        var roles = await userManager.GetRolesAsync(user);
        var role = MappingExtensions.PrimaryRole(roles);

        string? departmentName = null;
        if (user.DepartmentId is not null)
        {
            departmentName = user.Department?.Name
                             ?? await db.Departments
                                 .Where(department => department.Id == user.DepartmentId)
                                 .Select(department => department.Name)
                                 .FirstOrDefaultAsync(cancellationToken);
        }

        return user.ToProfileDto(role, departmentName);
    }

    public async Task<string> LoadPrimaryRoleAsync(ApplicationUser user)
    {
        var roles = await userManager.GetRolesAsync(user);
        return MappingExtensions.PrimaryRole(roles);
    }
}

/// <summary>Issues access + refresh token pairs and persists the hashed refresh token.</summary>
public sealed class AuthTokenIssuer(
    IAppDbContext db,
    IJwtTokenService jwtTokenService,
    UserProfileLoader profileLoader,
    ICurrentUser currentUser,
    IOptions<JwtOptions> jwtOptions,
    TimeProvider clock)
{
    public async Task<AuthResponse> IssueAsync(ApplicationUser user, Guid? familyId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var role = await profileLoader.LoadPrimaryRoleAsync(user);
        var profile = await profileLoader.LoadAsync(user, cancellationToken);

        var accessToken = jwtTokenService.CreateAccessToken(user, role, now);
        var (refreshToken, rawRefreshToken) = CreateRefreshToken(user.Id, familyId, now);

        db.RefreshTokens.Add(refreshToken);
        await db.SaveChangesAsync(cancellationToken);

        return new AuthResponse(accessToken.Token, accessToken.ExpiresAtUtc, profile, rawRefreshToken);
    }

    public (RefreshToken Entity, string RawToken) CreateRefreshToken(Guid userId, Guid? familyId, DateTime nowUtc)
    {
        var (rawToken, tokenHash) = jwtTokenService.CreateRefreshToken();
        var entity = RefreshToken.Create(
            userId,
            tokenHash,
            familyId ?? Guid.NewGuid(),
            nowUtc,
            nowUtc.AddDays(jwtOptions.Value.RefreshTokenDays),
            currentUser.IpAddress);

        return (entity, rawToken);
    }
}
