using CivicPulse.Domain.Exceptions;

namespace CivicPulse.Domain.Entities;

/// <summary>Runtime-editable configuration value. Keys are defined in <see cref="Constants.SystemSettingKeys"/>.</summary>
public class SystemSetting
{
    public const int KeyMaxLength = 100;
    public const int ValueMaxLength = 500;

    public string Key { get; private set; } = string.Empty;
    public string Value { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public DateTime UpdatedAt { get; private set; }

    private SystemSetting()
    {
    }

    public static SystemSetting Create(string key, string value, string description, DateTime nowUtc)
    {
        var setting = new SystemSetting
        {
            Key = key,
            Description = description,
            UpdatedAt = nowUtc
        };
        setting.SetValue(value, nowUtc);
        return setting;
    }

    public void SetValue(string value, DateTime nowUtc)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (Key.Length is < 1 or > KeyMaxLength)
        {
            throw new DomainException("Setting key is invalid.");
        }

        if (trimmed.Length > ValueMaxLength)
        {
            throw new DomainException($"Setting value cannot exceed {ValueMaxLength} characters.");
        }

        Value = trimmed;
        UpdatedAt = nowUtc;
    }
}
