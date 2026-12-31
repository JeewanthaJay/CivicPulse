using CivicPulse.Domain.Enums;
using CivicPulse.Domain.Exceptions;
using CivicPulse.Domain.ValueObjects;
using CivicPulse.Domain.Workflows;

namespace CivicPulse.Domain.Entities;

/// <summary>
/// Aggregate root for a reported community issue. All state changes go through methods that
/// enforce invariants and record status history.
/// </summary>
public class Issue
{
    public const int TitleMinLength = 5;
    public const int TitleMaxLength = 150;
    public const int DescriptionMinLength = 20;
    public const int DescriptionMaxLength = 4000;
    public const int AddressMaxLength = 300;

    public Guid Id { get; private set; }
    public string ReferenceNumber { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public Guid CategoryId { get; private set; }
    public IssueCategory? Category { get; private set; }
    public IssuePriority Priority { get; private set; }
    public IssueStatus Status { get; private set; }
    public double Latitude { get; private set; }
    public double Longitude { get; private set; }
    public string Address { get; private set; } = string.Empty;
    public Guid ReporterId { get; private set; }
    public ApplicationUser? Reporter { get; private set; }
    public Guid? DepartmentId { get; private set; }
    public Department? Department { get; private set; }
    public Guid? AssignedToId { get; private set; }
    public ApplicationUser? AssignedTo { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public DateTime? ResolvedAt { get; private set; }
    public DateTime? ResolutionConfirmedAt { get; private set; }
    public DateTime? RejectedAt { get; private set; }

    /// <summary>Optimistic concurrency token, incremented on every mutation.</summary>
    public int Version { get; private set; }

    public ICollection<IssueImage> Images { get; private set; } = new List<IssueImage>();
    public ICollection<IssueAssignment> Assignments { get; private set; } = new List<IssueAssignment>();
    public ICollection<IssueStatusHistory> StatusHistory { get; private set; } = new List<IssueStatusHistory>();
    public ICollection<IssueComment> Comments { get; private set; } = new List<IssueComment>();

    private Issue()
    {
    }

    public GeoCoordinate Coordinate => new(Latitude, Longitude);

    public bool IsResolutionConfirmed => ResolutionConfirmedAt is not null;

    public bool HasActiveAssignment => DepartmentId is not null && AssignedToId is not null;

    public static Issue Create(
        string referenceNumber,
        string title,
        string description,
        Guid categoryId,
        IssuePriority priority,
        GeoCoordinate coordinate,
        string address,
        Guid reporterId,
        DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(referenceNumber))
        {
            throw new DomainException("An issue reference number is required.");
        }

        if (categoryId == Guid.Empty)
        {
            throw new DomainException("An issue category is required.");
        }

        if (reporterId == Guid.Empty)
        {
            throw new DomainException("A reporter is required.");
        }

        EnsureUtc(nowUtc);

        var (normalizedTitle, normalizedDescription, normalizedAddress) = ValidateContent(title, description, address);

        if (!Enum.IsDefined(priority))
        {
            throw new DomainException("A valid issue priority is required.");
        }

        var issue = new Issue
        {
            Id = Guid.NewGuid(),
            ReferenceNumber = referenceNumber.Trim().ToUpperInvariant(),
            Title = normalizedTitle,
            Description = normalizedDescription,
            CategoryId = categoryId,
            Priority = priority,
            Status = IssueStatus.Submitted,
            Latitude = coordinate.Latitude,
            Longitude = coordinate.Longitude,
            Address = normalizedAddress,
            ReporterId = reporterId,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        issue.StatusHistory.Add(IssueStatusHistory.Record(issue.Id, null, IssueStatus.Submitted, reporterId, nowUtc, "Issue reported"));
        return issue;
    }

    /// <summary>Allows the reporter to correct the report while it is still untouched by staff.</summary>
    public void UpdateDetails(string title, string description, Guid categoryId, IssuePriority priority, DateTime nowUtc)
    {
        EnsureUtc(nowUtc);

        if (Status != IssueStatus.Submitted)
        {
            throw new DomainException("Only issues that are still awaiting review can be edited.");
        }

        if (categoryId == Guid.Empty)
        {
            throw new DomainException("An issue category is required.");
        }

        if (!Enum.IsDefined(priority))
        {
            throw new DomainException("A valid issue priority is required.");
        }

        var (normalizedTitle, normalizedDescription, _) = ValidateContent(title, description, Address);
        Title = normalizedTitle;
        Description = normalizedDescription;
        CategoryId = categoryId;
        Priority = priority;
        Touch(nowUtc);
    }

    /// <summary>
    /// Performs a workflow status transition. Role/ownership permissions are enforced by the application layer.
    /// </summary>
    public void ChangeStatus(IssueStatus newStatus, Guid changedById, string? remarks, DateTime nowUtc)
    {
        EnsureUtc(nowUtc);

        if (changedById == Guid.Empty)
        {
            throw new DomainException("A status change requires an actor.");
        }

        if (!Enum.IsDefined(newStatus))
        {
            throw new DomainException("Unknown issue status.");
        }

        if (!IssueWorkflow.CanTransition(Status, newStatus))
        {
            throw new InvalidStatusTransitionException(Status, newStatus);
        }

        if (newStatus == IssueStatus.Assigned && !HasActiveAssignment)
        {
            throw new DomainException("An issue needs an assigned department and staff member before it can be marked as Assigned. Use the assignment workflow.");
        }

        ApplyStatusChange(newStatus, changedById, remarks, nowUtc);
    }

    /// <summary>
    /// Assigns or reassigns the issue. Issues in Approved/Reopened move to Assigned (recorded in history);
    /// reassigning an Assigned/InProgress issue keeps the current status.
    /// </summary>
    public void Assign(Guid departmentId, Guid assignedToId, Guid assignedById, string? remarks, DateTime nowUtc)
    {
        EnsureUtc(nowUtc);

        if (departmentId == Guid.Empty || assignedToId == Guid.Empty || assignedById == Guid.Empty)
        {
            throw new DomainException("An assignment requires a department, a staff member and an assigner.");
        }

        if (Status is not (IssueStatus.Approved or IssueStatus.Reopened or IssueStatus.Assigned or IssueStatus.InProgress))
        {
            throw new DomainException($"Issues in status '{Status}' cannot be assigned. Approve or reopen the issue first.");
        }

        DepartmentId = departmentId;
        AssignedToId = assignedToId;

        if (Status is IssueStatus.Approved or IssueStatus.Reopened)
        {
            var historyRemarks = string.IsNullOrWhiteSpace(remarks) ? "Issue assigned" : remarks.Trim();
            ApplyStatusChange(IssueStatus.Assigned, assignedById, historyRemarks, nowUtc);
        }
        else
        {
            Touch(nowUtc);
        }
    }

    /// <summary>The reporter confirms that the resolution actually fixed the problem.</summary>
    public void ConfirmResolution(Guid userId, DateTime nowUtc)
    {
        EnsureUtc(nowUtc);

        if (userId != ReporterId)
        {
            throw new DomainException("Only the citizen who reported the issue can confirm its resolution.");
        }

        if (Status != IssueStatus.Resolved)
        {
            throw new DomainException("Only resolved issues can have their resolution confirmed.");
        }

        if (ResolutionConfirmedAt is not null)
        {
            throw new DomainException("The resolution has already been confirmed.");
        }

        ResolutionConfirmedAt = nowUtc;
        Touch(nowUtc);
    }

    public void AddImage(IssueImage image)
    {
        ArgumentNullException.ThrowIfNull(image);

        if (image.IssueId != Id)
        {
            throw new DomainException("The image does not belong to this issue.");
        }

        Images.Add(image);
    }

    private void ApplyStatusChange(IssueStatus newStatus, Guid changedById, string? remarks, DateTime nowUtc)
    {
        var previous = Status;
        Status = newStatus;

        switch (newStatus)
        {
            case IssueStatus.Resolved:
                ResolvedAt = nowUtc;
                ResolutionConfirmedAt = null;
                break;
            case IssueStatus.Reopened:
                ResolvedAt = null;
                ResolutionConfirmedAt = null;
                break;
            case IssueStatus.Rejected:
                RejectedAt = nowUtc;
                break;
        }

        StatusHistory.Add(IssueStatusHistory.Record(Id, previous, newStatus, changedById, nowUtc, remarks));
        Touch(nowUtc);
    }

    private void Touch(DateTime nowUtc)
    {
        UpdatedAt = nowUtc;
        Version++;
    }

    private static (string Title, string Description, string Address) ValidateContent(string title, string description, string address)
    {
        var normalizedTitle = title?.Trim() ?? string.Empty;
        if (normalizedTitle.Length is < TitleMinLength or > TitleMaxLength)
        {
            throw new DomainException($"Title must be between {TitleMinLength} and {TitleMaxLength} characters.");
        }

        var normalizedDescription = description?.Trim() ?? string.Empty;
        if (normalizedDescription.Length is < DescriptionMinLength or > DescriptionMaxLength)
        {
            throw new DomainException($"Description must be between {DescriptionMinLength} and {DescriptionMaxLength} characters.");
        }

        var normalizedAddress = address?.Trim() ?? string.Empty;
        if (normalizedAddress.Length is < 3 or > AddressMaxLength)
        {
            throw new DomainException($"Address must be between 3 and {AddressMaxLength} characters.");
        }

        return (normalizedTitle, normalizedDescription, normalizedAddress);
    }

    private static void EnsureUtc(DateTime value)
    {
        if (value.Kind != DateTimeKind.Utc)
        {
            throw new DomainException("Timestamps must be provided in UTC.");
        }
    }
}
