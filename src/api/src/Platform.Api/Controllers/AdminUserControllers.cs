using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Platform.Api.Problems;
using Platform.Modules.Identity.Application;
using Platform.SharedKernel;

namespace Platform.Api.Controllers;

/// <summary>Freelancer management (FR-12, FR-13, FR-17, BR-22). Admin policy: role Admin with a second factor (amr = mfa).</summary>
[ApiController]
[Authorize(Policy = Policies.Admin)]
[Route("api/v1/admin/freelancers")]
public sealed class AdminFreelancersController(AdminUserService users) : ControllerBase
{
    /// <summary>
    /// Freelancers with workload and average rating (admin only). Filters: <c>role</c> (Designer | Implementer, repeatable), <c>serviceId</c>,
    /// <c>cityId</c> (repeatable), <c>status</c> (ACTIVE | INVITED | DEACTIVATED), <c>q</c> (name, email, mobile), <c>workloadMin/Max</c>,
    /// <c>ratingMin</c>, <c>sort</c> (newest | name | workload | rating), <c>page</c>, <c>pageSize</c>.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<FreelancerListItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List(
        [FromQuery(Name = "role")] string[]? roles, [FromQuery(Name = "serviceId")] Guid[]? serviceIds, [FromQuery(Name = "cityId")] Guid[]? cityIds,
        [FromQuery] string? status, [FromQuery] string? q, [FromQuery] int? workloadMin, [FromQuery] int? workloadMax, [FromQuery] decimal? ratingMin,
        [FromQuery] string? sort, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] bool? locked = null, CancellationToken cancellationToken = default)
        => Respond(await users.ListFreelancersAsync(new FreelancerFilter(roles, serviceIds, cityIds, status, q, workloadMin, workloadMax, ratingMin, sort, page, pageSize, locked), cancellationToken));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<FreelancerDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) => Respond(await users.GetFreelancerAsync(id, cancellationToken));

    /// <summary>Creates the account and emails the invitation. 409 <c>email_already_registered</c> / <c>mobile_already_registered</c>; 422 <c>service_role_mismatch</c>.</summary>
    [HttpPost]
    [ProducesResponseType<FreelancerDetail>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create([FromBody] FreelancerRequest request, CancellationToken cancellationToken)
    {
        var result = await users.CreateFreelancerAsync(User.ToCurrentUser(), request, cancellationToken);
        return result.IsSuccess ? Created($"/api/v1/admin/freelancers/{result.Value.Id}", result.Value) : this.ToResult(result.Error);
    }

    /// <summary>Replaces profile, work roles, cities and enabled services. The email cannot change.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<FreelancerDetail>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] FreelancerRequest request, CancellationToken cancellationToken)
        => Respond(await users.UpdateFreelancerAsync(User.ToCurrentUser(), id, request, cancellationToken));

    /// <summary>Deactivates (ends all sessions). 409 <c>freelancer_has_active_assignments</c> while assignments are open (BR-22). Optional body <c>{ reason }</c>.</summary>
    [HttpPost("{id:guid}/deactivate")]
    [ProducesResponseType<AdminUserItem>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Deactivate(Guid id, [FromBody] StatusChangeRequest? request, CancellationToken cancellationToken)
        => Respond(await users.DeactivateFreelancerAsync(User.ToCurrentUser(), id, request, cancellationToken));

    [HttpPost("{id:guid}/reactivate")]
    [ProducesResponseType<AdminUserItem>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Reactivate(Guid id, [FromBody] StatusChangeRequest? request, CancellationToken cancellationToken)
        => Respond(await users.ReactivateFreelancerAsync(User.ToCurrentUser(), id, request, cancellationToken));

    /// <summary>New invitation link; the previous one stops working. 422 <c>invitation_already_accepted</c>.</summary>
    [HttpPost("{id:guid}/resend-invitation")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Resend(Guid id, CancellationToken cancellationToken)
    {
        var result = await users.ResendFreelancerInvitationAsync(User.ToCurrentUser(), id, cancellationToken);
        return result.IsSuccess ? NoContent() : this.ToResult(result.Error);
    }

    private IActionResult Respond<T>(Result<T> result) => result.IsSuccess ? Ok(result.Value) : this.ToResult(result.Error);
}

/// <summary>Admin accounts (FR-14).</summary>
[ApiController]
[Authorize(Policy = Policies.Admin)]
[Route("api/v1/admin/admins")]
public sealed class AdminAdminsController(AdminUserService users) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<PagedResult<AdminUserItem>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] string? q, [FromQuery] string? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] bool? locked = null, CancellationToken cancellationToken = default)
        => Respond(await users.ListAdminsAsync(q, status, page, pageSize, cancellationToken, locked));

    /// <summary>Invites a new admin by email. 409 <c>email_already_registered</c> (also when the email belongs to a client, BR-01).</summary>
    [HttpPost]
    [ProducesResponseType<AdminUserItem>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Invite([FromBody] AdminInviteRequest request, CancellationToken cancellationToken)
    {
        var result = await users.InviteAdminAsync(User.ToCurrentUser(), request, cancellationToken);
        return result.IsSuccess ? Created($"/api/v1/admin/admins/{result.Value.Id}", result.Value) : this.ToResult(result.Error);
    }

    /// <summary>409 <c>cannot_deactivate_self</c> for yourself (nothing changes, no audit row); 409 <c>last_active_admin</c> for the last active admin.</summary>
    [HttpPost("{id:guid}/deactivate")]
    [ProducesResponseType<AdminUserItem>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Deactivate(Guid id, [FromBody] StatusChangeRequest? request, CancellationToken cancellationToken)
        => Respond(await users.DeactivateAdminAsync(User.ToCurrentUser(), id, request, cancellationToken));

    [HttpPost("{id:guid}/reactivate")]
    [ProducesResponseType<AdminUserItem>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Reactivate(Guid id, [FromBody] StatusChangeRequest? request, CancellationToken cancellationToken)
        => Respond(await users.ReactivateAdminAsync(User.ToCurrentUser(), id, request, cancellationToken));

    [HttpPost("{id:guid}/resend-invitation")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Resend(Guid id, CancellationToken cancellationToken)
    {
        var result = await users.ResendAdminInvitationAsync(User.ToCurrentUser(), id, cancellationToken);
        return result.IsSuccess ? NoContent() : this.ToResult(result.Error);
    }

    private IActionResult Respond<T>(Result<T> result) => result.IsSuccess ? Ok(result.Value) : this.ToResult(result.Error);
}

/// <summary>Account locks of any user (CR-3).</summary>
[ApiController]
[Authorize(Policy = Policies.Admin)]
[Route("api/v1/admin/users")]
public sealed class AdminUserLocksController(AdminUserService users) : ControllerBase
{
    /// <summary>
    /// Lifts the lock of a client, freelancer or admin now (audit USER_UNLOCKED). Idempotent: an account that is not locked answers 200 unchanged.
    /// 404 <c>not_found</c> for an unknown account. Admin role with a second factor required.
    /// </summary>
    [HttpPost("{id:guid}/unlock")]
    [ProducesResponseType<AdminUserItem>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Unlock(Guid id, CancellationToken cancellationToken)
    {
        var result = await users.UnlockAsync(User.ToCurrentUser(), id, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToResult(result.Error);
    }
}

/// <summary>Client accounts (FR-15).</summary>
[ApiController]
[Authorize(Policy = Policies.Admin)]
[Route("api/v1/admin/clients")]
public sealed class AdminClientsController(AdminUserService users) : ControllerBase
{
    /// <summary>Clients, newest first. Filters: <c>q</c> (name, email, mobile), <c>status</c> (ACTIVE | DEACTIVATED), <c>page</c>, <c>pageSize</c>.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<AdminUserItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> List([FromQuery] string? q, [FromQuery] string? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] bool? locked = null, CancellationToken cancellationToken = default)
        => Respond(await users.ListClientsAsync(q, status, page, pageSize, cancellationToken, locked));

    /// <summary>Profile, contacts (visible to admins), status, project counts by status, consent dates.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<ClientDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) => Respond(await users.GetClientAsync(id, cancellationToken));

    [HttpPost("{id:guid}/deactivate")]
    [ProducesResponseType<AdminUserItem>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Deactivate(Guid id, [FromBody] StatusChangeRequest? request, CancellationToken cancellationToken)
        => Respond(await users.DeactivateClientAsync(User.ToCurrentUser(), id, request, cancellationToken));

    [HttpPost("{id:guid}/reactivate")]
    [ProducesResponseType<AdminUserItem>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Reactivate(Guid id, [FromBody] StatusChangeRequest? request, CancellationToken cancellationToken)
        => Respond(await users.ReactivateClientAsync(User.ToCurrentUser(), id, request, cancellationToken));

    private IActionResult Respond<T>(Result<T> result) => result.IsSuccess ? Ok(result.Value) : this.ToResult(result.Error);
}
