using CivicPulse.Application.Common.Messaging;
using CivicPulse.Application.Dtos;
using CivicPulse.Application.Features.Notifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CivicPulse.API.Controllers;

[Route("api/v{version:apiVersion}/notifications")]
[Authorize]
public sealed class NotificationsController(ISender sender) : ApiControllerBase(sender)
{
    /// <summary>Returns the caller's notifications. Users can only ever see their own notifications.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(NotificationPageDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<NotificationPageDto>> GetAll([FromQuery] bool unreadOnly = false, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken cancellationToken = default) =>
        Ok(await Sender.Send(new GetNotificationsQuery(unreadOnly, page, pageSize), cancellationToken));

    [HttpPut("{id:guid}/read")]
    [ProducesResponseType(typeof(NotificationDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<NotificationDto>> MarkRead(Guid id, CancellationToken cancellationToken) =>
        Ok(await Sender.Send(new MarkNotificationReadCommand(id), cancellationToken));

    [HttpPut("read-all")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> MarkAllRead(CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(new MarkAllNotificationsReadCommand(), cancellationToken);
        return Ok(new { updated });
    }
}
