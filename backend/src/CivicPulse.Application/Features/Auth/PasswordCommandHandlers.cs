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

public sealed class ForgotPasswordCommandHandler(
    IAppDbContext db,
    UserManager<ApplicationUser> userManager,
    IEmailService emailService,
    IOptions<AppOptions> appOptions,
    AuditService audit) : Common.Messaging.IRequestHandler<ForgotPasswordRequest, ForgotPasswordResult>
{
    public async Task<ForgotPasswordResult> Handle(ForgotPasswordRequest request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim();
        var user = await userManager.FindByEmailAsync(email);

        // Always report success so the endpoint cannot be used to enumerate registered email addresses.
        if (user is null || !user.IsActive)
        {
            return new ForgotPasswordResult(true);
        }

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var baseUrl = appOptions.Value.ClientUrl.TrimEnd('/');
        var resetLink = $"{baseUrl}/reset-password?email={Uri.EscapeDataString(email)}&token={Uri.EscapeDataString(token)}";

        var emailSent = await emailService.SendPasswordResetAsync(email, user.FullName, resetLink, cancellationToken);

        audit.Log(
            "auth.password_reset_requested",
            "User",
            user.Id,
            "Password reset requested.",
            actorId: user.Id,
            actorName: user.Email);
        await db.SaveChangesAsync(cancellationToken);

        return new ForgotPasswordResult(true, emailSent ? null : resetLink);
    }
}

public sealed class ResetPasswordCommandHandler(
    IAppDbContext db,
    UserManager<ApplicationUser> userManager,
    AuditService audit,
    TimeProvider clock) : Common.Messaging.IRequestHandler<ResetPasswordRequest, bool>
{
    public async Task<bool> Handle(ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null || !user.IsActive)
        {
            throw new BadRequestException("The password reset request is invalid or has expired.");
        }

        var result = await userManager.ResetPasswordAsync(user, request.Token, request.NewPassword);
        if (!result.Succeeded)
        {
            throw new BadRequestException("The password reset request is invalid or has expired.");
        }

        await RevokeAllRefreshTokensAsync(db, user.Id, clock.GetUtcNow().UtcDateTime, "PasswordReset", cancellationToken);
        audit.Log(
            "auth.password_reset",
            "User",
            user.Id,
            "Password reset completed; all refresh tokens were revoked.",
            actorId: user.Id,
            actorName: user.Email);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    internal static async Task RevokeAllRefreshTokensAsync(IAppDbContext db, Guid userId, DateTime nowUtc, string reason, CancellationToken cancellationToken)
    {
        var activeTokens = await db.RefreshTokens
            .Where(stored => stored.UserId == userId && stored.RevokedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var stored in activeTokens)
        {
            stored.Revoke(nowUtc, reason);
        }
    }
}

public sealed class ChangePasswordCommandHandler(
    IAppDbContext db,
    UserManager<ApplicationUser> userManager,
    ICurrentUser currentUser,
    AuditService audit,
    TimeProvider clock) : Common.Messaging.IRequestHandler<ChangePasswordRequest, bool>
{
    public async Task<bool> Handle(ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(currentUser.RequireUserId().ToString());
        if (user is null || !user.IsActive)
        {
            throw new UnauthorizedException();
        }

        var result = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
        {
            throw new BadRequestException(string.Join(" ", result.Errors.Select(error => error.Description)));
        }

        await ResetPasswordCommandHandler.RevokeAllRefreshTokensAsync(db, user.Id, clock.GetUtcNow().UtcDateTime, "PasswordChanged", cancellationToken);
        audit.Log("auth.password_changed", "User", user.Id, "Password changed; sessions were revoked.");
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
