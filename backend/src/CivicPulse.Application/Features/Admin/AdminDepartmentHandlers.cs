using CivicPulse.Application.Common.Exceptions;
using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Application.Common.Mapping;
using CivicPulse.Application.Common.Messaging;
using CivicPulse.Application.Common.Services;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Entities;
using CivicPulse.Domain.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CivicPulse.Application.Features.Admin;

public sealed record GetAllDepartmentsQuery : IQuery<IReadOnlyList<DepartmentDto>>;

public sealed class GetAllDepartmentsQueryHandler(
    IAppDbContext db,
    UserManager<ApplicationUser> userManager) : IRequestHandler<GetAllDepartmentsQuery, IReadOnlyList<DepartmentDto>>
{
    public async Task<IReadOnlyList<DepartmentDto>> Handle(GetAllDepartmentsQuery request, CancellationToken cancellationToken)
    {
        var departments = await db.Departments.AsNoTracking().OrderBy(department => department.Name).ToListAsync(cancellationToken);
        var staff = await userManager.GetUsersInRoleAsync(AppRoles.Staff);
        var staffCounts = staff
            .Where(user => user.IsActive && user.DepartmentId is not null)
            .GroupBy(user => user.DepartmentId!.Value)
            .ToDictionary(group => group.Key, group => group.Count());

        return departments.Select(department => department.ToDto(staffCounts.GetValueOrDefault(department.Id))).ToList();
    }
}

public sealed class CreateDepartmentCommandHandler(
    IAppDbContext db,
    AuditService audit,
    TimeProvider clock) : IRequestHandler<CreateDepartmentRequest, DepartmentDto>
{
    public async Task<DepartmentDto> Handle(CreateDepartmentRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();
        var code = request.Code.Trim().ToUpperInvariant();

        if (await db.Departments.AnyAsync(department => department.Name.ToLower() == name.ToLower(), cancellationToken))
        {
            throw new ConflictException("A department with this name already exists.");
        }

        if (await db.Departments.AnyAsync(department => department.Code == code, cancellationToken))
        {
            throw new ConflictException("A department with this code already exists.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var department = Department.Create(name, code, request.Description, request.ContactEmail, request.ContactPhone, now);
        db.Departments.Add(department);

        audit.Log("admin.department_created", "Department", department.Id, $"Department '{department.Name}' ({department.Code}) created.");
        await db.SaveChangesAsync(cancellationToken);

        return department.ToDto();
    }
}

public sealed record UpdateDepartmentCommand(
    Guid DepartmentId,
    string Name,
    string Code,
    string? Description,
    string? ContactEmail,
    string? ContactPhone,
    bool IsActive) : ICommand<DepartmentDto>;

public sealed class UpdateDepartmentCommandHandler(
    IAppDbContext db,
    UserManager<ApplicationUser> userManager,
    AuditService audit,
    TimeProvider clock) : IRequestHandler<UpdateDepartmentCommand, DepartmentDto>
{
    public async Task<DepartmentDto> Handle(UpdateDepartmentCommand request, CancellationToken cancellationToken)
    {
        var department = await db.Departments.FirstOrDefaultAsync(candidate => candidate.Id == request.DepartmentId, cancellationToken)
                         ?? throw new NotFoundException("Department", request.DepartmentId);

        var name = request.Name.Trim();
        var code = request.Code.Trim().ToUpperInvariant();

        if (await db.Departments.AnyAsync(other => other.Id != department.Id && other.Name.ToLower() == name.ToLower(), cancellationToken))
        {
            throw new ConflictException("A department with this name already exists.");
        }

        if (await db.Departments.AnyAsync(other => other.Id != department.Id && other.Code == code, cancellationToken))
        {
            throw new ConflictException("A department with this code already exists.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        department.Update(name, code, request.Description, request.ContactEmail, request.ContactPhone, now);
        if (department.IsActive != request.IsActive)
        {
            department.SetActive(request.IsActive, now);
        }

        audit.Log(
            "admin.department_updated",
            "Department",
            department.Id,
            $"Department '{department.Name}' updated; active: {department.IsActive}.");
        await db.SaveChangesAsync(cancellationToken);

        var staff = await userManager.GetUsersInRoleAsync(AppRoles.Staff);
        var staffCount = staff.Count(user => user.IsActive && user.DepartmentId == department.Id);
        return department.ToDto(staffCount);
    }
}
