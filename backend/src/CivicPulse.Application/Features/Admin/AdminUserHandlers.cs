using CivicPulse.Application.Common.Exceptions;
using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Application.Common.Mapping;
using CivicPulse.Application.Common.Messaging;
using CivicPulse.Application.Common.Models;
using CivicPulse.Application.Common.Services;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Entities;
using CivicPulse.Domain.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CivicPulse.Application.Features.Admin;

public sealed class GetUsersQueryHandler(
    IAppDbContext db,
    UserManager<ApplicationUser> userManager) : IRequestHandler<GetUsersQuery, PagedResult<AdminUserDto>>
{
    public async Task<PagedResult<AdminUserDto>> Handle(GetUsersQuery request, CancellationToken cancellationToken)
    {
        var query = db.Users.AsNoTracking().Include(user => user.Department).AsQueryable();

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLowerInvariant();
            query = query.Where(user =>
                user.FirstName.ToLower().Contains(term)
                || user.LastName.ToLower().Contains(term)
                || user.Email!.ToLower().Contains(term));
        }

        if (request.DepartmentId is { } departmentId)
        {
            query = query.Where(user => user.DepartmentId == departmentId);
        }

        if (request.IsActive is { } isActive)
        {
            query = query.Where(user => user.IsActive == isActive);
        }

        var users = await query.ToListAsync(cancellationToken);

        // Resolve each user's primary role once via role membership lookups.
        var roleByUser = new Dictionary<Guid, string>();
        foreach (var role in AppRoles.All.Reverse())
        {
            var members = await userManager.GetUsersInRoleAsync(role);
            foreach (var member in members)
            {
                roleByUser[member.Id] = role;
            }
        }

        IEnumerable<AdminUserDto> projected = users.Select(user => user.ToAdminDto(
            roleByUser.GetValueOrDefault(user.Id, AppRoles.Citizen),
            user.Department?.Name));

        if (!string.IsNullOrWhiteSpace(request.Role))
        {
            projected = projected.Where(user => string.Equals(user.Role, request.Role, StringComparison.OrdinalIgnoreCase));
        }

        var sortBy = request.SortBy?.Trim().ToLowerInvariant();
        var descending = string.IsNullOrWhiteSpace(request.SortDirection) ? sortBy is null or "createdat" : request.SortDescending;

        projected = sortBy switch
        {
            "name" => descending ? projected.OrderByDescending(user => user.FullName) : projected.OrderBy(user => user.FullName),
            "email" => descending ? projected.OrderByDescending(user => user.Email) : projected.OrderBy(user => user.Email),
            "role" => descending ? projected.OrderByDescending(user => user.Role) : projected.OrderBy(user => user.Role),
            _ => descending ? projected.OrderByDescending(user => user.CreatedAt) : projected.OrderBy(user => user.CreatedAt)
        };

        var materialized = projected.ToList();
        var page = request.NormalizedPage;
        var pageSize = request.NormalizedPageSize;
        var items = materialized.Skip((page - 1) * pageSize).Take(pageSize).ToList();

        return PagedResult<AdminUserDto>.Create(items, page, pageSize, materialized.Count);
    }
}

public sealed record CreateUserCommand(
    string FirstName,
    string LastName,
    string Email,
    string Password,
    string Role,
    Guid? DepartmentId = null,
    string? PhoneNumber = null) : ICommand<AdminUserDto>;

public sealed record UpdateUserCommand(
    Guid UserId,
    string FirstName,
    string LastName,
    string Role,
    Guid? DepartmentId,
    bool IsActive,
    string? PhoneNumber = null) : ICommand<AdminUserDto>;

/// <summary>Shared validation of role/department consistency and user provisioning rules.</summary>
internal static class UserManagementRules
{
    public static bool RequiresDepartment(string role) => role is AppRoles.Staff or AppRoles.DepartmentManager;

    public static async Task<Department?> ResolveDepartmentAsync(IAppDbContext db, string role, Guid? departmentId, CancellationToken cancellationToken)
    {
        if (RequiresDepartment(role))
        {
            if (departmentId is null)
            {
                throw new BadRequestException("Staff and department managers must be assigned to a department.");
            }

            var department = await db.Departments.FirstOrDefaultAsync(candidate => candidate.Id == departmentId, cancellationToken)
                             ?? throw new BadRequestException("The selected department does not exist.");
            if (!department.IsActive)
            {
                throw new BadRequestException("The selected department is inactive.");
            }

            return department;
        }

        if (departmentId is not null)
        {
            throw new BadRequestException("Only staff and department managers can belong to a department.");
        }

        return null;
    }
}

