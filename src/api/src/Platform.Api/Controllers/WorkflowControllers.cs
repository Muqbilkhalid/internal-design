using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Platform.Api.Problems;
using Platform.Modules.Assignments.Application;
using Platform.Modules.Projects.Application;
using Platform.Modules.Workflow.Domain;
using Platform.SharedKernel;

namespace Platform.Api.Controllers;

/// <summary>
/// Services, their workflow actions and timelines (architecture 11.1 / 11.2). Role policies decide who may call each route; the service layer
/// also checks the record (a service that is not the caller's is 404) and the transition table (409 with a specific code). Nobody accepts,
/// approves or declines for someone else: every action belongs to one role.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1")]
public sealed class ServicesController(ProjectsService projects, ServiceWorkflowService workflow, TimelineService timelines, IdempotencyService idempotency) : ControllerBase
{
    private const string IdempotencyHeader = "Idempotency-Key";

    /// <summary>
    /// The caller's services: a client's own, a freelancer's current offers and assignments, every submitted service for an admin. Filters:
    /// <c>status</c> (repeat or comma separated), <c>projectId</c>, <c>catalogServiceType</c> (DESIGN|IMPLEMENTATION), <c>catalogServiceId</c>,
    /// <c>cityId</c>, <c>isHandoverOffer</c>, <c>reminderDue</c> (F, A), <c>freelancerId</c> (A), <c>q</c> (reference). Sort <c>-updatedAt</c> (default),
    /// <c>submittedAt</c>, <c>offerSentAt</c>.
    /// </summary>
    [HttpGet("services")]
    [Authorize(Policy = Policies.AnyRole)]
    [ProducesResponseType<PagedResult<ServiceSummaryDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List([FromQuery] ServiceListQuery query, CancellationToken cancellationToken)
        => Respond(await projects.ListServicesAsync(User.ToCurrentUser(), query, cancellationToken));

    /// <summary>One service as the caller may see it, with <c>allowedActions</c> and <c>version</c>. The offered freelancer's name is hidden from the client until they accept (BR-28).</summary>
    [HttpGet("services/{id:guid}")]
    [Authorize(Policy = Policies.AnyRole)]
    [ProducesResponseType<ServiceSummaryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
        => Respond(await projects.GetServiceAsync(User.ToCurrentUser(), id, cancellationToken));

    /// <summary>Status and assignment history of a service, filtered by role (AUD-05). <c>order</c> = <c>desc</c> (default) or <c>asc</c>.</summary>
    [HttpGet("services/{id:guid}/history")]
    [Authorize(Policy = Policies.AnyRole)]
    [ProducesResponseType<IReadOnlyList<TimelineEventDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> History(Guid id, [FromQuery] string order = "desc", CancellationToken cancellationToken = default)
        => Respond(await timelines.ServiceAsync(User.ToCurrentUser(), id, IsAscending(order), cancellationToken));

    /// <summary>History of every service of a project the caller may see, filtered by role. <c>order</c> = <c>desc</c> (default) or <c>asc</c>.</summary>
    [HttpGet("projects/{id:guid}/history")]
    [Authorize(Policy = Policies.AnyRole)]
    [ProducesResponseType<IReadOnlyList<TimelineEventDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ProjectHistory(Guid id, [FromQuery] string order = "desc", CancellationToken cancellationToken = default)
        => Respond(await timelines.ProjectAsync(User.ToCurrentUser(), id, IsAscending(order), cancellationToken));

    // ---------- admin ----------

    /// <summary>
    /// The admin queue (FR-35): SUBMITTED, PENDING_ACCEPTANCE and ON_HOLD services, oldest first. Offers older than 48 hours have <c>reminderDue</c> true;
    /// offers never expire (BR-30). Filters as <c>GET /services</c> (<c>status</c> narrows the three queue statuses).
    /// </summary>
    [HttpGet("admin/queue")]
    [Authorize(Policy = Policies.Admin)]
    [ProducesResponseType<PagedResult<ServiceSummaryDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Queue([FromQuery] ServiceListQuery query, CancellationToken cancellationToken)
    {
        string[] queueStatuses = [ServiceStatuses.Submitted, ServiceStatuses.PendingAcceptance, ServiceStatuses.OnHold];
        var requested = (query.Status ?? []).SelectMany(s => s.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).Select(s => s.ToUpperInvariant()).ToList();
        if (requested.Any(s => !queueStatuses.Contains(s)))
        {
            return this.ToResult(Platform.Modules.Projects.Domain.ProjectErrors.Invalid(new Dictionary<string, string[]> { ["status"] = ["invalid"] }));
        }

        var effective = query with { Status = requested.Count > 0 ? requested : queueStatuses, Sort = query.Sort ?? "statusChangedAt" };
        return Respond(await projects.ListServicesAsync(User.ToCurrentUser(), effective, cancellationToken));
    }

    /// <summary>Freelancers who can be offered the service (active, matching work role, enabled for the service) with workload, rating, city coverage and earlier declines (FR-38).</summary>
    [HttpGet("admin/services/{id:guid}/candidates")]
    [Authorize(Policy = Policies.Admin)]
    [ProducesResponseType<IReadOnlyList<CandidateDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Candidates(Guid id, CancellationToken cancellationToken)
        => Respond(await workflow.CandidatesAsync(id, cancellationToken));

    /// <summary>T-03: offers a SUBMITTED service to an eligible freelancer. 409 <c>service_not_submitted</c>; 422 <c>freelancer_not_eligible</c>.</summary>
    [HttpPost("services/{id:guid}/actions/assign")]
    [Authorize(Policy = Policies.Admin)]
    [ProducesResponseType<ServiceSummaryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> Assign(Guid id, [FromBody] ServiceActionRequest request, [FromHeader(Name = IdempotencyHeader)] string? key, CancellationToken cancellationToken)
        => ActAsync("assign", id, request, key, workflow.AssignAsync, cancellationToken);

    /// <summary>T-21: offers the service to another eligible freelancer (reason required). 409 <c>service_not_reassignable</c>; 422 <c>same_freelancer</c>.</summary>
    [HttpPost("services/{id:guid}/actions/reassign")]
    [Authorize(Policy = Policies.Admin)]
    [ProducesResponseType<ServiceSummaryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> Reassign(Guid id, [FromBody] ServiceActionRequest request, [FromHeader(Name = IdempotencyHeader)] string? key, CancellationToken cancellationToken)
        => ActAsync("reassign", id, request, key, workflow.ReassignAsync, cancellationToken);

    /// <summary>T-17: puts a started service on hold (reason required). 409 <c>service_not_holdable</c>.</summary>
    [HttpPost("services/{id:guid}/actions/hold")]
    [Authorize(Policy = Policies.Admin)]
    [ProducesResponseType<ServiceSummaryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Hold(Guid id, [FromBody] ServiceActionRequest request, [FromHeader(Name = IdempotencyHeader)] string? key, CancellationToken cancellationToken)
        => ActAsync("hold", id, request, key, workflow.HoldAsync, cancellationToken);

    /// <summary>T-18: resumes a service on hold (back to the status it came from). 409 <c>service_not_on_hold</c>.</summary>
    [HttpPost("services/{id:guid}/actions/resume")]
    [Authorize(Policy = Policies.Admin)]
    [ProducesResponseType<ServiceSummaryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Resume(Guid id, [FromBody] ServiceActionRequest? request, [FromHeader(Name = IdempotencyHeader)] string? key, CancellationToken cancellationToken)
        => ActAsync("resume", id, request, key, workflow.ResumeAsync, cancellationToken);

    /// <summary>T-22: unlinks an implementation waiting for its design and sends it to the queue (reason required). 409 <c>service_not_waiting_for_design</c>.</summary>
    [HttpPost("services/{id:guid}/actions/unlink-design")]
    [Authorize(Policy = Policies.Admin)]
    [ProducesResponseType<ServiceSummaryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> UnlinkDesign(Guid id, [FromBody] ServiceActionRequest request, [FromHeader(Name = IdempotencyHeader)] string? key, CancellationToken cancellationToken)
        => ActAsync("unlink-design", id, request, key, workflow.UnlinkDesignAsync, cancellationToken);

    // ---------- client or admin ----------

    /// <summary>
    /// Cancels a service (reason required). A client may cancel only before work starts (T-19; 409 <c>cancel_not_allowed_after_work_started</c>);
    /// an admin at any time (T-20). Cancelling a design with implementation services waiting for it needs <c>linkedAction</c> = <c>cancel</c> or
    /// <c>unlink</c> (admin only; 400 <c>validation_failed</c> when missing, BR-19). 409 <c>service_final</c> when it is already completed or cancelled.
    /// </summary>
    [HttpPost("services/{id:guid}/actions/cancel")]
    [Authorize(Policy = Policies.ClientOrAdmin)]
    [ProducesResponseType<ServiceSummaryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Cancel(Guid id, [FromBody] ServiceActionRequest request, [FromHeader(Name = IdempotencyHeader)] string? key, CancellationToken cancellationToken)
        => ActAsync("cancel", id, request, key, workflow.CancelAsync, cancellationToken);

    // ---------- freelancer ----------

    /// <summary>The freelancer's pending offers, oldest first (<c>offerSentAt</c>, <c>reminderDue</c>).</summary>
    [HttpGet("freelancer/offers")]
    [Authorize(Policy = Policies.Freelancer)]
    [ProducesResponseType<PagedResult<ServiceSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Offers([FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken cancellationToken = default)
        => Respond(await projects.ListServicesAsync(
            User.ToCurrentUser(), new ServiceListQuery(Status: [ServiceStatuses.PendingAcceptance], Sort: "offerSentAt", Page: page, PageSize: pageSize), cancellationToken));

    /// <summary>T-04: the offered freelancer accepts; work starts. 409 <c>offer_not_pending</c>. Only the offered freelancer can call it: nobody accepts on their behalf.</summary>
    [HttpPost("services/{id:guid}/actions/accept")]
    [Authorize(Policy = Policies.Freelancer)]
    [ProducesResponseType<ServiceSummaryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Accept(Guid id, [FromBody] ServiceActionRequest? request, [FromHeader(Name = IdempotencyHeader)] string? key, CancellationToken cancellationToken)
        => ActAsync("accept", id, request, key, workflow.AcceptAsync, cancellationToken);

    /// <summary>T-05: the offered freelancer declines with a reason (10-1000 characters); the service returns to the admin queue. 409 <c>offer_not_pending</c>.</summary>
    [HttpPost("services/{id:guid}/actions/decline")]
    [Authorize(Policy = Policies.Freelancer)]
    [ProducesResponseType<ServiceSummaryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Decline(Guid id, [FromBody] ServiceActionRequest request, [FromHeader(Name = IdempotencyHeader)] string? key, CancellationToken cancellationToken)
        => ActAsync("decline", id, request, key, workflow.DeclineAsync, cancellationToken);

    private async Task<IActionResult> ActAsync(
        string action, Guid id, ServiceActionRequest? request, string? key,
        Func<CurrentUser, Guid, ServiceActionRequest?, CancellationToken, Task<Result<ServiceSummaryDto>>> run, CancellationToken ct)
    {
        var user = User.ToCurrentUser();
        var result = await idempotency.RunAsync(user.Id, key, "services." + action, new { id, request }, StatusCodes.Status200OK, () => run(user, id, request, ct), ct);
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

    private static bool IsAscending(string? order) => string.Equals(order, "asc", StringComparison.OrdinalIgnoreCase);

    private IActionResult Respond<T>(Result<T> result) => result.IsSuccess ? Ok(result.Value) : this.ToResult(result.Error);
}
