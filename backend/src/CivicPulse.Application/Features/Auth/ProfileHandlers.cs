using CivicPulse.Application.Common.Exceptions;
using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Application.Common.Messaging;
using CivicPulse.Application.Common.Services;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CivicPulse.Application.Features.Auth;

public sealed record GetMeQuery : IQuery<UserProfileDto>;

public sealed class GetMeQueryHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    UserProfileLoader profileLoader) : IRequestHandler<GetMeQuery, UserProfileDto>
{
    public async Task<UserProfileDto> Handle(GetMeQuery request, CancellationToken cancellationToken)
    {
        var userId = currentUser.RequireUserId();
        var user = await db.Users
                         .Include(candidate => candidate.Department)
                         .FirstOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken)
                     ?? throw new UnauthorizedException();

        if (!user.IsActive)
        {
            throw new UnauthorizedException("This account is no longer active.");
        }

        return await profileLoader.LoadAsync(user, cancellationToken);
    }
}

public sealed class UpdateProfileCommandHandler(
    IAppDbContext db,
    UserManager<ApplicationUser> userManager,
    ICurrentUser currentUser,
    UserProfileLoader profileLoader,
    AuditService audit,
    TimeProvider clock) : IRequestHandler<UpdateProfileRequest, UserProfileDto>
{
    public async Task<UserProfileDto> Handle(UpdateProfileRequest request, CancellationToken cancellationToken)
    {
        var userId = currentUser.RequireUserId();
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || !user.IsActive)
        {
            throw new UnauthorizedException();
        }

        user.SetProfile(request.FirstName, request.LastName);
        user.PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();
        user.UpdatedAt = clock.GetUtcNow().UtcDateTime;

        var result = await userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            throw new BadRequestException(string.Join(" ", result.Errors.Select(error => error.Description)));
        }

        audit.Log("profile.updated", "User", user.Id, "Profile details updated.");
        await db.SaveChangesAsync(cancellationToken);

        return await profileLoader.LoadAsync(user, cancellationToken);
    }
}