public sealed class CreateUserCommandHandler(
    IAppDbContext db,
    UserManager<ApplicationUser> userManager,
    AuditService audit,
    TimeProvider clock) : IRequestHandler<CreateUserCommand, AdminUserDto>
{
    public async Task<AdminUserDto> Handle(CreateUserCommand request, CancellationToken cancellationToken)
    {
        if (!AppRoles.All.Contains(request.Role))
        {
            throw new BadRequestException("Unknown role.");
        }

        var department = await UserManagementRules.ResolveDepartmentAsync(db, request.Role, request.DepartmentId, cancellationToken);
        var email = request.Email.Trim();

        if (await userManager.FindByEmailAsync(email) is not null)
        {
            throw new ConflictException("An account with this email address already exists.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var user = new ApplicationUser
        {
            Email = email,
            UserName = email,
            PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim(),
            DepartmentId = department?.Id,
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };
        user.SetProfile(request.FirstName, request.LastName);

        var createResult = await userManager.CreateAsync(user, request.Password);
        if (!createResult.Succeeded)
        {
            throw new BadRequestException(string.Join(" ", createResult.Errors.Select(error => error.Description)));
        }

        var roleResult = await userManager.AddToRoleAsync(user, request.Role);
        if (!roleResult.Succeeded)
        {
            await userManager.DeleteAsync(user);
            throw new BadRequestException("The user could not be created with the requested role.");
        }

        audit.Log("admin.user_created", "User", user.Id, $"User {email} created with role {request.Role}.");
        await db.SaveChangesAsync(cancellationToken);

        return user.ToAdminDto(request.Role, department?.Name);
    }
}

public sealed class UpdateUserCommandHandler(
    IAppDbContext db,
    UserManager<ApplicationUser> userManager,
    ICurrentUser currentUser,
    AuditService audit,
    TimeProvider clock) : IRequestHandler<UpdateUserCommand, AdminUserDto>
{
    public async Task<AdminUserDto> Handle(UpdateUserCommand request, CancellationToken cancellationToken)
    {
        if (!AppRoles.All.Contains(request.Role))
        {
            throw new BadRequestException("Unknown role.");
        }

        var user = await db.Users.FirstOrDefaultAsync(candidate => candidate.Id == request.UserId, cancellationToken)
                   ?? throw new NotFoundException("User", request.UserId);

        var department = await UserManagementRules.ResolveDepartmentAsync(db, request.Role, request.DepartmentId, cancellationToken);
        var isSelf = user.Id == currentUser.RequireUserId();

        if (isSelf && request.Role != AppRoles.Admin)
        {
            throw new BadRequestException("You cannot change your own administrator role.");
        }

        if (isSelf && !request.IsActive)
        {
            throw new BadRequestException("You cannot deactivate your own account.");
        }

        var currentRoles = await userManager.GetRolesAsync(user);
        var previousRole = MappingExtensions.PrimaryRole(currentRoles);
        var now = clock.GetUtcNow().UtcDateTime;

        user.SetProfile(request.FirstName, request.LastName);
        user.PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();
        user.DepartmentId = department?.Id;
        user.IsActive = request.IsActive;
        user.UpdatedAt = now;

        var updateResult = await userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            throw new BadRequestException(string.Join(" ", updateResult.Errors.Select(error => error.Description)));
        }

        if (!string.Equals(previousRole, request.Role, StringComparison.Ordinal))
        {
            if (currentRoles.Count > 0)
            {
                var removeResult = await userManager.RemoveFromRolesAsync(user, currentRoles);
                if (!removeResult.Succeeded)
                {
                    throw new BadRequestException("The user's role could not be updated.");
                }
            }

            var addResult = await userManager.AddToRoleAsync(user, request.Role);
            if (!addResult.Succeeded)
            {
                throw new BadRequestException("The user's role could not be updated.");
            }
        }

        var securityChanged = !string.Equals(previousRole, request.Role, StringComparison.Ordinal) || !request.IsActive;
        if (securityChanged)
        {
            // Invalidate issued tokens when privileges or account status change.
            await userManager.UpdateSecurityStampAsync(user);
        }

        if (!request.IsActive)
        {
            await RevokeActiveRefreshTokensAsync(db, user.Id, now, "AccountDeactivated", cancellationToken);
        }

        audit.Log(
            "admin.user_updated",
            "User",
            user.Id,
            $"User updated. Role: {previousRole} -> {request.Role}; Active: {request.IsActive}.");

        await db.SaveChangesAsync(cancellationToken);

        return user.ToAdminDto(request.Role, department?.Name);
    }

    private static async Task RevokeActiveRefreshTokensAsync(IAppDbContext db, Guid userId, DateTime nowUtc, string reason, CancellationToken cancellationToken)
    {
        var activeTokens = await db.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var token in activeTokens)
        {
            token.Revoke(nowUtc, reason);
        }
    }
}
