using System.Globalization;
using CivicPulse.Application.Common.Exceptions;
using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Application.Common.Mapping;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Constants;
using CivicPulse.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace CivicPulse.Infrastructure.Settings;

/// <summary>
/// Reads runtime-editable settings from the database with a short-lived in-memory cache and falls back to
/// the documented defaults when a key is missing or invalid, so misconfiguration cannot take the API down.
/// </summary>
public sealed class SettingsService(IAppDbContext db, IMemoryCache cache, TimeProvider clock) : ISettingsService
{
    private const string CacheKey = "civicpulse:system-settings:v1";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);

    public async Task<DuplicateDetectionSettings> GetDuplicateDetectionSettingsAsync(CancellationToken cancellationToken)
    {
        var values = await GetValuesAsync(cancellationToken);

        return new DuplicateDetectionSettings(
            MaxDistanceMeters: ReadInt(values, SystemSettingKeys.DuplicateMaxDistanceMeters, SystemSettingKeys.DefaultDuplicateMaxDistanceMeters, 10, 5000),
            MinTextSimilarity: ReadDouble(values, SystemSettingKeys.DuplicateMinTextSimilarity, SystemSettingKeys.DefaultDuplicateMinTextSimilarity, 0.05, 0.95),
            CandidateWindowDays: ReadInt(values, SystemSettingKeys.DuplicateCandidateWindowDays, SystemSettingKeys.DefaultDuplicateCandidateWindowDays, 1, 365),
            MaxCandidates: ReadInt(values, SystemSettingKeys.DuplicateMaxCandidates, SystemSettingKeys.DefaultDuplicateMaxCandidates, 0, 20));
    }

    public async Task<IssuePolicySettings> GetIssuePolicySettingsAsync(CancellationToken cancellationToken)
    {
        var values = await GetValuesAsync(cancellationToken);

        return new IssuePolicySettings(
            MaxImagesPerIssue: ReadInt(values, SystemSettingKeys.MaxImagesPerIssue, SystemSettingKeys.DefaultMaxImagesPerIssue, 1, 10),
            MaxImageSizeMb: ReadInt(values, SystemSettingKeys.MaxImageSizeMb, SystemSettingKeys.DefaultMaxImageSizeMb, 1, 20),
            ReopenWindowDays: ReadInt(values, SystemSettingKeys.ReopenWindowDays, SystemSettingKeys.DefaultReopenWindowDays, 1, 90));
    }

    public async Task<IReadOnlyList<SystemSettingDto>> GetAllAsync(CancellationToken cancellationToken)
    {
        var rows = await db.SystemSettings.AsNoTracking().ToDictionaryAsync(setting => setting.Key, cancellationToken);

        return SystemSettingKeys.Definitions
            .Select(definition =>
            {
                if (rows.TryGetValue(definition.Key, out var row))
                {
                    return row.ToDto();
                }

                return new SystemSettingDto(
                    definition.Key,
                    definition.DefaultValue,
                    definition.Description,
                    definition.ValueType,
                    DateTime.UnixEpoch);
            })
            .ToList();
    }

    public async Task<IReadOnlyList<SystemSettingDto>> UpdateAsync(IReadOnlyDictionary<string, string> values, CancellationToken cancellationToken)
    {
        if (values.Count == 0)
        {
            return await GetAllAsync(cancellationToken);
        }

        var keys = values.Keys.ToList();
        foreach (var key in keys)
        {
            if (SystemSettingKeys.Definitions.All(definition => definition.Key != key))
            {
                throw new BadRequestException($"Unknown setting '{key}'.");
            }
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var existing = await db.SystemSettings.Where(setting => keys.Contains(setting.Key)).ToListAsync(cancellationToken);

        foreach (var (key, rawValue) in values)
        {
            var definition = SystemSettingKeys.Definitions.First(candidate => candidate.Key == key);
            var value = rawValue?.Trim() ?? string.Empty;
            var entity = existing.FirstOrDefault(setting => setting.Key == key);

            if (entity is null)
            {
                db.SystemSettings.Add(SystemSetting.Create(key, value, definition.Description, now));
            }
            else
            {
                entity.SetValue(value, now);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        cache.Remove(CacheKey);

        return await GetAllAsync(cancellationToken);
    }

    private async Task<Dictionary<string, string>> GetValuesAsync(CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(CacheKey, out Dictionary<string, string>? cached) && cached is not null)
        {
            return cached;
        }

        var rows = await db.SystemSettings
            .AsNoTracking()
            .ToDictionaryAsync(setting => setting.Key, setting => setting.Value, cancellationToken);

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var definition in SystemSettingKeys.Definitions)
        {
            values[definition.Key] = rows.TryGetValue(definition.Key, out var stored) && !string.IsNullOrWhiteSpace(stored)
                ? stored
                : definition.DefaultValue;
        }

        cache.Set(CacheKey, values, CacheDuration);
        return values;
    }

    private static int ReadInt(Dictionary<string, string> values, string key, int fallback, int min, int max)
    {
        if (values.TryGetValue(key, out var raw)
            && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            && parsed >= min && parsed <= max)
        {
            return parsed;
        }

        return fallback;
    }

    private static double ReadDouble(Dictionary<string, string> values, string key, double fallback, double min, double max)
    {
        if (values.TryGetValue(key, out var raw)
            && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            && parsed >= min && parsed <= max)
        {
            return parsed;
        }

        return fallback;
    }
}
