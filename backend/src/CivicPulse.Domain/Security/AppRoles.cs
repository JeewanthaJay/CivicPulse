namespace CivicPulse.Domain.Security;

/// <summary>
/// Canonical role names. Persisted by ASP.NET Core Identity and emitted as JWT role claims.
/// </summary>
public static class AppRoles
{
    public const string Citizen = "Citizen";
    public const string Staff = "Staff";
    public const string DepartmentManager = "DepartmentManager";
    public const string Admin = "Admin";

    public static readonly string[] All = [Citizen, Staff, DepartmentManager, Admin];

    /// <summary>Roles allowed to triage and manage issues across departments.</summary>
    public static readonly string[] Elevated = [Staff, DepartmentManager, Admin];

    /// <summary>Roles that receive notifications about newly submitted (unassigned) issues.</summary>
    public static readonly string[] Triage = [DepartmentManager, Admin];
}
