using CivicPulse.Domain.Exceptions;

namespace CivicPulse.Domain.Entities;

/// <summary>
/// Records assignment of an issue to a department and a staff member.
/// The active assignment is the single row with <see cref="IsActive"/> = true; reassignment deactivates it and adds a new row.
/// </summary>
public class IssueAssignment
{
    public const int RemarksMaxLength = 1000;

    public Guid Id { get; private set; }
    public Guid IssueId { get; private set; }
    public Issue? Issue { get; private set; }
    public Guid DepartmentId { get; private set; }
    public Department? Department { get; private set; }
    public Guid AssignedToId { get; private set; }
    public ApplicationUser? AssignedTo { get; private set; }
    public Guid AssignedById { get; private set; }
    public ApplicationUser? AssignedBy { get; private set; }
    public string Remarks { get; private set; } = string.Empty;
    public DateTime AssignedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public DateTime? EndedAt { get; private set; }
    public bool IsActive { get; private set; } = true;

    private IssueAssignment()
    {
    }

    public static IssueAssignment Create(
        Guid issueId,
        Guid departmentId,
        Guid assignedToId,
        Guid assignedById,
        string? remarks,
        DateTime nowUtc)
    {
        if (issueId == Guid.Empty || departmentId == Guid.Empty || assignedToId == Guid.Empty || assignedById == Guid.Empty)
        {
            throw new DomainException("An assignment requires an issue, department, staff member and assigner.");
        }

        return new IssueAssignment
        {
            Id = Guid.NewGuid(),
            IssueId = issueId,
            DepartmentId = departmentId,
            AssignedToId = assignedToId,
            AssignedById = assignedById,
            Remarks = NormalizeRemarks(remarks),
            AssignedAt = nowUtc,
            UpdatedAt = nowUtc,
            IsActive = true
        };
    }

    public void Update(Guid departmentId, Guid assignedToId, string? remarks, DateTime nowUtc)
    {
        if (!IsActive)
        {
            throw new DomainException("A closed assignment cannot be modified.");
        }

        if (departmentId == Guid.Empty || assignedToId == Guid.Empty)
        {
            throw new DomainException("Department and staff member are required.");
        }

        DepartmentId = departmentId;
        AssignedToId = assignedToId;
        Remarks = NormalizeRemarks(remarks);
        UpdatedAt = nowUtc;
    }

    public void Deactivate(DateTime nowUtc)
    {
        if (!IsActive)
        {
            return;
        }

        IsActive = false;
        EndedAt = nowUtc;
        UpdatedAt = nowUtc;
    }

    private static string NormalizeRemarks(string? remarks)
    {
        var value = remarks?.Trim() ?? string.Empty;
        if (value.Length > RemarksMaxLength)
        {
            throw new DomainException($"Assignment remarks cannot exceed {RemarksMaxLength} characters.");
        }

        return value;
    }
}
