using CivicPulse.Application.Common.Models;
using CivicPulse.Application.Common.Messaging;
using CivicPulse.Domain.Enums;

namespace CivicPulse.Application.Dtos;

public sealed record IssueImageDto(
    Guid Id,
    string Url,
    string OriginalFileName,
    string ContentType,
    long SizeBytes,
    DateTime CreatedAt);

public sealed record IssuePermissionDto(
    bool CanEdit,
    bool CanChangeStatus,
    bool CanAssign,
    bool CanComment,
    bool CanUploadImages,
    bool CanConfirmResolution,
    bool CanReopen,
    bool CanViewInternalNotes,
    bool CanViewDuplicates,
    bool IsReporter,
    bool IsAssignedStaff);

public sealed record IssueSummaryDto(
    Guid Id,
    string ReferenceNumber,
    string Title,
    Guid CategoryId,
    string CategoryName,
    IssuePriority Priority,
    IssueStatus Status,
    string Address,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime? ResolvedAt,
    bool IsResolutionConfirmed,
    string ReporterName,
    string? AssignedToName,
    string? DepartmentName,
    int ImageCount,
    int CommentCount);

public sealed record IssueDetailDto(
    Guid Id,
    string ReferenceNumber,
    string Title,
    string Description,
    Guid CategoryId,
    string CategoryName,
    IssuePriority Priority,
    IssueStatus Status,
    double Latitude,
    double Longitude,
    string Address,
    Guid ReporterId,
    string ReporterName,
    Guid? DepartmentId,
    string? DepartmentName,
    Guid? AssignedToId,
    string? AssignedToName,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime? ResolvedAt,
    DateTime? ResolutionConfirmedAt,
    DateTime? RejectedAt,
    IReadOnlyList<IssueImageDto> Images,
    IssuePermissionDto Permissions,
    IReadOnlyList<IssueStatus> AllowedTransitions);

public sealed record IssueHistoryDto(
    Guid Id,
    IssueStatus? FromStatus,
    IssueStatus ToStatus,
    Guid ChangedById,
    string ChangedByName,
    DateTime ChangedAt,
    string? Remarks);

public sealed record IssueCommentDto(
    Guid Id,
    Guid AuthorId,
    string AuthorName,
    string AuthorRole,
    string Body,
    bool IsInternal,
    DateTime CreatedAt);

public sealed record DuplicateCandidateDto(
    Guid IssueId,
    string ReferenceNumber,
    string Title,
    IssueStatus Status,
    DateTime CreatedAt,
    double DistanceMeters,
    double SimilarityScore,
    string Address);

public sealed record CreateIssueResult(
    IssueDetailDto Issue,
    IReadOnlyList<DuplicateCandidateDto> PossibleDuplicates);

public sealed record IssueMapPointDto(
    Guid Id,
    string ReferenceNumber,
    string Title,
    Guid CategoryId,
    string CategoryName,
    IssueStatus Status,
    IssuePriority Priority,
    double Latitude,
    double Longitude,
    DateTime CreatedAt);

public sealed record MapDensityCellDto(double Latitude, double Longitude, int Count);

public sealed record IssueMapDto(
    IReadOnlyList<IssueMapPointDto> Points,
    IReadOnlyList<MapDensityCellDto> DensityCells,
    int TotalCount);

public sealed record CreateIssueRequest(
    string Title,
    string Description,
    Guid CategoryId,
    IssuePriority Priority,
    double Latitude,
    double Longitude,
    string Address) : ICommand<CreateIssueResult>;

public sealed record UpdateIssueRequest(
    string Title,
    string Description,
    Guid CategoryId,
    IssuePriority Priority) : ICommand<IssueDetailDto>;

public sealed record ChangeIssueStatusRequest(
    IssueStatus NewStatus,
    string? Remarks = null) : ICommand<IssueDetailDto>;

public sealed record AddCommentRequest(
    string Body,
    bool IsInternal = false) : ICommand<IssueCommentDto>;

public sealed record CheckDuplicatesRequest(
    Guid CategoryId,
    double Latitude,
    double Longitude,
    string Title,
    string Description) : ICommand<IReadOnlyList<DuplicateCandidateDto>>;

public sealed record GetIssuesQuery : PagedQuery, IQuery<PagedResult<IssueSummaryDto>>
{
    public IssueStatus? Status { get; init; }
    public Guid? CategoryId { get; init; }
    public IssuePriority? Priority { get; init; }
    public Guid? DepartmentId { get; init; }
    public Guid? AssignedToId { get; init; }
    public string? Search { get; init; }
    public DateTime? From { get; init; }
    public DateTime? To { get; init; }
}

public sealed class GetIssueMapQuery : IQuery<IssueMapDto>
{
    public Guid? CategoryId { get; init; }
    public IssueStatus? Status { get; init; }
    public DateTime? From { get; init; }
    public DateTime? To { get; init; }
}
