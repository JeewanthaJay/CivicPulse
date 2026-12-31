using Microsoft.AspNetCore.Identity;

namespace CivicPulse.Domain.Entities;

/// <summary>
/// Application user. Extends Identity's user with civic profile fields and departmental placement.
/// </summary>
public class ApplicationUser : IdentityUser<Guid>
{
    public const int NameMaxLength = 80;

    public ApplicationUser()
    {
        // IdentityUser<Guid> leaves the key at Guid.Empty; generate a real key for new users.
        Id = Guid.NewGuid();
        SecurityStamp = Guid.NewGuid().ToString();
    }

    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    /// <summary>Home department for Staff and DepartmentManager accounts; null for citizens/admins.</summary>
    public Guid? DepartmentId { get; set; }

    public Department? Department { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public string FullName => $"{FirstName} {LastName}".Trim();

    public void SetProfile(string firstName, string lastName)
    {
        FirstName = firstName.Trim();
        LastName = lastName.Trim();
    }
}
