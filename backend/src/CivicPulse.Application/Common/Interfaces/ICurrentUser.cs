namespace CivicPulse.Application.Common.Interfaces;

/// <summary>Ambient information about the authenticated caller of the current request.</summary>
public interface ICurrentUser
{
    Guid? UserId { get; }

    string? Email { get; }

    string? Name { get; }

    /// <summary>The caller's primary (highest-privilege) role name, or null when unauthenticated.</summary>
    string? Role { get; }

    string? IpAddress { get; }

    bool IsAuthenticated { get; }

    bool IsInRole(string role);

    Guid RequireUserId();
}
