namespace CivicPulse.Application.Dtos;

public sealed record UserProfileDto(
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

public sealed record DepartmentDto(
    Guid Id,
    string Name,
    string Code,
    string Description,
    string ContactEmail,
    string ContactPhone,
    bool IsActive,
    int StaffCount);

public sealed record CategoryDto(
    Guid Id,
    string Name,
    string Description,
    bool IsActive);

public sealed record AdminCategoryDto(
    Guid Id,
    string Name,
    string Description,
    bool IsActive,
    int IssueCount);

public sealed record SystemSettingDto(
    string Key,
    string Value,
    string Description,
    string ValueType,
    DateTime UpdatedAt);

public sealed record AuditLogDto(
    Guid Id,
    Guid? UserId,
    string UserName,
    string Action,
    string EntityType,
    Guid? EntityId,
    string Details,
    string? IpAddress,
    DateTime CreatedAt);
