using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Platform.Api.Problems;
using Platform.Modules.Assignments.Application;
using Platform.Modules.Projects.Application;
using Platform.SharedKernel;

namespace Platform.Api.Controllers;

/// <summary>
/// B3: questions, deliverables and deliveries, revisions, acceptance, the hand-over approval, extra revision rounds and ratings
/// (SRS FR-41..52, FR-61..64). Each action belongs to one role: nobody accepts, approves, answers or rates on someone else's behalf (BR-25).
/// Status errors are 409 with the code of the transition table; a service that is not the caller's is 404.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1")]
public sealed class DeliveryController(ServiceWorkflowService workflow, RatingService ratings, IdempotencyService idempotency) : ControllerBase
{
    private const string IdempotencyHeader = "Idempotency-Key";

    // ---------- ask / reply ----------

    /// <summary>T-11 (freelancer): asks the client for information (question 10-1000 characters). 409 <c>service_not_askable</c>.</summary>
    [HttpPost("services/{id:guid}/actions/ask")]
    [Authorize(Policy = Policies.Freelancer)]
    [ProducesResponseType<ServiceSummaryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Ask(Guid id, [FromBody] AskRequest request, [FromHeader(Name = IdempotencyHeader)] string? key, CancellationToken ct)
        => ActAsync("ask", id, request, key, (u, i, r, c) => workflow.AskAsync(u, i, r, c), ct);

    /// <summary>T-12 (client): answers the open question (1-5000 characters). 409 <c>service_not_awaiting_client</c>.</summary>
    [HttpPost("services/{id:guid}/actions/reply")]
    [Authorize(Policy = Policies.Client)]
    [ProducesResponseType<ServiceSummaryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Reply(Guid id, [FromBody] ReplyRequest request, [FromHeader(Name = IdempotencyHeader)] string? key, CancellationToken ct)
        => ActAsync("reply", id, request, key, (u, i, r, c) => workflow.ReplyAsync(u, i, r, c), ct);

    /// <summary>The questions and answers of a service (the client, the assigned freelancer, admins).</summary>
    [HttpGet("services/{id:guid}/info-requests")]
    [Authorize(Policy = Policies.AnyRole)]
    [ProducesResponseType<IReadOnlyList<InfoRequestDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> InfoRequests(Guid id, CancellationToken ct)
        => Respond(await workflow.InfoRequestsAsync(User.ToCurrentUser(), id, ct));

    // ---------- deliverables and deliveries ----------

    /// <summary>The delivery rounds with their files and links. Clients see delivered rounds only; a reassigned freelancer sees the rounds they prepared.</summary>
    [HttpGet("services/{id:guid}/deliveries")]
    [Authorize(Policy = Policies.AnyRole)]
    [ProducesResponseType<IReadOnlyList<DeliveryRoundDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Deliveries(Guid id, CancellationToken ct)
        => Respond(await workflow.DeliveriesAsync(User.ToCurrentUser(), id, ct));

    /// <summary>Adds a file (<c>fileId</c>, upload purpose DELIVERABLE) or a link (<c>url</c>, https) to the draft round. 409 <c>service_not_deliverable</c>.</summary>
    [HttpPost("services/{id:guid}/deliverables")]
    [Authorize(Policy = Policies.Freelancer)]
    [ProducesResponseType<DeliveryRoundDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> AddDeliverable(Guid id, [FromBody] AddDeliverableRequest request, CancellationToken ct)
    {
        var result = await workflow.AddDeliverableAsync(User.ToCurrentUser(), id, request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : this.ToResult(result.Error);
    }

    /// <summary>Removes an item of the draft round. 409 <c>deliverable_frozen</c> once the round was delivered (FR-47).</summary>
    [HttpDelete("services/{id:guid}/deliverables/{deliverableId:guid}")]
    [Authorize(Policy = Policies.Freelancer)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RemoveDeliverable(Guid id, Guid deliverableId, CancellationToken ct)
    {
        var result = await workflow.RemoveDeliverableAsync(User.ToCurrentUser(), id, deliverableId, ct);
        return result.IsSuccess ? NoContent() : this.ToResult(result.Error);
    }

    /// <summary>T-13 / T-15 (freelancer): delivers the draft round (at least one file or link). For an implementation this is the site hand-over.</summary>
    [HttpPost("services/{id:guid}/actions/deliver")]
    [Authorize(Policy = Policies.Freelancer)]
    [ProducesResponseType<ServiceSummaryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Deliver(Guid id, [FromBody] DeliverRequest? request, [FromHeader(Name = IdempotencyHeader)] string? key, CancellationToken ct)
        => ActAsync("deliver", id, request, key, (u, i, r, c) => workflow.DeliverAsync(u, i, r, c), ct);

    /// <summary>T-14 (client): asks for changes (reason 10-1000 characters). 409 <c>revision_limit_reached</c> when the rounds are used up; <c>service_not_delivered</c>.</summary>
    [HttpPost("services/{id:guid}/actions/request-revision")]
    [Authorize(Policy = Policies.Client)]
    [ProducesResponseType<ServiceSummaryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> RequestRevision(Guid id, [FromBody] ServiceActionRequest request, [FromHeader(Name = IdempotencyHeader)] string? key, CancellationToken ct)
        => ActAsync("request-revision", id, request, key, (u, i, r, c) => workflow.RequestRevisionAsync(u, i, r, c), ct);

    /// <summary>T-16 (client): accepts the delivery; the service is COMPLETED. Releases or offers the linked implementation (T-06/T-07). Admins cannot accept for the client.</summary>
    [HttpPost("services/{id:guid}/actions/accept-delivery")]
    [Authorize(Policy = Policies.Client)]
    [ProducesResponseType<ServiceSummaryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> AcceptDelivery(Guid id, [FromBody] ServiceActionRequest? request, [FromHeader(Name = IdempotencyHeader)] string? key, CancellationToken ct)
        => ActAsync("accept-delivery", id, request, key, (u, i, r, c) => workflow.AcceptDeliveryAsync(u, i, r, c), ct);

    // ---------- hand-over (second acceptance) ----------

    /// <summary>T-09 (client): approves the freelancer who accepted the hand-over; work starts. 409 <c>approval_not_pending</c>.</summary>
    [HttpPost("services/{id:guid}/actions/approve-handover")]
    [Authorize(Policy = Policies.Client)]
    [ProducesResponseType<ServiceSummaryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> ApproveHandover(Guid id, [FromBody] ServiceActionRequest? request, [FromHeader(Name = IdempotencyHeader)] string? key, CancellationToken ct)
        => ActAsync("approve-handover", id, request, key, (u, i, r, c) => workflow.ApproveHandoverAsync(u, i, r, c), ct);

    /// <summary>T-10 (client): declines the freelancer (reason 10-1000 characters); the service returns to the admin queue. 409 <c>approval_not_pending</c>.</summary>
    [HttpPost("services/{id:guid}/actions/decline-handover")]
    [Authorize(Policy = Policies.Client)]
    [ProducesResponseType<ServiceSummaryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> DeclineHandover(Guid id, [FromBody] ServiceActionRequest request, [FromHeader(Name = IdempotencyHeader)] string? key, CancellationToken ct)
        => ActAsync("decline-handover", id, request, key, (u, i, r, c) => workflow.DeclineHandoverAsync(u, i, r, c), ct);

    /// <summary>T-09 for up to 50 services at once. Each service is judged on its own: the answer lists the new status or the error code per service. Accepts <c>Idempotency-Key</c>.</summary>
    [HttpPost("client/handovers/approve")]
    [Authorize(Policy = Policies.Client)]
    [ProducesResponseType<BatchApproveResultDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ApproveHandovers([FromBody] BatchApproveRequest request, [FromHeader(Name = IdempotencyHeader)] string? key, CancellationToken ct)
    {
        var user = User.ToCurrentUser();
        var result = await idempotency.RunAsync(user.Id, key, "client.handovers.approve", new { request }, StatusCodes.Status200OK, () => workflow.ApproveHandoversAsync(user, request, ct), ct);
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

    // ---------- admin ----------

    /// <summary>Grants 1-5 extra revision rounds (reason 10-1000 characters, audited as <c>EXTRA_REVISIONS_GRANTED</c>). 409 <c>service_not_started</c> / <c>service_final</c>.</summary>
    [HttpPost("admin/services/{id:guid}/revisions")]
    [Authorize(Policy = Policies.Admin)]
    [ProducesResponseType<ServiceSummaryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> GrantRevisions(Guid id, [FromBody] GrantRevisionsRequest request, [FromHeader(Name = IdempotencyHeader)] string? key, CancellationToken ct)
        => ActAsync("grant-revisions", id, request, key, (u, i, r, c) => workflow.GrantRevisionsAsync(u, i, r, c), ct);

    // ---------- ratings ----------

    /// <summary>The client rates a COMPLETED service (1-5 stars, optional comment). Final. 409 <c>service_not_completed</c> / <c>already_rated</c>. The freelancer is never told.</summary>
    [HttpPost("services/{id:guid}/rating")]
    [Authorize(Policy = Policies.Client)]
    [ProducesResponseType<RatingReceiptDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Rate(Guid id, [FromBody] RateRequest request, CancellationToken ct)
    {
        var result = await ratings.RateAsync(User.ToCurrentUser(), id, request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : this.ToResult(result.Error);
    }

    /// <summary>Ratings (admin only), newest first; <c>freelancerId</c> narrows them.</summary>
    [HttpGet("admin/ratings")]
    [Authorize(Policy = Policies.Admin)]
    [ProducesResponseType<PagedResult<RatingDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Ratings([FromQuery] Guid? freelancerId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
        => Respond(await ratings.ListAsync(freelancerId, page, pageSize, ct));

    /// <summary>The rating of one service (admin only); 404 when there is none.</summary>
    [HttpGet("admin/services/{id:guid}/rating")]
    [Authorize(Policy = Policies.Admin)]
    [ProducesResponseType<RatingDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ServiceRating(Guid id, CancellationToken ct)
        => Respond(await ratings.GetForServiceAsync(id, ct));

    /// <summary>Hides a rating comment (reason 10-500 characters, audited as <c>RATING_COMMENT_HIDDEN</c>). 409 <c>no_comment</c> / <c>already_hidden</c>.</summary>
    [HttpPost("admin/ratings/{id:guid}/hide-comment")]
    [Authorize(Policy = Policies.Admin)]
    [ProducesResponseType<RatingDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> HideComment(Guid id, [FromBody] HideCommentRequest request, CancellationToken ct)
        => Respond(await ratings.HideCommentAsync(User.ToCurrentUser(), id, request, ct));

    private async Task<IActionResult> ActAsync<TRequest>(
        string action, Guid id, TRequest? request, string? key,
        Func<CurrentUser, Guid, TRequest?, CancellationToken, Task<Result<ServiceSummaryDto>>> run, CancellationToken ct)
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

    private IActionResult Respond<T>(Result<T> result) => result.IsSuccess ? Ok(result.Value) : this.ToResult(result.Error);
}
