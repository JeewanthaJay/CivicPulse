using CivicPulse.Application.Common.Exceptions;
using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Application.Common.Security;
using CivicPulse.Domain.Entities;
using CivicPulse.Domain.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CivicPulse.Application.Features.Assignments;

/// <summary>
/// Validates the department + staff pair of an assignment. Shared by create and update handlers so that
/// department membership, role and tenancy rules cannot drift between the two workflows.
/// </summary>
public sealed class AssignmentTargetResolver(IAppDbContext db, UserManager<ApplicationUser> userManager)
{
    public async Task<(Department Department, ApplicationUser Staff)> ResolveAsync(
        IssueViewer viewer,
        Guid departmentId,
        Guid assignedToId,
        CancellationToken cancellationToken)
    {
        var department = await db.Departments.FirstOrDefaultAsync(candidate => candidate.Id == departmentId, cancellationToken)
                         ?? throw new BadRequestException("The selected department does not exist.");
        if (!department.IsActive)
        {
            throw new BadRequestException("The selected department is inactive.");
        }

        // Managers may only assign work inside their own department.
        if (viewer.Role == AppRoles.DepartmentManager && viewer.DepartmentId != department.Id)
        {
            throw new ForbiddenException("Managers can only assign issues within their own department.");
        }

        var staff = await db.Users.FirstOrDefaultAsync(candidate => candidate.Id == assignedToId, cancellationToken)
                    ?? throw new BadRequestException("The selected staff member does not exist.");
        if (!staff.IsActive)
        {
            throw new BadRequestException("The selected staff member is not active.");
        }

        if (staff.DepartmentId != department.Id)
        {
            throw new BadRequestException("The selected staff member does not belong to the chosen department.");
        }

        var roles = await userManager.GetRolesAsync(staff);
        if (!roles.Contains(AppRoles.Staff))
        {
            throw new BadRequestException("Issues can only be assigned to users with the Staff role.");
        }

        return (department, staff);
    }
}
