using CivicPulse.API.Services;
using CivicPulse.Application.Common.Messaging;
using CivicPulse.Application.Common.Models;
using CivicPulse.Application.Dtos;
using CivicPulse.Application.Features.Assignments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CivicPulse.API.Controllers;

[Route("api/v{version:apiVersion}/assignments")]
[Authorize]
public sealed class AssignmentsController(ISender sender) : ApiControllerBase(sender)
{
    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.ManagerOrAdmin)]
    [ProducesResponseType(typeof(AssignmentDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<AssignmentDto>> Create([FromBody] CreateAssignmentRequest request, CancellationToken cancellationToken)
    {
        var assignment = await Sender.Send(request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, assignment);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = AuthorizationPolicies.ManagerOrAdmin)]
    [ProducesResponseType(typeof(AssignmentDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AssignmentDto>> Update(Guid id, [FromBody] UpdateAssignmentRequest request, CancellationToken cancellationToken) =>
        Ok(await Sender.Send(new UpdateAssignmentCommand(id, request.DepartmentId, request.AssignedToId, request.Remarks), cancellationToken));

    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.StaffOrAbove)]
    [ProducesResponseType(typeof(PagedResult<AssignmentDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<AssignmentDto>>> GetAll([FromQuery] GetAssignmentsQuery query, CancellationToken cancellationToken) =>
        Ok(await Sender.Send(query, cancellationToken));

    /// <summary>Active staff members that can be assigned issues, optionally filtered by department.</summary>
    [HttpGet("staff")]
    [Authorize(Policy = AuthorizationPolicies.ManagerOrAdmin)]
    [ProducesResponseType(typeof(IReadOnlyList<AssignmentCandidateDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AssignmentCandidateDto>>> GetStaff([FromQuery] Guid? departmentId, CancellationToken cancellationToken) =>
        Ok(await Sender.Send(new GetStaffQuery { DepartmentId = departmentId }, cancellationToken));
}
