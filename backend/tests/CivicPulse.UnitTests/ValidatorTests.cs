using CivicPulse.Application.Dtos;
using CivicPulse.Application.Features.Admin;
using CivicPulse.Application.Features.Assignments;
using CivicPulse.Application.Features.Auth;
using CivicPulse.Application.Features.Issues;
using CivicPulse.Domain.Constants;
using CivicPulse.Domain.Entities;
using CivicPulse.Domain.Enums;
using CivicPulse.Domain.Security;
using CivicPulse.UnitTests.Infrastructure;
using FluentValidation.TestHelper;

namespace CivicPulse.UnitTests;

public sealed class ValidatorTests
{
    // ---------------------------------------------------------------------
    // Registration, login and account security
    // ---------------------------------------------------------------------

    [Fact]
    public void RegisterRequestValidator_accepts_a_well_formed_registration_with_and_without_phone()
    {
        new RegisterRequestValidator()
            .TestValidate(new RegisterRequest("Nimal", "Perera", "nimal@example.test", "Str0ng#Passw0rd"))
            .ShouldNotHaveAnyValidationErrors();

        new RegisterRequestValidator()
            .TestValidate(new RegisterRequest("Nimal", "Perera", "nimal@example.test", "Str0ng#Passw0rd", "+94 77 123 4567"))
            .ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData("", "Perera", "nimal@example.test", "Str0ng#Passw0rd")]
    [InlineData("N", "Perera", "nimal@example.test", "Str0ng#Passw0rd")]
    [InlineData("Nimal", "", "nimal@example.test", "Str0ng#Passw0rd")]
    [InlineData("Nimal", "P", "nimal@example.test", "Str0ng#Passw0rd")]
    [InlineData("Nimal", "Perera", "", "Str0ng#Passw0rd")]
    [InlineData("Nimal", "Perera", "not-an-email", "Str0ng#Passw0rd")]
    [InlineData("Nimal", "Perera", "nimal@example.test", "")]
    [InlineData("Nimal", "Perera", "nimal@example.test", "Sh0rt#")]
    [InlineData("Nimal", "Perera", "nimal@example.test", "str0ng#passw0rd")]
    [InlineData("Nimal", "Perera", "nimal@example.test", "STR0NG#PASSW0RD")]
    [InlineData("Nimal", "Perera", "nimal@example.test", "Strong#Passwords")]
    [InlineData("Nimal", "Perera", "nimal@example.test", "Str0ngPassw0rd")]
    public void RegisterRequestValidator_rejects_invalid_names_emails_and_passwords(string firstName, string lastName, string email, string password)
    {
        var result = new RegisterRequestValidator().Validate(new RegisterRequest(firstName, lastName, email, password));
        Assert.False(result.IsValid);
    }

    [Fact]
    public void RegisterRequestValidator_reports_the_specific_password_requirement_that_failed()
    {
        var missingUpper = new RegisterRequestValidator().TestValidate(new RegisterRequest("Nimal", "Perera", "nimal@example.test", "str0ng#passw0rd"));
        missingUpper.ShouldHaveValidationErrorFor(request => request.Password).WithErrorMessage("Password must contain at least one uppercase letter.");

        var missingLower = new RegisterRequestValidator().TestValidate(new RegisterRequest("Nimal", "Perera", "nimal@example.test", "STR0NG#PASSW0RD"));
        missingLower.ShouldHaveValidationErrorFor(request => request.Password).WithErrorMessage("Password must contain at least one lowercase letter.");

        var missingDigit = new RegisterRequestValidator().TestValidate(new RegisterRequest("Nimal", "Perera", "nimal@example.test", "Strong#Passwords"));
        missingDigit.ShouldHaveValidationErrorFor(request => request.Password).WithErrorMessage("Password must contain at least one digit.");

        var missingSymbol = new RegisterRequestValidator().TestValidate(new RegisterRequest("Nimal", "Perera", "nimal@example.test", "Str0ngPassw0rd"));
        missingSymbol.ShouldHaveValidationErrorFor(request => request.Password).WithErrorMessage("Password must contain at least one special character.");

        // The maximum length is inclusive at 128 and rejected at 129.
        new RegisterRequestValidator()
            .TestValidate(new RegisterRequest("Nimal", "Perera", "nimal@example.test", "Aa1#" + new string('x', 124)))
            .ShouldNotHaveAnyValidationErrors();
        new RegisterRequestValidator()
            .TestValidate(new RegisterRequest("Nimal", "Perera", "nimal@example.test", "Aa1#" + new string('x', 125)))
            .ShouldHaveValidationErrorFor(request => request.Password);
    }

