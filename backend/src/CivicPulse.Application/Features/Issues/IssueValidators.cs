using CivicPulse.Application.Dtos;
using FluentValidation;

namespace CivicPulse.Application.Features.Issues;

public sealed class CreateIssueRequestValidator : AbstractValidator<CreateIssueRequest>
{
    public CreateIssueRequestValidator()
    {
        RuleFor(request => request.Title).NotEmpty().Must(value => !string.IsNullOrWhiteSpace(value)).Length(5, 150);
        RuleFor(request => request.Description).NotEmpty().Must(value => !string.IsNullOrWhiteSpace(value)).Length(20, 4000);
        RuleFor(request => request.CategoryId).NotEmpty().WithMessage("Please select an issue category.");
        RuleFor(request => request.Priority).IsInEnum().WithMessage("Please select a valid priority.");
        RuleFor(request => request.Latitude).InclusiveBetween(-90, 90).WithMessage("Latitude must be between -90 and 90.");
        RuleFor(request => request.Longitude).InclusiveBetween(-180, 180).WithMessage("Longitude must be between -180 and 180.");
        RuleFor(request => request.Address).NotEmpty().Must(value => !string.IsNullOrWhiteSpace(value)).Length(3, 300);
    }
}

// The Sender runs validators registered for the concrete request type it dispatches. The edit, status and comment
// endpoints dispatch commands (UpdateIssueCommand, ChangeIssueStatusCommand, AddIssueCommentCommand), so the
// validators below target those command records directly.
public sealed class UpdateIssueCommandValidator : AbstractValidator<UpdateIssueCommand>
{
    public UpdateIssueCommandValidator()
    {
        RuleFor(request => request.IssueId).NotEmpty();
        RuleFor(request => request.Title).NotEmpty().Must(value => !string.IsNullOrWhiteSpace(value)).Length(5, 150);
        RuleFor(request => request.Description).NotEmpty().Must(value => !string.IsNullOrWhiteSpace(value)).Length(20, 4000);
        RuleFor(request => request.CategoryId).NotEmpty();
        RuleFor(request => request.Priority).IsInEnum();
    }
}

public sealed class ChangeIssueStatusCommandValidator : AbstractValidator<ChangeIssueStatusCommand>
{
    public ChangeIssueStatusCommandValidator()
    {
        RuleFor(request => request.IssueId).NotEmpty();
        RuleFor(request => request.NewStatus).IsInEnum().WithMessage("Please select a valid status.");
        RuleFor(request => request.Remarks).MaximumLength(1000);
    }
}

public sealed class AddIssueCommentCommandValidator : AbstractValidator<AddIssueCommentCommand>
{
    public AddIssueCommentCommandValidator()
    {
        RuleFor(request => request.IssueId).NotEmpty();
        RuleFor(request => request.Body)
            .NotEmpty()
            .Must(body => !string.IsNullOrWhiteSpace(body)).WithMessage("A comment cannot be blank.")
            .Length(1, 2000);
    }
}

public sealed class CheckDuplicatesRequestValidator : AbstractValidator<CheckDuplicatesRequest>
{
    public CheckDuplicatesRequestValidator()
    {
        RuleFor(request => request.CategoryId).NotEmpty();
        RuleFor(request => request.Latitude).InclusiveBetween(-90, 90);
        RuleFor(request => request.Longitude).InclusiveBetween(-180, 180);
        RuleFor(request => request.Title).NotEmpty().Length(3, 150);
        RuleFor(request => request.Description).NotEmpty().Length(10, 4000);
    }
}
