using CivicPulse.Application.Common.Models;
using CivicPulse.Application.Common.Messaging;

namespace CivicPulse.Application.Dtos;

public sealed record AdminUserDto(
    Guid Id,
    string FirstName,
    string LastName,
    string FullName,
    string Email,
    string? PhoneNumber,
    string Role,
    Guid? DepartmentId,
    string? DepartmentName,
    bool IsActive,
    DateTime CreatedAt);

public sealed record CreateUserRequest(
    string FirstName,
    string LastName,
    string Email,
    string Password,
    string Role,
    Guid? DepartmentId = null,
    string? PhoneNumber = null) : ICommand<AdminUserDto>;

public sealed record UpdateUserRequest(
    string FirstName,
    string LastName,
    string Role,
    Guid? DepartmentId,
    bool IsActive,
    string? PhoneNumber = null) : ICommand<AdminUserDto>;

public sealed record GetUsersQuery : PagedQuery, IQuery<PagedResult<AdminUserDto>>
{
    public string? Search { get; init; }
    public string? Role { get; init; }
    public Guid? DepartmentId { get; init; }
    public bool? IsActive { get; init; }
}

public sealed record CreateDepartmentRequest(
    string Name,
    string Code,
    string? Description = null,
    string? ContactEmail = null,
    string? ContactPhone = null) : ICommand<DepartmentDto>;

public sealed record UpdateDepartmentRequest(
    string Name,
    string Code,
    string? Description,
    string? ContactEmail,
    string? ContactPhone,
    bool IsActive) : ICommand<DepartmentDto>;

public sealed record CreateCategoryRequest(
    string Name,
    string? Description = null) : ICommand<AdminCategoryDto>;

public sealed record UpdateCategoryRequest(
    string Name,
    string? Description,
    bool IsActive) : ICommand<AdminCategoryDto>;

public sealed record GetAuditLogsQuery : PagedQuery, IQuery<PagedResult<AuditLogDto>>
{
    public string? Search { get; init; }
    public string? Action { get; init; }
    public string? EntityType { get; init; }
    public DateTime? From { get; init; }
    public DateTime? To { get; init; }
}

public sealed record SettingValueDto(string Key, string Value);

public sealed record UpdateSettingsRequest(IReadOnlyList<SettingValueDto> Values) : ICommand<IReadOnlyList<SystemSettingDto>>;

public sealed record AdminUserListResult(PagedResult<AdminUserDto> Users);
