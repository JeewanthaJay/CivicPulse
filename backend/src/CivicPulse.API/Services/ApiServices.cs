using System.Security.Claims;
using CivicPulse.API.Hubs;
using CivicPulse.Application.Common.Exceptions;
using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Application.Dtos;
using Microsoft.AspNetCore.SignalR;

namespace CivicPulse.API.Services;

public static class AuthorizationPolicies
{
    public const string AdminOnly = "AdminOnly";
    public const string ManagerOrAdmin = "ManagerOrAdmin";
    public const string StaffOrAbove = "StaffOrAbove";
}

/// <summary>Reads caller identity from JWT claims issued by <c>JwtTokenService</c>.</summary>
public sealed class CurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => httpContextAccessor.HttpContext?.User;

    public Guid? UserId
    {
        get
        {
            var value = Principal?.FindFirst("sub")?.Value;
            return Guid.TryParse(value, out var id) ? id : null;
        }
    }

    public string? Email => Principal?.FindFirst("email")?.Value;

    public string? Name => Principal?.FindFirst("name")?.Value ?? Email;

    public string? Role => Principal?.FindFirst("role")?.Value;

    public string? IpAddress => httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public bool IsInRole(string role) => Principal?.IsInRole(role) == true;

    public Guid RequireUserId() => UserId ?? throw new UnauthorizedException();
}

/// <summary>Maps SignalR connections to users using the "sub" claim of the JWT access token.</summary>
public sealed class SubClaimUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection) => connection.User?.FindFirst("sub")?.Value;
}

/// <summary>Pushes notifications to a single user's active SignalR connections (all devices/tabs).</summary>
public sealed class SignalRRealtimeNotifier(IHubContext<NotificationHub> hubContext) : IRealtimeNotifier
{
    public Task NotifyUserAsync(Guid userId, NotificationDto notification, CancellationToken cancellationToken) =>
        hubContext.Clients.User(userId.ToString()).SendAsync("ReceiveNotification", notification, cancellationToken);
}
