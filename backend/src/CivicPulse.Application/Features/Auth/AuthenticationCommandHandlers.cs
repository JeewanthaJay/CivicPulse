using CivicPulse.Application.Common.Exceptions;
using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Application.Common.Services;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Entities;
using CivicPulse.Domain.Enums;
using CivicPulse.Domain.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CivicPulse.Application.Features.Auth;

public sealed class RegisterCommandHandler(
    IAppDbContext db,
    UserManager<ApplicationUser> userManager,
    AuthTokenIssuer tokenIssuer,
    AuditService audit,
    TimeProvider clock) : Common.Messaging.IRequestHandler<RegisterRequest, AuthResponse>
{
    public async Task<AuthResponse> Handle(RegisterRequest request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim();
        var existing = await userManager.FindByEmailAsync(email);
        if (existing is not null)
        {
            throw new ConflictException("An account with this email address already exists.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var user = new ApplicationUser
        {
            Email = email,
            UserName = email,
            PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim(),
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };
        user.SetProfile(request.FirstName, request.LastName);

        var createResult = await userManager.CreateAsync(user, request.Password);
        if (!createResult.Succeeded)
        {
            throw new BadRequestException(string.Join(" ", createResult.Errors.Select(error => error.Description)));
        }

        var roleResult = await userManager.AddToRoleAsync(user, AppRoles.Citizen);
        if (!roleResult.Succeeded)
        {
            await userManager.DeleteAsync(user);
            throw new BadRequestException("The account could not be created. Please try again.");
        }

        audit.Log("auth.register", "User", user.Id, $"Citizen account registered for {email}.", actorId: user.Id, actorName: user.FullName);

        // Issuing the token pair also persists the queued audit entry in the same SaveChanges call.
        return await tokenIssuer.IssueAsync(user, familyId: null, cancellationToken);
    }
}

public sealed class LoginCommandHandler(
    IAppDbContext db,
    UserManager<ApplicationUser> userManager,
    AuthTokenIssuer tokenIssuer,
    AuditService audit) : Common.Messaging.IRequestHandler<LoginRequest, AuthResponse>
{
    public async Task<AuthResponse> Handle(LoginRequest request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim();
        var user = await userManager.FindByEmailAsync(email);

        if (user is null)
        {
            throw new UnauthorizedException("Invalid email or password.");
        }

        if (!await userManager.CheckPasswordAsync(user, request.Password))
        {
            audit.Log("auth.login_failed", "User", user.Id, "Invalid password supplied.", actorId: user.Id, actorName: user.Email);
            await db.SaveChangesAsync(cancellationToken);
            throw new UnauthorizedException("Invalid email or password.");
        }

        if (!user.IsActive)
        {
            throw new ForbiddenException("Your account has been deactivated. Please contact an administrator.");
        }

        audit.Log("auth.login", "User", user.Id, "User signed in.", actorId: user.Id, actorName: user.Email);
        return await tokenIssuer.IssueAsync(user, familyId: null, cancellationToken);
    }
}
