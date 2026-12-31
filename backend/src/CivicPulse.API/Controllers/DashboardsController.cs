using CivicPulse.API.Services;
using CivicPulse.Application.Common.Messaging;
using CivicPulse.Application.Dtos;
using CivicPulse.Application.Features.Dashboards;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CivicPulse.API.Controllers;

[Route("api/v{version:apiVersion}/dashboard")]
[Authorize]
public sealed class DashboardController(ISender sender) : ApiControllerBase(sender)
{
    [HttpGet("citizen")]
    [ProducesResponseType(typeof(CitizenDashboardDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<CitizenDashboardDto>> GetCitizen(CancellationToken cancellationToken) =>
        Ok(await Sender.Send(new GetCitizenDashboardQuery(), cancellationToken));

    [HttpGet("staff")]
    [Authorize(Policy = AuthorizationPolicies.StaffOrAbove)]
    [ProducesResponseType(typeof(StaffDashboardDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<StaffDashboardDto>> GetStaff(CancellationToken cancellationToken) =>
        Ok(await Sender.Send(new GetStaffDashboardQuery(), cancellationToken));

    [HttpGet("manager")]
    [Authorize(Policy = AuthorizationPolicies.ManagerOrAdmin)]
    [ProducesResponseType(typeof(ManagerDashboardDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ManagerDashboardDto>> GetManager(CancellationToken cancellationToken) =>
        Ok(await Sender.Send(new GetManagerDashboardQuery(), cancellationToken));

    [HttpGet("admin")]
    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    [ProducesResponseType(typeof(AdminDashboardDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminDashboardDto>> GetAdmin(CancellationToken cancellationToken) =>
        Ok(await Sender.Send(new GetAdminDashboardQuery(), cancellationToken));
}
