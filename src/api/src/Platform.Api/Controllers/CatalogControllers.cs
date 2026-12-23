using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Platform.Api.Problems;
using Platform.Modules.Audit;
using Platform.Modules.Catalog.Application;
using Platform.SharedKernel;

namespace Platform.Api.Controllers;

/// <summary>Active catalog services and lookup values for the request wizard (public read, API contract 11.1).</summary>
[ApiController]
[AllowAnonymous]
public sealed class PublicCatalogController(CatalogAdminService catalog, LookupService lookups) : ControllerBase
{
    /// <summary>Active services, in display order (AR/EN).</summary>
    [HttpGet("api/v1/catalog/services")]
    [ProducesResponseType<IReadOnlyList<PublicCatalogServiceDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Services(CancellationToken cancellationToken) => Ok(await catalog.ListActiveAsync(cancellationToken));

    /// <summary>Active values of a lookup list: <c>property-types</c>, <c>styles</c>, <c>space-types</c>, <c>cities</c> (404 otherwise).</summary>
    [HttpGet("api/v1/lookups/{type}")]
    [ProducesResponseType<IReadOnlyList<PublicLookupDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Lookups(string type, CancellationToken cancellationToken)
    {
        var result = await lookups.ListActiveAsync(type, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToResult(result.Error);
    }
}

/// <summary>Catalog management (FR-19, FR-20). Admin policy: role Admin with a second factor (amr = mfa).</summary>
[ApiController]
[Authorize(Policy = Policies.Admin)]
[Route("api/v1/admin/catalog/services")]
public sealed class AdminCatalogController(CatalogAdminService catalog) : ControllerBase
{
    /// <summary>All services including stopped ones. Filters: <c>type</c> (Design | Implementation), <c>active</c>. Paged.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<CatalogServiceDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List([FromQuery] string? type, [FromQuery] bool? active, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken cancellationToken = default)
        => Respond(await catalog.ListAsync(type, active, page, pageSize, cancellationToken));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<CatalogServiceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) => Respond(await catalog.GetAsync(id, cancellationToken));

    /// <summary>Adds a service. 409 <c>code_already_exists</c> / <c>name_already_exists</c>; 400 <c>validation_failed</c>.</summary>
    [HttpPost]
    [ProducesResponseType<CatalogServiceDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create([FromBody] CatalogServiceRequest request, CancellationToken cancellationToken)
    {
        var result = await catalog.CreateAsync(User.ToCurrentUser(), request, cancellationToken);
        return result.IsSuccess ? Created($"/api/v1/admin/catalog/services/{result.Value.Id}", result.Value) : this.ToResult(result.Error);
    }

    /// <summary>Edits a service. The code never changes; the type is locked once used: 409 <c>catalog_service_locked</c>.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<CatalogServiceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(Guid id, [FromBody] CatalogServiceRequest request, CancellationToken cancellationToken)
        => Respond(await catalog.UpdateAsync(User.ToCurrentUser(), id, request, cancellationToken));

    /// <summary>Stops a service (FR-20): it cannot be chosen for new requests; existing requests continue.</summary>
    [HttpPost("{id:guid}/stop")]
    [ProducesResponseType<CatalogServiceDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Stop(Guid id, CancellationToken cancellationToken)
        => Respond(await catalog.StopAsync(User.ToCurrentUser(), id, cancellationToken));

    [HttpPost("{id:guid}/reactivate")]
    [ProducesResponseType<CatalogServiceDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Reactivate(Guid id, CancellationToken cancellationToken)
        => Respond(await catalog.ReactivateAsync(User.ToCurrentUser(), id, cancellationToken));

    private IActionResult Respond<T>(Result<T> result) => result.IsSuccess ? Ok(result.Value) : this.ToResult(result.Error);
}

/// <summary>Lookup management (FR-21): <c>property-types</c>, <c>styles</c>, <c>space-types</c>, <c>cities</c>.</summary>
[ApiController]
[Authorize(Policy = Policies.Admin)]
[Route("api/v1/admin/lookups/{type}")]
public sealed class AdminLookupsController(LookupService lookups) : ControllerBase
{
    /// <summary>All values including deactivated ones; filter <c>active</c>. Paged.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<LookupDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(string type, [FromQuery] bool? active, [FromQuery] int page = 1, [FromQuery] int pageSize = 100, CancellationToken cancellationToken = default)
        => Respond(await lookups.ListAsync(type, active, page, pageSize, cancellationToken));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<LookupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(string type, Guid id, CancellationToken cancellationToken) => Respond(await lookups.GetAsync(type, id, cancellationToken));

    /// <summary>Adds a value. 409 <c>code_already_exists</c> / <c>name_already_exists</c>.</summary>
    [HttpPost]
    [ProducesResponseType<LookupDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(string type, [FromBody] LookupRequest request, CancellationToken cancellationToken)
    {
        var result = await lookups.CreateAsync(User.ToCurrentUser(), type, request, cancellationToken);
        return result.IsSuccess ? Created($"/api/v1/admin/lookups/{type}/{result.Value.Id}", result.Value) : this.ToResult(result.Error);
    }

    /// <summary>Edits names and display order. The code never changes: 409 <c>lookup_code_locked</c>.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<LookupDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(string type, Guid id, [FromBody] LookupRequest request, CancellationToken cancellationToken)
        => Respond(await lookups.UpdateAsync(User.ToCurrentUser(), type, id, request, cancellationToken));

    /// <summary>Deactivates a value (hidden from new choices; existing projects keep it).</summary>
    [HttpPost("{id:guid}/deactivate")]
    [ProducesResponseType<LookupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Deactivate(string type, Guid id, CancellationToken cancellationToken)
        => Respond(await lookups.DeactivateAsync(User.ToCurrentUser(), type, id, cancellationToken));

    [HttpPost("{id:guid}/reactivate")]
    [ProducesResponseType<LookupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Reactivate(string type, Guid id, CancellationToken cancellationToken)
        => Respond(await lookups.ReactivateAsync(User.ToCurrentUser(), type, id, cancellationToken));

    private IActionResult Respond<T>(Result<T> result) => result.IsSuccess ? Ok(result.Value) : this.ToResult(result.Error);
}

/// <summary>Audit log (SRS section 9), newest first. Admin policy.</summary>
[ApiController]
[Authorize(Policy = Policies.Admin)]
[Route("api/v1/admin/audit-log")]
public sealed class AdminAuditController(AuditQueryService audit) : ControllerBase
{
    /// <summary>Filters: <c>entityType</c>, <c>entityId</c>, <c>actorId</c>, <c>action</c>, <c>from</c>, <c>to</c> (ISO 8601). Paged (max 100).</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<AuditLogItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List(
        [FromQuery] string? entityType, [FromQuery] Guid? entityId, [FromQuery] Guid? actorId, [FromQuery] string? action,
        [FromQuery] DateTimeOffset? from, [FromQuery] DateTimeOffset? to, [FromQuery] int page = 1, [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        var result = await audit.ListAsync(new AuditQuery(entityType?.Trim().ToUpperInvariant(), entityId, actorId, action, from, to, page, pageSize), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToResult(result.Error);
    }
}
