using CivicPulse.Application.Dtos;
using FluentValidation;

namespace CivicPulse.Application.Features.Auth;

public static class PasswordRules
{
    public const int MinLength = 8;
    public const int MaxLength = 128;

    public static bool HasUpper(string value) => value.Any(char.IsUpper);

    public static bool HasLower(string value) => value.Any(char.IsLower);

    public static bool HasDigit(string value) => value.Any(char.IsDigit);

    public static bool HasSymbol(string value) => value.Any(character => !char.IsLetterOrDigit(character));
}

public sealed class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    public RegisterRequestValidator()
    {
        RuleFor(request => request.FirstName).NotEmpty().Length(2, 80);
        RuleFor(request => request.LastName).NotEmpty().Length(2, 80);
        RuleFor(request => request.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(request => request.PhoneNumber).MaximumLength(20)
            .Matches(@"^[0-9+\-\s()]*$").When(request => !string.IsNullOrWhiteSpace(request.PhoneNumber))
            .WithMessage("Phone number contains invalid characters.");
        RuleFor(request => request.Password)
            .NotEmpty()
            .Length(PasswordRules.MinLength, PasswordRules.MaxLength)
            .Must(PasswordRules.HasUpper).WithMessage("Password must contain at least one uppercase letter.")
            .Must(PasswordRules.HasLower).WithMessage("Password must contain at least one lowercase letter.")
            .Must(PasswordRules.HasDigit).WithMessage("Password must contain at least one digit.")
            .Must(PasswordRules.HasSymbol).WithMessage("Password must contain at least one special character.");
    }
}

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(request => request.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(request => request.Password).NotEmpty().MaximumLength(PasswordRules.MaxLength);
    }
}

public sealed class RefreshRequestValidator : AbstractValidator<RefreshRequest>
{
    public RefreshRequestValidator()
    {
        RuleFor(request => request.RefreshToken).MaximumLength(512);
    }
}

public sealed class ForgotPasswordRequestValidator : AbstractValidator<ForgotPasswordRequest>
{
    public ForgotPasswordRequestValidator()
    {
        RuleFor(request => request.Email).NotEmpty().EmailAddress().MaximumLength(256);
    }
}

public sealed class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator()
    {
        RuleFor(request => request.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(request => request.Token).NotEmpty().MaximumLength(2048);
        RuleFor(request => request.NewPassword)
            .NotEmpty()
            .Length(PasswordRules.MinLength, PasswordRules.MaxLength)
            .Must(PasswordRules.HasUpper).WithMessage("Password must contain at least one uppercase letter.")
            .Must(PasswordRules.HasLower).WithMessage("Password must contain at least one lowercase letter.")
            .Must(PasswordRules.HasDigit).WithMessage("Password must contain at least one digit.")
            .Must(PasswordRules.HasSymbol).WithMessage("Password must contain at least one special character.");
    }
}

public sealed class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(request => request.CurrentPassword).NotEmpty().MaximumLength(PasswordRules.MaxLength);
        RuleFor(request => request.NewPassword)
            .NotEmpty()
            .Length(PasswordRules.MinLength, PasswordRules.MaxLength)
            .Must(PasswordRules.HasUpper).WithMessage("Password must contain at least one uppercase letter.")
            .Must(PasswordRules.HasLower).WithMessage("Password must contain at least one lowercase letter.")
            .Must(PasswordRules.HasDigit).WithMessage("Password must contain at least one digit.")
            .Must(PasswordRules.HasSymbol).WithMessage("Password must contain at least one special character.")
            .NotEqual(request => request.CurrentPassword).WithMessage("The new password must be different from the current password.");
    }
}

public sealed class UpdateProfileRequestValidator : AbstractValidator<UpdateProfileRequest>
{
    public UpdateProfileRequestValidator()
    {
        RuleFor(request => request.FirstName).NotEmpty().Length(2, 80);
        RuleFor(request => request.LastName).NotEmpty().Length(2, 80);
        RuleFor(request => request.PhoneNumber).MaximumLength(20)
            .Matches(@"^[0-9+\-\s()]*$").When(request => !string.IsNullOrWhiteSpace(request.PhoneNumber))
            .WithMessage("Phone number contains invalid characters.");
    }
}
