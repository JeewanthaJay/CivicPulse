using CivicPulse.Application.Common.Exceptions;
using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Application.Common.Mapping;
using CivicPulse.Application.Common.Messaging;
using CivicPulse.Application.Common.Services;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CivicPulse.Application.Features.Admin;

public sealed record GetAllCategoriesQuery : IQuery<IReadOnlyList<AdminCategoryDto>>;

public sealed class GetAllCategoriesQueryHandler(
    IAppDbContext db) : IRequestHandler<GetAllCategoriesQuery, IReadOnlyList<AdminCategoryDto>>
{
    public async Task<IReadOnlyList<AdminCategoryDto>> Handle(GetAllCategoriesQuery request, CancellationToken cancellationToken)
    {
        return await db.Categories
            .AsNoTracking()
            .OrderBy(category => category.Name)
            .Select(category => new AdminCategoryDto(
                category.Id,
                category.Name,
                category.Description,
                category.IsActive,
                db.Issues.Count(issue => issue.CategoryId == category.Id)))
            .ToListAsync(cancellationToken);
    }
}

public sealed class CreateCategoryCommandHandler(
    IAppDbContext db,
    AuditService audit,
    TimeProvider clock) : IRequestHandler<CreateCategoryRequest, AdminCategoryDto>
{
    public async Task<AdminCategoryDto> Handle(CreateCategoryRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();
        if (await db.Categories.AnyAsync(category => category.Name.ToLower() == name.ToLower(), cancellationToken))
        {
            throw new ConflictException("A category with this name already exists.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var category = IssueCategory.Create(name, request.Description, now);
        db.Categories.Add(category);

        audit.Log("admin.category_created", "IssueCategory", category.Id, $"Category '{category.Name}' created.");
        await db.SaveChangesAsync(cancellationToken);

        return category.ToAdminDto(0);
    }
}

public sealed record UpdateCategoryCommand(
    Guid CategoryId,
    string Name,
    string? Description,
    bool IsActive) : ICommand<AdminCategoryDto>;

public sealed class UpdateCategoryCommandHandler(
    IAppDbContext db,
    AuditService audit,
    TimeProvider clock) : IRequestHandler<UpdateCategoryCommand, AdminCategoryDto>
{
    public async Task<AdminCategoryDto> Handle(UpdateCategoryCommand request, CancellationToken cancellationToken)
    {
        var category = await db.Categories.FirstOrDefaultAsync(candidate => candidate.Id == request.CategoryId, cancellationToken)
                       ?? throw new NotFoundException("IssueCategory", request.CategoryId);

        var name = request.Name.Trim();
        if (await db.Categories.AnyAsync(other => other.Id != category.Id && other.Name.ToLower() == name.ToLower(), cancellationToken))
        {
            throw new ConflictException("A category with this name already exists.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        category.Update(name, request.Description, now);
        if (category.IsActive != request.IsActive)
        {
            category.SetActive(request.IsActive, now);
        }

        audit.Log(
            "admin.category_updated",
            "IssueCategory",
            category.Id,
            $"Category '{category.Name}' updated; active: {category.IsActive}.");
        await db.SaveChangesAsync(cancellationToken);

        var issueCount = await db.Issues.CountAsync(issue => issue.CategoryId == category.Id, cancellationToken);
        return category.ToAdminDto(issueCount);
    }
}
