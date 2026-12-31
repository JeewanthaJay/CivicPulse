using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Application.Common.Mapping;
using CivicPulse.Application.Common.Messaging;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Entities;
using CivicPulse.Domain.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CivicPulse.Application.Features.Lookups;

public sealed record GetActiveCategoriesQuery : IQuery<IReadOnlyList<CategoryDto>>;

public sealed class GetActiveCategoriesQueryHandler(
    IAppDbContext db) : IRequestHandler<GetActiveCategoriesQuery, IReadOnlyList<CategoryDto>>
{
    public async Task<IReadOnlyList<CategoryDto>> Handle(GetActiveCategoriesQuery request, CancellationToken cancellationToken)
    {
        var categories = await db.Categories
            .AsNoTracking()
            .Where(category => category.IsActive)
            .OrderBy(category => category.Name)
            .ToListAsync(cancellationToken);

        return categories.Select(category => category.ToDto()).ToList();
    }
}

public sealed record GetActiveDepartmentsQuery : IQuery<IReadOnlyList<DepartmentDto>>;

public sealed class GetActiveDepartmentsQueryHandler(
    IAppDbContext db,
    UserManager<ApplicationUser> userManager) : IRequestHandler<GetActiveDepartmentsQuery, IReadOnlyList<DepartmentDto>>
{
    public async Task<IReadOnlyList<DepartmentDto>> Handle(GetActiveDepartmentsQuery request, CancellationToken cancellationToken)
    {
        var departments = await db.Departments
            .AsNoTracking()
            .Where(department => department.IsActive)
            .OrderBy(department => department.Name)
            .ToListAsync(cancellationToken);

        var staff = await userManager.GetUsersInRoleAsync(AppRoles.Staff);
        var staffCounts = staff
            .Where(user => user.IsActive && user.DepartmentId is not null)
            .GroupBy(user => user.DepartmentId!.Value)
            .ToDictionary(group => group.Key, group => group.Count());

        return departments
            .Select(department => department.ToDto(staffCounts.GetValueOrDefault(department.Id)))
            .ToList();
    }
}
