using CivicPulse.Application.Common.Models;
using CivicPulse.Application.Common.Messaging;
using CivicPulse.Domain.Enums;

namespace CivicPulse.Application.Dtos;

public sealed record AssignmentDto(
    Guid Id,
    Guid IssueId,
    string IssueReference,
    string IssueTitle,
    IssueStatus IssueStatus,
    Guid DepartmentId,
    string DepartmentName,
    Guid AssignedToId,
    string AssignedToName,
    Guid AssignedById,
    string AssignedByName,
    string Remarks,
    DateTime AssignedAt,
    DateTime UpdatedAt,
    DateTime? EndedAt,
    bool IsActive);

public sealed record CreateAssignmentRequest(
    Guid IssueId,
    Guid DepartmentId,
    Guid AssignedToId,
    string? Remarks = null) : ICommand<AssignmentDto>;

public sealed record UpdateAssignmentRequest(
    Guid DepartmentId,
    Guid AssignedToId,
    string? Remarks = null) : ICommand<AssignmentDto>;

public sealed record GetAssignmentsQuery : PagedQuery, IQuery<PagedResult<AssignmentDto>>
{
    public Guid? IssueId { get; init; }
    public Guid? DepartmentId { get; init; }
    public Guid? AssignedToId { get; init; }
    public bool? ActiveOnly { get; init; }
}

public sealed class GetStaffQuery : IQuery<IReadOnlyList<AssignmentCandidateDto>>
{
    public Guid? DepartmentId { get; init; }
}

public sealed record AssignmentCandidateDto(
    Guid Id,
    string FullName,
    string Email,
    Guid? DepartmentId,
    string? DepartmentName,
    bool IsActive,
    int ActiveAssignments);
