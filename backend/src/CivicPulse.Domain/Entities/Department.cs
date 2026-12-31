using CivicPulse.Domain.Exceptions;

namespace CivicPulse.Domain.Entities;

/// <summary>
/// A municipal department that receives, owns and resolves issues.
/// </summary>
public class Department
{
    public const int NameMaxLength = 120;
    public const int CodeMaxLength = 12;

    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Code { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public string ContactEmail { get; private set; } = string.Empty;
    public string ContactPhone { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    private Department()
    {
    }

    public static Department Create(string name, string code, string? description, string? contactEmail, string? contactPhone, DateTime nowUtc)
    {
        var department = new Department { Id = Guid.NewGuid(), CreatedAt = nowUtc };
        department.Apply(name, code, description, contactEmail, contactPhone);
        department.UpdatedAt = nowUtc;
        return department;
    }

    public void Update(string name, string code, string? description, string? contactEmail, string? contactPhone, DateTime nowUtc)
    {
        Apply(name, code, description, contactEmail, contactPhone);
        UpdatedAt = nowUtc;
    }

    public void SetActive(bool isActive, DateTime nowUtc)
    {
        IsActive = isActive;
        UpdatedAt = nowUtc;
    }

    private void Apply(string name, string code, string? description, string? contactEmail, string? contactPhone)
    {
        var trimmedName = name?.Trim() ?? string.Empty;
        var trimmedCode = code?.Trim().ToUpperInvariant() ?? string.Empty;

        if (trimmedName.Length is < 2 or > NameMaxLength)
        {
            throw new DomainException($"Department name must be between 2 and {NameMaxLength} characters.");
        }

        if (trimmedCode.Length is < 2 or > CodeMaxLength)
        {
            throw new DomainException($"Department code must be between 2 and {CodeMaxLength} characters.");
        }

        Name = trimmedName;
        Code = trimmedCode;
        Description = description?.Trim() ?? string.Empty;
        ContactEmail = contactEmail?.Trim() ?? string.Empty;
        ContactPhone = contactPhone?.Trim() ?? string.Empty;
    }
}