    [Fact]
    public void RegisterRequestValidator_validates_the_optional_phone_number_format_and_length()
    {
        foreach (var phone in new[] { "+94 77 123 4567", "(011) 222-3333", "0771234567", null, "", "   " })
        {
            new RegisterRequestValidator()
                .TestValidate(new RegisterRequest("Nimal", "Perera", "nimal@example.test", "Str0ng#Passw0rd", phone))
                .ShouldNotHaveAnyValidationErrors();
        }

        foreach (var phone in new[] { "call-me-maybe", "0771234567abc", "077-123-4567<script>", "<0771234567>" })
        {
            new RegisterRequestValidator()
                .TestValidate(new RegisterRequest("Nimal", "Perera", "nimal@example.test", "Str0ng#Passw0rd", phone))
                .ShouldHaveValidationErrorFor(request => request.PhoneNumber)
                .WithErrorMessage("Phone number contains invalid characters.");
        }

        // 20 characters are accepted; 21 are rejected.
        new RegisterRequestValidator()
            .TestValidate(new RegisterRequest("Nimal", "Perera", "nimal@example.test", "Str0ng#Passw0rd", new string('1', 20)))
            .ShouldNotHaveAnyValidationErrors();
        new RegisterRequestValidator()
            .TestValidate(new RegisterRequest("Nimal", "Perera", "nimal@example.test", "Str0ng#Passw0rd", new string('1', 21)))
            .ShouldHaveValidationErrorFor(request => request.PhoneNumber);
    }

