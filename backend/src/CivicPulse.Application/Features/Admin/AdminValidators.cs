using CivicPulse.Application.Dtos;
using CivicPulse.Application.Features.Auth;
using CivicPulse.Domain.Security;
using FluentValidation;

namespace CivicPulse.Application.Features.Admin;

public sealed class CreateUserCommandValidator : AbstractValidator<CreateUserCommand>
{
    public CreateUserCommandValidator()
    {
        RuleFor(command => command.FirstName).NotEmpty().Length(2, 80);
        RuleFor(command => command.LastName).NotEmpty().Length(2, 80);
        RuleFor(command => command.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(command => command.Role).NotEmpty().Must(role => AppRoles.All.Contains(role))
            .WithMessage("Role must be one of: Citizen, Staff, DepartmentManager, Admin.");
        RuleFor(command => command.PhoneNumber).MaximumLength(20)
            .Matches(@"^[0-9+\-\s()]*$").When(command => !string.IsNullOrWhiteSpace(command.PhoneNumber));
        RuleFor(command => command.Password)
            .NotEmpty()
            .Length(PasswordRules.MinLength, PasswordRules.MaxLength)
            .Must(PasswordRules.HasUpper).WithMessage("Password must contain at least one uppercase letter.")
            .Must(PasswordRules.HasLower).WithMessage("Password must contain at least one lowercase letter.")
            .Must(PasswordRules.HasDigit).WithMessage("Password must contain at least one digit.")
            .Must(PasswordRules.HasSymbol).WithMessage("Password must contain at least one special character.");
    }
}

public sealed class UpdateUserCommandValidator : AbstractValidator<UpdateUserCommand>
{
    public UpdateUserCommandValidator()
    {
        RuleFor(command => command.UserId).NotEmpty();
        RuleFor(command => command.FirstName).NotEmpty().Length(2, 80);
        RuleFor(command => command.LastName).NotEmpty().Length(2, 80);
        RuleFor(command => command.Role).NotEmpty().Must(role => AppRoles.All.Contains(role))
            .WithMessage("Role must be one of: Citizen, Staff, DepartmentManager, Admin.");
        RuleFor(command => command.PhoneNumber).MaximumLength(20)
            .Matches(@"^[0-9+\-\s()]*$").When(command => !string.IsNullOrWhiteSpace(command.PhoneNumber));
    }
}

public sealed class DepartmentRequestValidator : AbstractValidator<UpdateDepartmentCommand>
{
    public DepartmentRequestValidator()
    {
        RuleFor(command => command.DepartmentId).NotEmpty();
        RuleFor(command => command.Name).NotEmpty().Length(2, 120);
        RuleFor(command => command.Code).NotEmpty().Length(2, 12).Matches("^[A-Za-z0-9_-]+$")
            .WithMessage("Code may only contain letters, digits, hyphens and underscores.");
        RuleFor(command => command.Description).MaximumLength(500);
        RuleFor(command => command.ContactEmail).MaximumLength(256).EmailAddress()
            .When(command => !string.IsNullOrWhiteSpace(command.ContactEmail));
        RuleFor(command => command.ContactPhone).MaximumLength(30);
    }
}

public sealed class CreateDepartmentRequestValidator : AbstractValidator<CreateDepartmentRequest>
{
    public CreateDepartmentRequestValidator()
    {
        RuleFor(request => request.Name).NotEmpty().Length(2, 120);
        RuleFor(request => request.Code).NotEmpty().Length(2, 12).Matches("^[A-Za-z0-9_-]+$")
            .WithMessage("Code may only contain letters, digits, hyphens and underscores.");
        RuleFor(request => request.Description).MaximumLength(500);
        RuleFor(request => request.ContactEmail).MaximumLength(256).EmailAddress()
            .When(request => !string.IsNullOrWhiteSpace(request.ContactEmail));
        RuleFor(request => request.ContactPhone).MaximumLength(30);
    }
}

public sealed class CreateCategoryRequestValidator : AbstractValidator<CreateCategoryRequest>
{
    public CreateCategoryRequestValidator()
    {
        RuleFor(request => request.Name).NotEmpty().Length(2, 100);
        RuleFor(request => request.Description).MaximumLength(500);
    }
}

public sealed class UpdateCategoryCommandValidator : AbstractValidator<UpdateCategoryCommand>
{
    public UpdateCategoryCommandValidator()
    {
        RuleFor(command => command.CategoryId).NotEmpty();
        RuleFor(command => command.Name).NotEmpty().Length(2, 100);
        RuleFor(command => command.Description).MaximumLength(500);
    }
}
