using CivicPulse.API.Services;
using CivicPulse.Application.Common.Messaging;
using CivicPulse.Application.Common.Models;
using CivicPulse.Application.Dtos;
using CivicPulse.Application.Features.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CivicPulse.API.Controllers;

[Route("api/v{version:apiVersion}/admin")]
[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
public sealed class AdminController(ISender sender) : ApiControllerBase(sender)
{
    // ----- Users -----------------------------------------------------------

    [HttpGet("users")]
    [ProducesResponseType(typeof(PagedResult<AdminUserDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<AdminUserDto>>> GetUsers([FromQuery] GetUsersQuery query, CancellationToken cancellationToken) =>
        Ok(await Sender.Send(query, cancellationToken));

    [HttpPost("users")]
    [ProducesResponseType(typeof(AdminUserDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<AdminUserDto>> CreateUser([FromBody] CreateUserRequest request, CancellationToken cancellationToken)
    {
        var user = await Sender.Send(
            new CreateUserCommand(request.FirstName, request.LastName, request.Email, request.Password, request.Role, request.DepartmentId, request.PhoneNumber),
            cancellationToken);
        return StatusCode(StatusCodes.Status201Created, user);
    }

    [HttpPut("users/{id:guid}")]
    [ProducesResponseType(typeof(AdminUserDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminUserDto>> UpdateUser(Guid id, [FromBody] UpdateUserRequest request, CancellationToken cancellationToken) =>
        Ok(await Sender.Send(
            new UpdateUserCommand(id, request.FirstName, request.LastName, request.Role, request.DepartmentId, request.IsActive, request.PhoneNumber),
            cancellationToken));

    // ----- Departments -----------------------------------------------------

    [HttpGet("departments")]
    [ProducesResponseType(typeof(IReadOnlyList<DepartmentDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DepartmentDto>>> GetDepartments(CancellationToken cancellationToken) =>
        Ok(await Sender.Send(new GetAllDepartmentsQuery(), cancellationToken));

    [HttpPost("departments")]
    [ProducesResponseType(typeof(DepartmentDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<DepartmentDto>> CreateDepartment([FromBody] CreateDepartmentRequest request, CancellationToken cancellationToken)
    {
        var department = await Sender.Send(request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, department);
    }

    [HttpPut("departments/{id:guid}")]
    [ProducesResponseType(typeof(DepartmentDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<DepartmentDto>> UpdateDepartment(Guid id, [FromBody] UpdateDepartmentRequest request, CancellationToken cancellationToken) =>
        Ok(await Sender.Send(
            new UpdateDepartmentCommand(id, request.Name, request.Code, request.Description, request.ContactEmail, request.ContactPhone, request.IsActive),
            cancellationToken));

    // ----- Categories ------------------------------------------------------

    [HttpGet("categories")]
    [ProducesResponseType(typeof(IReadOnlyList<AdminCategoryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AdminCategoryDto>>> GetCategories(CancellationToken cancellationToken) =>
        Ok(await Sender.Send(new GetAllCategoriesQuery(), cancellationToken));

    [HttpPost("categories")]
    [ProducesResponseType(typeof(AdminCategoryDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<AdminCategoryDto>> CreateCategory([FromBody] CreateCategoryRequest request, CancellationToken cancellationToken)
    {
        var category = await Sender.Send(request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, category);
    }

    [HttpPut("categories/{id:guid}")]
    [ProducesResponseType(typeof(AdminCategoryDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminCategoryDto>> UpdateCategory(Guid id, [FromBody] UpdateCategoryRequest request, CancellationToken cancellationToken) =>
        Ok(await Sender.Send(new UpdateCategoryCommand(id, request.Name, request.Description, request.IsActive), cancellationToken));

    // ----- System settings -------------------------------------------------

    [HttpGet("settings")]
    [ProducesResponseType(typeof(IReadOnlyList<SystemSettingDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<SystemSettingDto>>> GetSettings(CancellationToken cancellationToken) =>
        Ok(await Sender.Send(new GetSystemSettingsQuery(), cancellationToken));

    [HttpPut("settings")]
    [ProducesResponseType(typeof(IReadOnlyList<SystemSettingDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<SystemSettingDto>>> UpdateSettings([FromBody] UpdateSettingsRequest request, CancellationToken cancellationToken) =>
        Ok(await Sender.Send(request, cancellationToken));

    // ----- Audit logs ------------------------------------------------------

    [HttpGet("audit-logs")]
    [ProducesResponseType(typeof(PagedResult<AuditLogDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<AuditLogDto>>> GetAuditLogs([FromQuery] GetAuditLogsQuery query, CancellationToken cancellationToken) =>
        Ok(await Sender.Send(query, cancellationToken));

    [HttpGet("audit-logs/actions")]
    [ProducesResponseType(typeof(IReadOnlyList<string>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<string>>> GetAuditLogActions(CancellationToken cancellationToken) =>
        Ok(await Sender.Send(new GetAuditLogActionsQuery(), cancellationToken));
}
