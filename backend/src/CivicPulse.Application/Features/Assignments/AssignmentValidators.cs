using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Entities;
using FluentValidation;

namespace CivicPulse.Application.Features.Assignments;

public sealed class CreateAssignmentRequestValidator : AbstractValidator<CreateAssignmentRequest>
{
    public CreateAssignmentRequestValidator()
    {
        RuleFor(request => request.IssueId).NotEmpty().WithMessage("An issue must be selected.");
        RuleFor(request => request.DepartmentId).NotEmpty().WithMessage("A department must be selected.");
        RuleFor(request => request.AssignedToId).NotEmpty().WithMessage("A staff member must be selected.");
        RuleFor(request => request.Remarks).MaximumLength(IssueAssignment.RemarksMaxLength);
    }
}

/// <summary>The reassignment endpoint dispatches <see cref="UpdateAssignmentCommand"/>, so validation targets the command.</summary>
public sealed class UpdateAssignmentCommandValidator : AbstractValidator<UpdateAssignmentCommand>
{
    public UpdateAssignmentCommandValidator()
    {
        RuleFor(request => request.AssignmentId).NotEmpty();
        RuleFor(request => request.DepartmentId).NotEmpty().WithMessage("A department must be selected.");
        RuleFor(request => request.AssignedToId).NotEmpty().WithMessage("A staff member must be selected.");
        RuleFor(request => request.Remarks).MaximumLength(IssueAssignment.RemarksMaxLength);
    }
}
