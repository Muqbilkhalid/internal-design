using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Platform.Api.Problems;
using Platform.Modules.Projects.Application;
using Platform.SharedKernel;

namespace Platform.Api.Controllers;

/// <summary>
/// The client's projects and services (FR-22..FR-34). Role policy Client; every record is also checked for ownership, and a
/// project of another client answers 404. Business rules and status changes are enforced in the service layer.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/projects")]
public sealed class ProjectsController(ProjectsService projects, IdempotencyService idempotency) : ControllerBase
{
    private const string IdempotencyHeader = "Idempotency-Key";

    /// <summary>
    /// The caller's projects (FR-65): a client's own, a freelancer's projects holding a service of theirs, every submitted project for an admin.
    /// Filters: <c>status</c> (DRAFT | ACTIVE | COMPLETED | CANCELLED), <c>past</c> (true = completed or cancelled), <c>serviceStatus</c> (repeat or comma separated),
    /// <c>type</c> (DESIGN | IMPLEMENTATION), <c>catalogServiceId</c>, <c>cityId</c>, <c>freelancerId</c> (admin only; 400 <c>validation_failed</c> for others),
    /// <c>createdFrom</c>/<c>createdTo</c>/<c>updatedFrom</c>/<c>updatedTo</c> (ISO 8601), <c>hasUnread</c> (G2), <c>q</c> (reference or title).
    /// Sort <c>-updatedAt</c> (default), <c>-createdAt</c>, <c>-lastMessageAt</c>. Each item carries <c>unreadMessages</c>, <c>lastMessageAt</c>, <c>lastMessagePreview</c> (G2). Paged.
    /// </summary>
    [HttpGet]
    [Authorize(Policy = Policies.AnyRole)]
    [ProducesResponseType<PagedResult<ProjectSummaryDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List([FromQuery] ProjectListQuery query, CancellationToken cancellationToken = default)
        => Respond(await projects.ListAsync(User.ToCurrentUser(), query, cancellationToken));

    /// <summary>Creates a draft project (FR-24). Only <c>title</c> is required until submission. 400 <c>validation_failed</c>.</summary>
    [HttpPost]
    [Authorize(Policy = Policies.Client)]
    [ProducesResponseType<ProjectDetailDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create([FromBody] ProjectRequest request, CancellationToken cancellationToken)
    {
        var result = await projects.CreateAsync(User.ToCurrentUser(), request, cancellationToken);
        return result.IsSuccess ? Created($"/api/v1/projects/{result.Value.Id}", result.Value) : this.ToResult(result.Error);
    }

    /// <summary>One of the caller's projects with its services, references and spaces (404 when it is not theirs).</summary>
    [HttpGet("{id:guid}")]
    [Authorize(Policy = Policies.AnyRole)]
    [ProducesResponseType<ProjectDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
        => Respond(await projects.GetAsync(User.ToCurrentUser(), id, cancellationToken));

    /// <summary>
    /// Replaces the project fields, spaces and styles. Allowed for a draft, and for an ACTIVE project until work starts (FR-26):
    /// 409 <c>project_edit_locked</c> afterwards, 422 <c>project_closed</c> when completed or cancelled. An ACTIVE project must keep the mandatory fields.
    /// </summary>
    [HttpPut("{id:guid}")]
    [Authorize(Policy = Policies.Client)]
    [ProducesResponseType<ProjectDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Update(Guid id, [FromBody] ProjectRequest request, CancellationToken cancellationToken)
        => Respond(await projects.UpdateAsync(User.ToCurrentUser(), id, request, cancellationToken));

    /// <summary>Deletes a draft project (FR-24). 409 <c>project_not_draft</c> once it was submitted.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = Policies.Client)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var result = await projects.DeleteAsync(User.ToCurrentUser(), id, cancellationToken);
        return result.IsSuccess ? NoContent() : this.ToResult(result.Error);
    }

    /// <summary>
    /// Submits a draft: the project becomes ACTIVE and each service moves to SUBMITTED (T-01) or WAITING_FOR_DESIGN (T-02).
    /// 400 <c>validation_failed</c> lists the missing mandatory fields (FR-23) and designs (FR-30); 409 <c>project_not_draft</c>.
    /// Accepts <c>Idempotency-Key</c>.
    /// </summary>
    [HttpPost("{id:guid}/submit")]
    [Authorize(Policy = Policies.Client)]
    [ProducesResponseType<ProjectDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Submit(Guid id, [FromHeader(Name = IdempotencyHeader)] string? idempotencyKey, CancellationToken cancellationToken)
    {
        var user = User.ToCurrentUser();
        var result = await idempotency.RunAsync(user.Id, idempotencyKey, "projects.submit", new { id }, StatusCodes.Status200OK,
            () => projects.SubmitAsync(user, id, cancellationToken), cancellationToken);
        return Respond(result);
    }

    /// <summary>
    /// Adds a service (FR-29, FR-27). On a draft it stays DRAFT until the project is submitted; on an ACTIVE project it is submitted at
    /// once (SUBMITTED, or WAITING_FOR_DESIGN when linked to a design that is not completed). 422 <c>service_already_requested</c>,
    /// <c>design_link_invalid</c>, <c>catalog_service_invalid</c>, <c>project_closed</c>. Accepts <c>Idempotency-Key</c>.
    /// </summary>
    [HttpPost("{id:guid}/services")]
    [Authorize(Policy = Policies.Client)]
    [ProducesResponseType<ServiceSummaryDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> AddService(Guid id, [FromBody] AddServiceRequest request, [FromHeader(Name = IdempotencyHeader)] string? idempotencyKey, CancellationToken cancellationToken)
    {
        var user = User.ToCurrentUser();
        var result = await idempotency.RunAsync(user.Id, idempotencyKey, "projects.add-service", new { id, request }, StatusCodes.Status201Created,
            () => projects.AddServiceAsync(user, id, request, cancellationToken), cancellationToken);
        return Respond(result);
    }

    /// <summary>Edits the note and design link of a service that is not assigned yet (FR-34).</summary>
    [HttpPut("{id:guid}/services/{serviceId:guid}")]
    [Authorize(Policy = Policies.Client)]
    [ProducesResponseType<ServiceSummaryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> UpdateService(Guid id, Guid serviceId, [FromBody] UpdateServiceRequest request, CancellationToken cancellationToken)
        => Respond(await projects.UpdateServiceAsync(User.ToCurrentUser(), id, serviceId, request, cancellationToken));

    /// <summary>Removes a DRAFT service from a draft project (no history is written). 409 <c>service_not_draft</c> for a submitted service.</summary>
    [HttpDelete("{id:guid}/services/{serviceId:guid}")]
    [Authorize(Policy = Policies.Client)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RemoveService(Guid id, Guid serviceId, CancellationToken cancellationToken)
    {
        var result = await projects.RemoveServiceAsync(User.ToCurrentUser(), id, serviceId, cancellationToken);
        return result.IsSuccess ? NoContent() : this.ToResult(result.Error);
    }

    /// <summary>
    /// Adds a reference: an uploaded file (<c>fileId</c>, purpose <c>project_reference</c>) or an https link; with <c>serviceId</c> it is
    /// the client's own design for an implementation service (file purpose <c>client_design</c>). Allowed until work starts (FR-26).
    /// </summary>
    [HttpPost("{id:guid}/references")]
    [Authorize(Policy = Policies.Client)]
    [ProducesResponseType<ReferenceDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> AddReference(Guid id, [FromBody] AddReferenceRequest request, CancellationToken cancellationToken)
    {
        var result = await projects.AddReferenceAsync(User.ToCurrentUser(), id, request, cancellationToken);
        return result.IsSuccess ? Created($"/api/v1/projects/{id}", result.Value) : this.ToResult(result.Error);
    }

    /// <summary>Removes a reference (its file is removed later by the retention job).</summary>
    [HttpDelete("{id:guid}/references/{referenceId:guid}")]
    [Authorize(Policy = Policies.Client)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RemoveReference(Guid id, Guid referenceId, CancellationToken cancellationToken)
    {
        var result = await projects.RemoveReferenceAsync(User.ToCurrentUser(), id, referenceId, cancellationToken);
        return result.IsSuccess ? NoContent() : this.ToResult(result.Error);
    }

    private IActionResult Respond<T>(Result<T> result) => result.IsSuccess ? Ok(result.Value) : this.ToResult(result.Error);

    private IActionResult Respond<T>(Result<IdempotentOutcome<T>> result)
    {
        if (result.IsFailure)
        {
            return this.ToResult(result.Error);
        }

        if (result.Value.Replayed)
        {
            Response.Headers["Idempotent-Replayed"] = "true";
        }

        return StatusCode(result.Value.Status, result.Value.Value);
    }
}
