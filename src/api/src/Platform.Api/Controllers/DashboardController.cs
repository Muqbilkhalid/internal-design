using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Platform.Api.Problems;
using Platform.Modules.Assignments.Application;
using Platform.SharedKernel;

namespace Platform.Api.Controllers;

/// <summary>
/// The role dashboards (B4, FR-67, FR-68, contract G12). Read-only; each route belongs to one role policy, so another role gets 403.
/// The numbers are always the caller's own scope: a client's projects, a freelancer's services, the whole platform for an admin.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1")]
public sealed class DashboardController(DashboardService dashboards, AdminSearchService search) : ControllerBase
{
    /// <summary>
    /// The admin top-bar global search (FR-67): project and service references and client / freelancer names, grouped, at most <c>limit</c> (1-10, default 5) per group.
    /// <c>q</c> is 2-100 characters (400 <c>validation_failed</c> otherwise). Drafts are never found.
    /// </summary>
    [HttpGet("admin/search")]
    [Authorize(Policy = Policies.Admin)]
    [ProducesResponseType<AdminSearchDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Search([FromQuery] string? q, [FromQuery] int? limit, CancellationToken cancellationToken)
    {
        var result = await search.SearchAsync(q, limit, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToResult(result.Error);
    }

    /// <summary>Client dashboard: services waiting for the client's action, drafts, services to rate, counts, project counts by status, unread messages.</summary>
    [HttpGet("dashboard/client")]
    [Authorize(Policy = Policies.Client)]
    [ProducesResponseType<ClientDashboardDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Client(CancellationToken cancellationToken)
        => Ok(await dashboards.ClientAsync(User.ToCurrentUser(), cancellationToken));

    /// <summary>Freelancer dashboard (FR-68): pending offers, active work, items waiting for the client, completed counts. Never contains ratings (DA-06).</summary>
    [HttpGet("dashboard/freelancer")]
    [Authorize(Policy = Policies.Freelancer)]
    [ProducesResponseType<FreelancerDashboardDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Freelancer(CancellationToken cancellationToken)
        => Ok(await dashboards.FreelancerAsync(User.ToCurrentUser(), cancellationToken));

    /// <summary>Admin dashboard (FR-67): tiles, services by status, oldest submitted, offers older than 48 h, revision-limit cases, per-freelancer workload and rating.</summary>
    [HttpGet("admin/dashboard")]
    [Authorize(Policy = Policies.Admin)]
    [ProducesResponseType<AdminDashboardDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Admin(CancellationToken cancellationToken)
        => Ok(await dashboards.AdminAsync(User.ToCurrentUser(), cancellationToken));
}
