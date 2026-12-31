using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Domain.Security;
using Microsoft.EntityFrameworkCore;

namespace CivicPulse.Application.Common.Security;

/// <summary>Builds the <see cref="IssueViewer"/> for the current request, including the caller's department.</summary>
public sealed class IssueViewerProvider(IAppDbContext db, ICurrentUser currentUser)
{
    public async Task<IssueViewer> GetAsync(CancellationToken cancellationToken)
    {
        var userId = currentUser.RequireUserId();
        var role = currentUser.Role ?? AppRoles.Citizen;

        Guid? departmentId = null;
        if (role is AppRoles.DepartmentManager or AppRoles.Staff)
        {
            departmentId = await db.Users
                .AsNoTracking()
                .Where(user => user.Id == userId)
                .Select(user => user.DepartmentId)
                .FirstOrDefaultAsync(cancellationToken);
        }

        return new IssueViewer(userId, role, departmentId);
    }
}