    [Fact]
    public void LoginRequestValidator_requires_a_plausible_email_and_a_non_empty_password_within_the_limit()
    {
        new LoginRequestValidator().TestValidate(new LoginRequest("nimal@example.test", "any-password")).ShouldNotHaveAnyValidationErrors();

        new LoginRequestValidator().TestValidate(new LoginRequest("", "any-password")).ShouldHaveValidationErrorFor(request => request.Email);
        new LoginRequestValidator().TestValidate(new LoginRequest("not-an-email", "any-password")).ShouldHaveValidationErrorFor(request => request.Email);
        new LoginRequestValidator().TestValidate(new LoginRequest("nimal@example.test", "")).ShouldHaveValidationErrorFor(request => request.Password);
        new LoginRequestValidator().TestValidate(new LoginRequest("nimal@example.test", new string('p', 129))).ShouldHaveValidationErrorFor(request => request.Password);
        new LoginRequestValidator().TestValidate(new LoginRequest("nimal@example.test", new string('p', 128))).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void ResetPasswordRequestValidator_requires_email_token_and_a_strong_new_password()
    {
        new ResetPasswordRequestValidator()
            .TestValidate(new ResetPasswordRequest("nimal@example.test", "reset-token", "N3w#Passw0rd"))
            .ShouldNotHaveAnyValidationErrors();

        new ResetPasswordRequestValidator().TestValidate(new ResetPasswordRequest("", "token", "N3w#Passw0rd")).ShouldHaveValidationErrorFor(request => request.Email);
        new ResetPasswordRequestValidator().TestValidate(new ResetPasswordRequest("nimal@example.test", "", "N3w#Passw0rd")).ShouldHaveValidationErrorFor(request => request.Token);
        new ResetPasswordRequestValidator().TestValidate(new ResetPasswordRequest("nimal@example.test", new string('t', 2049), "N3w#Passw0rd")).ShouldHaveValidationErrorFor(request => request.Token);
        new ResetPasswordRequestValidator().TestValidate(new ResetPasswordRequest("nimal@example.test", "token", "weak")).ShouldHaveValidationErrorFor(request => request.NewPassword);
    }

    [Fact]
    public void ChangePasswordRequestValidator_requires_a_different_strong_password()
    {
        new ChangePasswordRequestValidator()
            .TestValidate(new ChangePasswordRequest("Current#Pass1", "N3w#Passw0rd"))
            .ShouldNotHaveAnyValidationErrors();

        // Reusing the current password is refused with a dedicated message.
        new ChangePasswordRequestValidator()
            .TestValidate(new ChangePasswordRequest("Current#Pass1", "Current#Pass1"))
            .ShouldHaveValidationErrorFor(request => request.NewPassword)
            .WithErrorMessage("The new password must be different from the current password.");

        new ChangePasswordRequestValidator().TestValidate(new ChangePasswordRequest("", "N3w#Passw0rd")).ShouldHaveValidationErrorFor(request => request.CurrentPassword);
        new ChangePasswordRequestValidator().TestValidate(new ChangePasswordRequest("Current#Pass1", "weak")).ShouldHaveValidationErrorFor(request => request.NewPassword);
        new ChangePasswordRequestValidator().TestValidate(new ChangePasswordRequest("Current#Pass1", new string('p', 129) + "A1#")).ShouldHaveValidationErrorFor(request => request.NewPassword);
    }

    [Fact]
    public void UpdateProfileRequestValidator_validates_names_and_optional_phone()
    {
        new UpdateProfileRequestValidator().TestValidate(new UpdateProfileRequest("Nimal", "Perera")).ShouldNotHaveAnyValidationErrors();
        new UpdateProfileRequestValidator().TestValidate(new UpdateProfileRequest("Nimal", "Perera", "+94 77 123 4567")).ShouldNotHaveAnyValidationErrors();
        new UpdateProfileRequestValidator().TestValidate(new UpdateProfileRequest("N", "Perera")).ShouldHaveValidationErrorFor(request => request.FirstName);
        new UpdateProfileRequestValidator().TestValidate(new UpdateProfileRequest("Nimal", "")).ShouldHaveValidationErrorFor(request => request.LastName);
        new UpdateProfileRequestValidator().TestValidate(new UpdateProfileRequest("Nimal", "Perera", "invalid phone!")).ShouldHaveValidationErrorFor(request => request.PhoneNumber);
    }

    [Fact]
    public void PasswordRules_describe_the_password_policy()
    {
        Assert.Equal(8, PasswordRules.MinLength);
        Assert.Equal(128, PasswordRules.MaxLength);
        Assert.True(PasswordRules.HasUpper("aBc"));
        Assert.False(PasswordRules.HasUpper("abc1!"));
        Assert.True(PasswordRules.HasLower("AbC"));
        Assert.False(PasswordRules.HasLower("ABC1!"));
        Assert.True(PasswordRules.HasDigit("abcD1!"));
        Assert.False(PasswordRules.HasDigit("abcDe!"));
        Assert.True(PasswordRules.HasSymbol("abcD1!"));
        Assert.False(PasswordRules.HasSymbol("abcD12"));
        Assert.False(PasswordRules.HasSymbol(""));
    }

    // ---------------------------------------------------------------------
    // Issue reporting and editing
    // ---------------------------------------------------------------------

    private static CreateIssueRequest ValidIssueRequest() => new(
        "Deep pothole on Galle Road",
        "A large pothole has opened in front of the market and vehicles are swerving to avoid it every morning.",
        DomainFixtures.CategoryId,
        IssuePriority.High,
        6.9271,
        79.8612,
        "Galle Road, Colombo 03");

    [Fact]
    public void CreateIssueRequestValidator_accepts_a_complete_request_and_boundary_values()
    {
        new CreateIssueRequestValidator().TestValidate(ValidIssueRequest()).ShouldNotHaveAnyValidationErrors();

        // Boundary values: 5/150 title, 20/4000 description, 3/300 address, extreme coordinates, lowest priority.
        new CreateIssueRequestValidator().TestValidate(new CreateIssueRequest(
                new string('t', 5), new string('d', 20), DomainFixtures.CategoryId, IssuePriority.Low, -90, -180, new string('a', 3)))
            .ShouldNotHaveAnyValidationErrors();
        new CreateIssueRequestValidator().TestValidate(new CreateIssueRequest(
                new string('t', 150), new string('d', 4000), DomainFixtures.CategoryId, IssuePriority.Critical, 90, 180, new string('a', 300)))
            .ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void CreateIssueRequestValidator_rejects_missing_or_out_of_range_fields()
    {
        var validator = new CreateIssueRequestValidator();

        validator.TestValidate(ValidIssueRequest() with { Title = "" }).ShouldHaveValidationErrorFor(request => request.Title);
        validator.TestValidate(ValidIssueRequest() with { Title = "abcd" }).ShouldHaveValidationErrorFor(request => request.Title);
        validator.TestValidate(ValidIssueRequest() with { Title = "     " }).ShouldHaveValidationErrorFor(request => request.Title);
        validator.TestValidate(ValidIssueRequest() with { Title = new string('t', 151) }).ShouldHaveValidationErrorFor(request => request.Title);

        validator.TestValidate(ValidIssueRequest() with { Description = "" }).ShouldHaveValidationErrorFor(request => request.Description);
        validator.TestValidate(ValidIssueRequest() with { Description = new string('d', 19) }).ShouldHaveValidationErrorFor(request => request.Description);
        validator.TestValidate(ValidIssueRequest() with { Description = new string('d', 4001) }).ShouldHaveValidationErrorFor(request => request.Description);

        validator.TestValidate(ValidIssueRequest() with { CategoryId = Guid.Empty })
            .ShouldHaveValidationErrorFor(request => request.CategoryId)
            .WithErrorMessage("Please select an issue category.");

        validator.TestValidate(ValidIssueRequest() with { Priority = (IssuePriority)0 })
            .ShouldHaveValidationErrorFor(request => request.Priority)
            .WithErrorMessage("Please select a valid priority.");
        validator.TestValidate(ValidIssueRequest() with { Priority = (IssuePriority)99 }).ShouldHaveValidationErrorFor(request => request.Priority);

        validator.TestValidate(ValidIssueRequest() with { Latitude = 90.0001 })
            .ShouldHaveValidationErrorFor(request => request.Latitude)
            .WithErrorMessage("Latitude must be between -90 and 90.");
        validator.TestValidate(ValidIssueRequest() with { Latitude = -90.0001 }).ShouldHaveValidationErrorFor(request => request.Latitude);
        validator.TestValidate(ValidIssueRequest() with { Longitude = 180.0001 })
            .ShouldHaveValidationErrorFor(request => request.Longitude)
            .WithErrorMessage("Longitude must be between -180 and 180.");
        validator.TestValidate(ValidIssueRequest() with { Longitude = -180.0001 }).ShouldHaveValidationErrorFor(request => request.Longitude);

        validator.TestValidate(ValidIssueRequest() with { Address = "" }).ShouldHaveValidationErrorFor(request => request.Address);
        validator.TestValidate(ValidIssueRequest() with { Address = "ab" }).ShouldHaveValidationErrorFor(request => request.Address);
        validator.TestValidate(ValidIssueRequest() with { Address = "   " }).ShouldHaveValidationErrorFor(request => request.Address);
        validator.TestValidate(ValidIssueRequest() with { Address = new string('a', 301) }).ShouldHaveValidationErrorFor(request => request.Address);
    }

    [Fact]
    public void UpdateIssueCommandValidator_requires_the_issue_id_and_valid_content()
    {
        var valid = new UpdateIssueCommand(DomainFixtures.ManagerId, "Corrected title", new string('d', 30), DomainFixtures.CategoryId, IssuePriority.Medium);
        new UpdateIssueCommandValidator().TestValidate(valid).ShouldNotHaveAnyValidationErrors();

        var validator = new UpdateIssueCommandValidator();
        validator.TestValidate(valid with { IssueId = Guid.Empty }).ShouldHaveValidationErrorFor(command => command.IssueId);
        validator.TestValidate(valid with { Title = "    " }).ShouldHaveValidationErrorFor(command => command.Title);
        validator.TestValidate(valid with { Title = "abcd" }).ShouldHaveValidationErrorFor(command => command.Title);
        validator.TestValidate(valid with { Description = new string('d', 19) }).ShouldHaveValidationErrorFor(command => command.Description);
        validator.TestValidate(valid with { CategoryId = Guid.Empty }).ShouldHaveValidationErrorFor(command => command.CategoryId);
        validator.TestValidate(valid with { Priority = (IssuePriority)42 }).ShouldHaveValidationErrorFor(command => command.Priority);
    }

    [Fact]
    public void ChangeIssueStatusCommandValidator_requires_a_known_status_and_bounded_remarks()
    {
        var valid = new ChangeIssueStatusCommand(DomainFixtures.ManagerId, IssueStatus.UnderReview, "Looking into it");
        new ChangeIssueStatusCommandValidator().TestValidate(valid).ShouldNotHaveAnyValidationErrors();
        // Remarks are optional and may be omitted entirely.
        new ChangeIssueStatusCommandValidator().TestValidate(new ChangeIssueStatusCommand(DomainFixtures.ManagerId, IssueStatus.Approved)).ShouldNotHaveAnyValidationErrors();

        var validator = new ChangeIssueStatusCommandValidator();
        validator.TestValidate(valid with { IssueId = Guid.Empty }).ShouldHaveValidationErrorFor(command => command.IssueId);
        // Status 0, -1 and 999 are all outside the defined enum values.
        foreach (var invalidStatus in new[] { (IssueStatus)0, (IssueStatus)(-1), (IssueStatus)999 })
        {
            validator.TestValidate(valid with { NewStatus = invalidStatus })
                .ShouldHaveValidationErrorFor(command => command.NewStatus)
                .WithErrorMessage("Please select a valid status.");
        }

        validator.TestValidate(valid with { Remarks = new string('r', 1000) }).ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(valid with { Remarks = new string('r', 1001) }).ShouldHaveValidationErrorFor(command => command.Remarks);
    }

    [Fact]
    public void AddIssueCommentCommandValidator_requires_an_issue_and_a_non_blank_bounded_body()
    {
        var valid = new AddIssueCommentCommand(DomainFixtures.ManagerId, "Crew has been dispatched.", IsInternal: false);
        var validator = new AddIssueCommentCommandValidator();
        validator.TestValidate(valid).ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(valid with { Body = new string('c', 2000), IsInternal = true }).ShouldNotHaveAnyValidationErrors();

        validator.TestValidate(valid with { IssueId = Guid.Empty }).ShouldHaveValidationErrorFor(command => command.IssueId);
        validator.TestValidate(valid with { Body = "" }).ShouldHaveValidationErrorFor(command => command.Body);
        validator.TestValidate(valid with { Body = "   " })
            .ShouldHaveValidationErrorFor(command => command.Body)
            .WithErrorMessage("A comment cannot be blank.");
        validator.TestValidate(valid with { Body = new string('c', 2001) }).ShouldHaveValidationErrorFor(command => command.Body);
    }

    [Fact]
    public void CheckDuplicatesRequestValidator_requires_a_category_valid_coordinates_and_enough_text()
    {
        var valid = new CheckDuplicatesRequest(DomainFixtures.CategoryId, 6.9271, 79.8612, "Deep pothole", "A large pothole is blocking the road");
        var validator = new CheckDuplicatesRequestValidator();
        validator.TestValidate(valid).ShouldNotHaveAnyValidationErrors();

        validator.TestValidate(valid with { CategoryId = Guid.Empty }).ShouldHaveValidationErrorFor(request => request.CategoryId);
        validator.TestValidate(valid with { Latitude = 91 }).ShouldHaveValidationErrorFor(request => request.Latitude);
        validator.TestValidate(valid with { Longitude = -181 }).ShouldHaveValidationErrorFor(request => request.Longitude);
        // Duplicate pre-checks use a shorter title (3+) and description (10+) minimum than a full report.
        validator.TestValidate(valid with { Title = "ab" }).ShouldHaveValidationErrorFor(request => request.Title);
        validator.TestValidate(valid with { Title = "abc" }).ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(valid with { Description = "too short" }).ShouldHaveValidationErrorFor(request => request.Description);
        validator.TestValidate(valid with { Description = "0123456789" }).ShouldNotHaveAnyValidationErrors();
    }

    // ---------------------------------------------------------------------
    // Assignments
    // ---------------------------------------------------------------------

    [Fact]
    public void Assignment_validators_require_targets_and_bound_remarks()
    {
        var create = new CreateAssignmentRequest(Guid.NewGuid(), DomainFixtures.DepartmentId, DomainFixtures.StaffId, new string('r', 1000));
        var createValidator = new CreateAssignmentRequestValidator();
        createValidator.TestValidate(create).ShouldNotHaveAnyValidationErrors();
        createValidator.TestValidate(create with { IssueId = Guid.Empty }).ShouldHaveValidationErrorFor(request => request.IssueId).WithErrorMessage("An issue must be selected.");
        createValidator.TestValidate(create with { DepartmentId = Guid.Empty }).ShouldHaveValidationErrorFor(request => request.DepartmentId).WithErrorMessage("A department must be selected.");
        createValidator.TestValidate(create with { AssignedToId = Guid.Empty }).ShouldHaveValidationErrorFor(request => request.AssignedToId).WithErrorMessage("A staff member must be selected.");
        createValidator.TestValidate(create with { Remarks = new string('r', 1001) }).ShouldHaveValidationErrorFor(request => request.Remarks);

        var update = new UpdateAssignmentCommand(Guid.NewGuid(), DomainFixtures.DepartmentId, DomainFixtures.SecondStaffId, new string('r', 1000));
        var updateValidator = new UpdateAssignmentCommandValidator();
        updateValidator.TestValidate(update).ShouldNotHaveAnyValidationErrors();
        updateValidator.TestValidate(update with { AssignmentId = Guid.Empty }).ShouldHaveValidationErrorFor(command => command.AssignmentId);
        updateValidator.TestValidate(update with { DepartmentId = Guid.Empty }).ShouldHaveValidationErrorFor(command => command.DepartmentId).WithErrorMessage("A department must be selected.");
        updateValidator.TestValidate(update with { AssignedToId = Guid.Empty }).ShouldHaveValidationErrorFor(command => command.AssignedToId).WithErrorMessage("A staff member must be selected.");
        updateValidator.TestValidate(update with { Remarks = new string('r', 1001) }).ShouldHaveValidationErrorFor(command => command.Remarks);
    }

    // ---------------------------------------------------------------------
    // Admin user, department, category management
    // ---------------------------------------------------------------------

    [Fact]
    public void CreateUserCommandValidator_enforces_roles_and_password_policy()
    {
        var validator = new CreateUserCommandValidator();
        foreach (var role in AppRoles.All)
        {
            validator.TestValidate(new CreateUserCommand("Nimal", "Perera", "nimal@example.test", "Str0ng#Passw0rd", role))
                .ShouldNotHaveAnyValidationErrors();
        }

        var valid = new CreateUserCommand("Nimal", "Perera", "nimal@example.test", "Str0ng#Passw0rd", AppRoles.Staff, DomainFixtures.DepartmentId, "+94 77 123 4567");
        validator.TestValidate(valid).ShouldNotHaveAnyValidationErrors();

        foreach (var invalidRole in new[] { "", " ", "admin", "ADMIN", "Citizen ", "Mayor", "SuperAdmin" })
        {
            validator.TestValidate(valid with { Role = invalidRole })
                .ShouldHaveValidationErrorFor(command => command.Role)
                .WithErrorMessage("Role must be one of: Citizen, Staff, DepartmentManager, Admin.");
        }

        validator.TestValidate(valid with { FirstName = "N" }).ShouldHaveValidationErrorFor(command => command.FirstName);
        validator.TestValidate(valid with { LastName = "" }).ShouldHaveValidationErrorFor(command => command.LastName);
        validator.TestValidate(valid with { Email = "bad" }).ShouldHaveValidationErrorFor(command => command.Email);
        validator.TestValidate(valid with { Password = "weak" }).ShouldHaveValidationErrorFor(command => command.Password);
        validator.TestValidate(valid with { PhoneNumber = "abc" }).ShouldHaveValidationErrorFor(command => command.PhoneNumber);
    }

    [Fact]
    public void UpdateUserCommandValidator_requires_user_id_names_and_a_known_role()
    {
        var validator = new UpdateUserCommandValidator();
        var valid = new UpdateUserCommand(DomainFixtures.StaffId, "Nimal", "Perera", AppRoles.DepartmentManager, DomainFixtures.DepartmentId, true, null);
        validator.TestValidate(valid).ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(valid with { PhoneNumber = "+94 11 222 3333" }).ShouldNotHaveAnyValidationErrors();

        validator.TestValidate(valid with { UserId = Guid.Empty }).ShouldHaveValidationErrorFor(command => command.UserId);
        validator.TestValidate(valid with { FirstName = " " }).ShouldHaveValidationErrorFor(command => command.FirstName);
        validator.TestValidate(valid with { LastName = new string('l', 81) }).ShouldHaveValidationErrorFor(command => command.LastName);
        validator.TestValidate(valid with { Role = "Root" }).ShouldHaveValidationErrorFor(command => command.Role);
        validator.TestValidate(valid with { PhoneNumber = "not a phone" }).ShouldHaveValidationErrorFor(command => command.PhoneNumber);
    }

    [Fact]
    public void Department_validators_check_name_code_pattern_and_optional_contact_details()
    {
        var createValidator = new CreateDepartmentRequestValidator();
        var validCreate = new CreateDepartmentRequest("Road Maintenance", "RDM", "Fixes roads and drains", "roads@civicpulse.test", "+94 11 222 3333");
        createValidator.TestValidate(validCreate).ShouldNotHaveAnyValidationErrors();
        // Contact details are optional; blank strings are allowed and skipped by the email rule.
        createValidator.TestValidate(new CreateDepartmentRequest("Roads", "RD", null, null, null)).ShouldNotHaveAnyValidationErrors();
        createValidator.TestValidate(new CreateDepartmentRequest("Roads", "RD", null, "", "")).ShouldNotHaveAnyValidationErrors();

        createValidator.TestValidate(validCreate with { Name = "R" }).ShouldHaveValidationErrorFor(request => request.Name);
        createValidator.TestValidate(validCreate with { Name = new string('n', 121) }).ShouldHaveValidationErrorFor(request => request.Name);
        foreach (var invalidCode in new[] { "", "R", "1234567890123", "ROAD MAINT", "RD@1", "RD/1", "R&D" })
        {
            createValidator.TestValidate(validCreate with { Code = invalidCode }).ShouldHaveValidationErrorFor(request => request.Code);
        }

        foreach (var validCode in new[] { "RD", "rd", "RD-01", "RD_01", "123456789012" })
        {
            createValidator.TestValidate(validCreate with { Code = validCode }).ShouldNotHaveAnyValidationErrors();
        }

        createValidator.TestValidate(validCreate with { Description = new string('d', 501) }).ShouldHaveValidationErrorFor(request => request.Description);
        createValidator.TestValidate(validCreate with { ContactEmail = "not-an-email" }).ShouldHaveValidationErrorFor(request => request.ContactEmail);
        createValidator.TestValidate(validCreate with { ContactPhone = new string('9', 31) }).ShouldHaveValidationErrorFor(request => request.ContactPhone);

        var updateValidator = new DepartmentRequestValidator();
        var validUpdate = new UpdateDepartmentCommand(DomainFixtures.DepartmentId, "Road Maintenance", "RDM", null, null, null, true);
        updateValidator.TestValidate(validUpdate).ShouldNotHaveAnyValidationErrors();
        updateValidator.TestValidate(validUpdate with { DepartmentId = Guid.Empty }).ShouldHaveValidationErrorFor(command => command.DepartmentId);
        updateValidator.TestValidate(validUpdate with { Name = "" }).ShouldHaveValidationErrorFor(command => command.Name);
        updateValidator.TestValidate(validUpdate with { Code = "bad code!" }).ShouldHaveValidationErrorFor(command => command.Code);
        updateValidator.TestValidate(validUpdate with { ContactEmail = "bad" }).ShouldHaveValidationErrorFor(command => command.ContactEmail);
    }

    [Fact]
    public void Category_validators_check_name_bounds_and_description_length()
    {
        var createValidator = new CreateCategoryRequestValidator();
        createValidator.TestValidate(new CreateCategoryRequest("Potholes", "Road surface damage")).ShouldNotHaveAnyValidationErrors();
        createValidator.TestValidate(new CreateCategoryRequest(new string('c', 2), null)).ShouldNotHaveAnyValidationErrors();
        createValidator.TestValidate(new CreateCategoryRequest(new string('c', 100), new string('d', 500))).ShouldNotHaveAnyValidationErrors();
        createValidator.TestValidate(new CreateCategoryRequest("P", null)).ShouldHaveValidationErrorFor(request => request.Name);
        createValidator.TestValidate(new CreateCategoryRequest("", null)).ShouldHaveValidationErrorFor(request => request.Name);
        createValidator.TestValidate(new CreateCategoryRequest(new string('c', 101), null)).ShouldHaveValidationErrorFor(request => request.Name);
        createValidator.TestValidate(new CreateCategoryRequest("Potholes", new string('d', 501))).ShouldHaveValidationErrorFor(request => request.Description);

        var updateValidator = new UpdateCategoryCommandValidator();
        var valid = new UpdateCategoryCommand(DomainFixtures.CategoryId, "Potholes", null, false);
        updateValidator.TestValidate(valid).ShouldNotHaveAnyValidationErrors();
        updateValidator.TestValidate(valid with { CategoryId = Guid.Empty }).ShouldHaveValidationErrorFor(command => command.CategoryId);
        updateValidator.TestValidate(valid with { Name = "P" }).ShouldHaveValidationErrorFor(command => command.Name);
        updateValidator.TestValidate(valid with { Description = new string('d', 501) }).ShouldHaveValidationErrorFor(command => command.Description);
    }

    // ---------------------------------------------------------------------
    // System settings
    // ---------------------------------------------------------------------

    [Fact]
    public void Every_documented_setting_has_a_definition_with_a_parseable_default()
    {
        string[] expectedKeys =
        [
            SystemSettingKeys.DuplicateMaxDistanceMeters,
            SystemSettingKeys.DuplicateMinTextSimilarity,
            SystemSettingKeys.DuplicateCandidateWindowDays,
            SystemSettingKeys.DuplicateMaxCandidates,
            SystemSettingKeys.MaxImagesPerIssue,
            SystemSettingKeys.MaxImageSizeMb,
            SystemSettingKeys.ReopenWindowDays
        ];

        Assert.Equal(expectedKeys.OrderBy(key => key), SystemSettingKeys.Definitions.Select(definition => definition.Key).OrderBy(key => key));
        Assert.Equal(expectedKeys.Length, SystemSettingKeys.Definitions.Select(definition => definition.Key).Distinct().Count());
        foreach (var definition in SystemSettingKeys.Definitions)
        {
            Assert.False(string.IsNullOrWhiteSpace(definition.Description));
            Assert.Contains(definition.ValueType, new[] { "int", "double" });
            Assert.False(string.IsNullOrWhiteSpace(definition.DefaultValue));
            if (definition.ValueType == "int")
            {
                Assert.True(int.TryParse(definition.DefaultValue, out _), $"{definition.Key} default is not an integer.");
            }
            else
            {
                Assert.True(double.TryParse(definition.DefaultValue, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _), $"{definition.Key} default is not a decimal.");
            }
        }

        // Safe defaults match the documented values in the domain constants.
        Assert.Equal("150", SystemSettingKeys.Definitions.Single(d => d.Key == SystemSettingKeys.DuplicateMaxDistanceMeters).DefaultValue);
        Assert.Equal("0.45", SystemSettingKeys.Definitions.Single(d => d.Key == SystemSettingKeys.DuplicateMinTextSimilarity).DefaultValue);
        Assert.Equal("5", SystemSettingKeys.Definitions.Single(d => d.Key == SystemSettingKeys.MaxImagesPerIssue).DefaultValue);
        Assert.Equal("14", SystemSettingKeys.Definitions.Single(d => d.Key == SystemSettingKeys.ReopenWindowDays).DefaultValue);
        Assert.Equal(1000, IssueAssignment.RemarksMaxLength);
    }

    [Fact]
    public void UpdateSettingsRequestValidator_accepts_known_keys_and_rejects_empty_unknown_or_oversized_values()
    {
        var validator = new UpdateSettingsRequestValidator();

        var valid = new UpdateSettingsRequest(
        [
            new SettingValueDto(SystemSettingKeys.MaxImagesPerIssue, "8"),
            new SettingValueDto(SystemSettingKeys.DuplicateMinTextSimilarity, "0.6"),
            new SettingValueDto(SystemSettingKeys.DuplicateMaxDistanceMeters, new string('9', 500))
        ]);
        validator.TestValidate(valid).ShouldNotHaveAnyValidationErrors();

        validator.TestValidate(new UpdateSettingsRequest([]))
            .ShouldHaveValidationErrorFor(request => request.Values)
            .WithErrorMessage("At least one setting must be provided.");

        // An unknown key is rejected wherever it appears in the batch.
        var unknownKey = new UpdateSettingsRequest(
        [
            new SettingValueDto(SystemSettingKeys.MaxImagesPerIssue, "8"),
            new SettingValueDto("Issues.UnknownSetting", "1")
        ]);
        validator.TestValidate(unknownKey).ShouldHaveValidationErrorFor("Values[1].Key").WithErrorMessage("Unknown setting key.");

        // Keys are matched exactly: wrong casing and whitespace padding are unknown.
        foreach (var nearMiss in new[] { "issues.maximagesperissue", " Issues.MaxImagesPerIssue", "Issues.MaxImagesPerIssue ", "ReopenWindowDays", "" })
        {
            validator.TestValidate(new UpdateSettingsRequest([new SettingValueDto(nearMiss, "1")]))
                .ShouldHaveValidationErrorFor("Values[0].Key")
                .WithErrorMessage("Unknown setting key.");
        }

        // A null value fails the NotNull rule; 501 characters fail the length rule.
        validator.TestValidate(new UpdateSettingsRequest([new SettingValueDto(SystemSettingKeys.MaxImagesPerIssue, null!)]))
            .ShouldHaveValidationErrorFor("Values[0].Value");
        validator.TestValidate(new UpdateSettingsRequest([new SettingValueDto(SystemSettingKeys.MaxImagesPerIssue, new string('1', 501))]))
            .ShouldHaveValidationErrorFor("Values[0].Value");

        // Every documented key is accepted by the shape validator (range checks happen in the handler).
        foreach (var definition in SystemSettingKeys.Definitions)
        {
            validator.TestValidate(new UpdateSettingsRequest([new SettingValueDto(definition.Key, definition.DefaultValue)]))
                .ShouldNotHaveAnyValidationErrors();
        }
    }
}
