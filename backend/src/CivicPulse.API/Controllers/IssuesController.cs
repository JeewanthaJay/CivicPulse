using CivicPulse.Application.Common.Messaging;
using CivicPulse.Application.Common.Models;
using CivicPulse.Application.Dtos;
using CivicPulse.Application.Features.Issues;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CivicPulse.API.Controllers;

[Route("api/v{version:apiVersion}/issues")]
[Authorize]
public sealed class IssuesController(ISender sender) : ApiControllerBase(sender)
{
    private const long MaxImageRequestBytes = 50 * 1024 * 1024;

    /// <summary>Reports a new community issue. Possible duplicates are returned for advisory review (never merged automatically).</summary>
    [HttpPost]
    [ProducesResponseType(typeof(CreateIssueResult), StatusCodes.Status201Created)]
    public async Task<ActionResult<CreateIssueResult>> Create([FromBody] CreateIssueRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(request, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = result.Issue.Id, version = "1" }, result);
    }

    /// <summary>Lists issues visible to the caller (scoped by role) with pagination, filtering and sorting.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<IssueSummaryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<IssueSummaryDto>>> GetAll([FromQuery] GetIssuesQuery query, CancellationToken cancellationToken) =>
        Ok(await Sender.Send(query, cancellationToken));

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(IssueDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<IssueDetailDto>> GetById(Guid id, CancellationToken cancellationToken) =>
        Ok(await Sender.Send(new GetIssueByIdQuery(id), cancellationToken));

    /// <summary>Allows the reporter to correct a report while it is still in Submitted status.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(IssueDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<IssueDetailDto>> Update(Guid id, [FromBody] UpdateIssueRequest request, CancellationToken cancellationToken) =>
        Ok(await Sender.Send(new UpdateIssueCommand(id, request.Title, request.Description, request.CategoryId, request.Priority), cancellationToken));

    [HttpPost("{id:guid}/images")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxImageRequestBytes)]
    [ProducesResponseType(typeof(IssueDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<IssueDetailDto>> UploadImages(Guid id, [FromForm(Name = "files")] List<IFormFile> files, CancellationToken cancellationToken)
    {
        var uploads = files
            .Select(file => new ImageUpload(file.FileName, file.ContentType, file.Length, file.OpenReadStream()))
            .ToList();

        var result = await Sender.Send(new AddIssueImagesCommand(id, uploads), cancellationToken);
        return Ok(result);
    }

    [HttpGet("{id:guid}/history")]
    [ProducesResponseType(typeof(IReadOnlyList<IssueHistoryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<IssueHistoryDto>>> GetHistory(Guid id, CancellationToken cancellationToken) =>
        Ok(await Sender.Send(new GetIssueHistoryQuery(id), cancellationToken));

    [HttpGet("{id:guid}/comments")]
    [ProducesResponseType(typeof(IReadOnlyList<IssueCommentDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<IssueCommentDto>>> GetComments(Guid id, CancellationToken cancellationToken) =>
        Ok(await Sender.Send(new GetIssueCommentsQuery(id), cancellationToken));

    [HttpPost("{id:guid}/comments")]
    [ProducesResponseType(typeof(IssueCommentDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<IssueCommentDto>> AddComment(Guid id, [FromBody] AddCommentRequest request, CancellationToken cancellationToken)
    {
        var comment = await Sender.Send(new AddIssueCommentCommand(id, request.Body, request.IsInternal), cancellationToken);
        return StatusCode(StatusCodes.Status201Created, comment);
    }

    /// <summary>Changes the issue status following the workflow rules for the caller's role.</summary>
    [HttpPost("{id:guid}/status")]
    [ProducesResponseType(typeof(IssueDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<IssueDetailDto>> ChangeStatus(Guid id, [FromBody] ChangeIssueStatusRequest request, CancellationToken cancellationToken) =>
        Ok(await Sender.Send(new ChangeIssueStatusCommand(id, request.NewStatus, request.Remarks), cancellationToken));

    /// <summary>The reporting citizen confirms that a resolved issue has actually been fixed.</summary>
    [HttpPost("{id:guid}/confirm-resolution")]
    [ProducesResponseType(typeof(IssueDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<IssueDetailDto>> ConfirmResolution(Guid id, CancellationToken cancellationToken) =>
        Ok(await Sender.Send(new ConfirmIssueResolutionCommand(id), cancellationToken));

    [HttpGet("{id:guid}/duplicates")]
    [ProducesResponseType(typeof(IReadOnlyList<DuplicateCandidateDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DuplicateCandidateDto>>> GetDuplicates(Guid id, CancellationToken cancellationToken) =>
        Ok(await Sender.Send(new GetIssueDuplicatesQuery(id), cancellationToken));

    /// <summary>Community map points with privacy-rounded coordinates and density cells.</summary>
    [HttpGet("map")]
    [ProducesResponseType(typeof(IssueMapDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<IssueMapDto>> GetMap([FromQuery] GetIssueMapQuery query, CancellationToken cancellationToken) =>
        Ok(await Sender.Send(query, cancellationToken));

    /// <summary>Pre-submission duplicate check used by the report form to warn citizens before they submit.</summary>
    [HttpPost("check-duplicates")]
    [ProducesResponseType(typeof(IReadOnlyList<DuplicateCandidateDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DuplicateCandidateDto>>> CheckDuplicates([FromBody] CheckDuplicatesRequest request, CancellationToken cancellationToken) =>
        Ok(await Sender.Send(request, cancellationToken));
}
