using CivicPulse.Application.Common.Configuration;
using CivicPulse.Application.Common.Exceptions;
using CivicPulse.Application.Common.Messaging;
using CivicPulse.Application.Dtos;
using CivicPulse.Application.Features.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace CivicPulse.API.Controllers;

[Route("api/v{version:apiVersion}/auth")]
public sealed class AuthController(ISender sender, IOptions<JwtOptions> jwtOptions, IWebHostEnvironment environment)
    : ApiControllerBase(sender)
{
    private const string RefreshCookiePath = "/api/v1/auth";
    private const string ForgotPasswordMessage = "If an account exists for that email address, a password reset link has been sent.";

    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status201Created)]
    public async Task<ActionResult<AuthResponse>> Register([FromBody] RegisterRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(request, cancellationToken);
        SetRefreshCookie(result.RefreshToken);
        return StatusCode(StatusCodes.Status201Created, WithoutRefreshToken(result));
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthResponse>> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(request, cancellationToken);
        SetRefreshCookie(result.RefreshToken);
        return Ok(WithoutRefreshToken(result));
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthResponse>> Refresh([FromBody] RefreshRequest? request, CancellationToken cancellationToken)
    {
        var rawToken = request?.RefreshToken ?? Request.Cookies[jwtOptions.Value.RefreshTokenCookieName];

        try
        {
            var result = await Sender.Send(new RefreshRequest(rawToken), cancellationToken);
            SetRefreshCookie(result.RefreshToken);
            return Ok(WithoutRefreshToken(result));
        }
        catch (UnauthorizedException)
        {
            DeleteRefreshCookie();
            throw;
        }
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout([FromBody] LogoutRequest? request, CancellationToken cancellationToken)
    {
        var rawToken = request?.RefreshToken ?? Request.Cookies[jwtOptions.Value.RefreshTokenCookieName];
        await Sender.Send(new LogoutRequest(rawToken), cancellationToken);
        DeleteRefreshCookie();
        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType(typeof(UserProfileDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<UserProfileDto>> GetMe(CancellationToken cancellationToken) =>
        Ok(await Sender.Send(new GetMeQuery(), cancellationToken));

    [HttpPut("profile")]
    [Authorize]
    [ProducesResponseType(typeof(UserProfileDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<UserProfileDto>> UpdateProfile([FromBody] UpdateProfileRequest request, CancellationToken cancellationToken) =>
        Ok(await Sender.Send(request, cancellationToken));

    [HttpPost("change-password")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        await Sender.Send(request, cancellationToken);
        DeleteRefreshCookie();
        return Ok(new { message = "Password changed. For your security, please sign in again." });
    }

    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(request, cancellationToken);

        // The reset link is only surfaced outside email delivery in the Development environment.
        var resetLink = environment.IsDevelopment() ? result.ResetLinkForDevelopment : null;
        return Ok(new { message = ForgotPasswordMessage, resetLink });
    }

    [HttpPost("reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        await Sender.Send(request, cancellationToken);
        DeleteRefreshCookie();
        return Ok(new { message = "Your password has been reset. You can now sign in with your new password." });
    }

    private AuthResponse WithoutRefreshToken(AuthResponse response) => response with { RefreshToken = null };

    private void SetRefreshCookie(string? rawRefreshToken)
    {
        if (string.IsNullOrEmpty(rawRefreshToken))
        {
            return;
        }

        var options = jwtOptions.Value;
        Response.Cookies.Append(options.RefreshTokenCookieName, rawRefreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Path = RefreshCookiePath,
            Expires = DateTimeOffset.UtcNow.AddDays(options.RefreshTokenDays),
            IsEssential = true
        });
    }

    private void DeleteRefreshCookie()
    {
        Response.Cookies.Delete(jwtOptions.Value.RefreshTokenCookieName, new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Path = RefreshCookiePath
        });
    }
}
