using CivicPulse.Domain.Exceptions;

namespace CivicPulse.Domain.Entities;

public class IssueCategory
{
    public const int NameMaxLength = 100;

    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    private IssueCategory()
    {
    }

    public static IssueCategory Create(string name, string? description, DateTime nowUtc)
    {
        var category = new IssueCategory { Id = Guid.NewGuid(), CreatedAt = nowUtc };
        category.Apply(name, description);
        category.UpdatedAt = nowUtc;
        return category;
    }

    public void Update(string name, string? description, DateTime nowUtc)
    {
        Apply(name, description);
        UpdatedAt = nowUtc;
    }

    public void SetActive(bool isActive, DateTime nowUtc)
    {
        IsActive = isActive;
        UpdatedAt = nowUtc;
    }

    private void Apply(string name, string? description)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is < 2 or > NameMaxLength)
        {
            throw new DomainException($"Category name must be between 2 and {NameMaxLength} characters.");
        }

        Name = trimmed;
        Description = description?.Trim() ?? string.Empty;
    }
}
