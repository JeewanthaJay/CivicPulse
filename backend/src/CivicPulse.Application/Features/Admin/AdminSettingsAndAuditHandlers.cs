using System.Globalization;
using CivicPulse.Application.Common.Exceptions;
using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Application.Common.Messaging;
using CivicPulse.Application.Common.Models;
using CivicPulse.Application.Common.Services;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Constants;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CivicPulse.Application.Features.Admin;

public sealed record GetSystemSettingsQuery : IQuery<IReadOnlyList<SystemSettingDto>>;

public sealed class GetSystemSettingsQueryHandler(
    ISettingsService settings) : IRequestHandler<GetSystemSettingsQuery, IReadOnlyList<SystemSettingDto>>
{
    public Task<IReadOnlyList<SystemSettingDto>> Handle(GetSystemSettingsQuery request, CancellationToken cancellationToken) =>
        settings.GetAllAsync(cancellationToken);
}

public sealed class UpdateSettingsRequestValidator : FluentValidation.AbstractValidator<UpdateSettingsRequest>
{
    public UpdateSettingsRequestValidator()
    {
        RuleFor(request => request.Values).NotEmpty().WithMessage("At least one setting must be provided.");
        RuleForEach(request => request.Values).ChildRules(setting =>
        {
            setting.RuleFor(value => value.Key).NotEmpty()
                .Must(key => SystemSettingKeys.Definitions.Any(definition => definition.Key == key))
                .WithMessage("Unknown setting key.");
            setting.RuleFor(value => value.Value).NotNull().MaximumLength(500);
        });
    }
}

public sealed class UpdateSettingsCommandHandler(
    ISettingsService settings,
    IAppDbContext db,
    AuditService audit) : IRequestHandler<UpdateSettingsRequest, IReadOnlyList<SystemSettingDto>>
{
    public async Task<IReadOnlyList<SystemSettingDto>> Handle(UpdateSettingsRequest request, CancellationToken cancellationToken)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var setting in request.Values)
        {
            var definition = SystemSettingKeys.Definitions.FirstOrDefault(candidate => candidate.Key == setting.Key)
                             ?? throw new BadRequestException($"Unknown setting '{setting.Key}'.");
            var normalized = ValidateValue(definition, setting.Value);
            values[setting.Key] = normalized;
        }

        await settings.UpdateAsync(values, cancellationToken);

        audit.Log("admin.settings_updated", "SystemSetting", null, $"Updated settings: {string.Join(", ", values.Keys)}.");
        await db.SaveChangesAsync(cancellationToken);

        return await settings.GetAllAsync(cancellationToken);
    }

    private static string ValidateValue(SystemSettingKeys.SettingDefinition definition, string rawValue)
    {
        var value = rawValue?.Trim() ?? string.Empty;

        if (definition.ValueType == "int")
        {
            if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var intValue))
            {
                throw new BadRequestException($"Setting '{definition.Key}' must be a whole number.");
            }

            var (min, max) = GetIntRange(definition.Key);
            if (intValue < min || intValue > max)
            {
                throw new BadRequestException($"Setting '{definition.Key}' must be between {min} and {max}.");
            }

            return intValue.ToString(CultureInfo.InvariantCulture);
        }

        if (definition.ValueType == "double")
        {
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var doubleValue))
            {
                throw new BadRequestException($"Setting '{definition.Key}' must be a decimal number.");
            }

            if (doubleValue is < 0.05 or > 0.95)
            {
                throw new BadRequestException($"Setting '{definition.Key}' must be between 0.05 and 0.95.");
            }

            return doubleValue.ToString("0.###", CultureInfo.InvariantCulture);
        }

        return value;
    }

    private static (int Min, int Max) GetIntRange(string key) => key switch
    {
        SystemSettingKeys.DuplicateMaxDistanceMeters => (10, 5000),
        SystemSettingKeys.DuplicateCandidateWindowDays => (1, 365),
        SystemSettingKeys.DuplicateMaxCandidates => (1, 20),
        SystemSettingKeys.MaxImagesPerIssue => (1, 10),
        SystemSettingKeys.MaxImageSizeMb => (1, 20),
        SystemSettingKeys.ReopenWindowDays => (1, 90),
        _ => (0, int.MaxValue)
    };
}

public sealed class GetAuditLogsQueryHandler(
    IAppDbContext db) : IRequestHandler<GetAuditLogsQuery, PagedResult<AuditLogDto>>
{
    public async Task<PagedResult<AuditLogDto>> Handle(GetAuditLogsQuery request, CancellationToken cancellationToken)
    {
        var query = db.AuditLogs.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLowerInvariant();
            query = query.Where(log =>
                log.UserName.ToLower().Contains(term)
                || log.Action.ToLower().Contains(term)
                || log.Details.ToLower().Contains(term)
                || log.EntityType.ToLower().Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(request.Action))
        {
            query = query.Where(log => log.Action == request.Action);
        }

        if (!string.IsNullOrWhiteSpace(request.EntityType))
        {
            query = query.Where(log => log.EntityType == request.EntityType);
        }

        if (request.From is { } from)
        {
            query = query.Where(log => log.CreatedAt >= from);
        }

        if (request.To is { } to)
        {
            query = query.Where(log => log.CreatedAt <= to);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var page = request.NormalizedPage;
        var pageSize = request.NormalizedPageSize;

        var items = await query
            .OrderByDescending(log => log.CreatedAt)
            .ThenByDescending(log => log.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(log => new AuditLogDto(
                log.Id,
                log.UserId,
                log.UserName,
                log.Action,
                log.EntityType,
                log.EntityId,
                log.Details,
                log.IpAddress,
                log.CreatedAt))
            .ToListAsync(cancellationToken);

        return PagedResult<AuditLogDto>.Create(items, page, pageSize, totalCount);
    }
}

public sealed record GetAuditLogActionsQuery : IQuery<IReadOnlyList<string>>;

public sealed class GetAuditLogActionsQueryHandler(
    IAppDbContext db) : IRequestHandler<GetAuditLogActionsQuery, IReadOnlyList<string>>
{
    public async Task<IReadOnlyList<string>> Handle(GetAuditLogActionsQuery request, CancellationToken cancellationToken) =>
        await db.AuditLogs.AsNoTracking().Select(log => log.Action).Distinct().OrderBy(action => action).ToListAsync(cancellationToken);
}
