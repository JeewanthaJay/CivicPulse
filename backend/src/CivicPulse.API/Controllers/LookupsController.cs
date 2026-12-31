using CivicPulse.Application.Common.Messaging;
using CivicPulse.Application.Dtos;
using CivicPulse.Application.Features.Lookups;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CivicPulse.API.Controllers;

/// <summary>Active lookup lists used by authenticated forms (report issue, assignment dialogs, filters).</summary>
[Route("api/v{version:apiVersion}")]
[Authorize]
public sealed class LookupsController(ISender sender) : ApiControllerBase(sender)
{
    [HttpGet("categories")]
    [ProducesResponseType(typeof(IReadOnlyList<CategoryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CategoryDto>>> GetCategories(CancellationToken cancellationToken) =>
        Ok(await Sender.Send(new GetActiveCategoriesQuery(), cancellationToken));

    [HttpGet("departments")]
    [ProducesResponseType(typeof(IReadOnlyList<DepartmentDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DepartmentDto>>> GetDepartments(CancellationToken cancellationToken) =>
        Ok(await Sender.Send(new GetActiveDepartmentsQuery(), cancellationToken));
}
