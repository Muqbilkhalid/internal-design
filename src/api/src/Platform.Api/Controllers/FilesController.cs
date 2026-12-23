using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Platform.Api.Problems;
using Platform.Modules.Files.Application;
using Platform.SharedKernel;

namespace Platform.Api.Controllers;

/// <summary>
/// Uploads and downloads (NFR-05). The file is stored under a generated name outside the web root, checked for type and size
/// and scanned for malware before it can be used. Downloads need an access check; there is no public file path.
/// </summary>
[ApiController]
[Route("api/v1/files")]
public sealed class FilesController(FileService files) : ControllerBase
{
    private const long RequestLimit = 101L * 1024 * 1024;

    /// <summary>
    /// Uploads one file (multipart: <c>file</c>, <c>purpose</c> = project_reference | client_design | deliverable | chat_attachment | info_reply).
    /// The answer comes after the scan: 201 with the file (scan status <c>clean</c>); 422 <c>file_type_not_allowed</c>,
    /// <c>file_too_large</c>, <c>file_infected</c>; 503 <c>scanner_unavailable</c> (nothing is kept, try again).
    /// </summary>
    [HttpPost]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(RequestLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = RequestLimit)]
    [ProducesResponseType<FileDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Upload(IFormFile? file, [FromForm] string? purpose, CancellationToken cancellationToken)
    {
        if (file is null)
        {
            return this.ToResult(new Error("validation_failed", "One or more fields are invalid.", new Dictionary<string, string[]> { ["file"] = ["required"] }));
        }

        await using var stream = file.OpenReadStream();
        var result = await files.UploadAsync(User.ToCurrentUser(), purpose, file.FileName, file.ContentType, file.Length, stream, cancellationToken);
        return result.IsSuccess ? Created($"/api/v1/files/{result.Value.Id}", result.Value) : this.ToResult(result.Error);
    }

    /// <summary>Metadata of a file the caller may see.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<FileDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await files.GetAsync(User.ToCurrentUser(), id, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToResult(result.Error);
    }

    /// <summary>A short-lived (5 minutes) link to the content, after an access check (for image widgets that cannot send a token).</summary>
    [HttpGet("{id:guid}/url")]
    [ProducesResponseType<DownloadLinkDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Link(Guid id, CancellationToken cancellationToken)
    {
        var result = await files.CreateLinkAsync(User.ToCurrentUser(), id, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToResult(result.Error);
    }

    /// <summary>
    /// The bytes, always as an attachment. Either a signed-in caller with access, or a valid unexpired link from <c>/url</c>
    /// (<c>expires</c>, <c>sig</c>). Anything else: 401 without a token, 404 otherwise.
    /// </summary>
    [HttpGet("{id:guid}/content")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Content(Guid id, [FromQuery] long? expires, [FromQuery] string? sig, CancellationToken cancellationToken)
    {
        Result<FileDownload> result;
        if (expires is not null && !string.IsNullOrEmpty(sig))
        {
            result = await files.OpenSignedAsync(id, expires.Value, sig, cancellationToken);
        }
        else if (User.Identity?.IsAuthenticated == true)
        {
            result = await files.OpenAsync(User.ToCurrentUser(), id, cancellationToken);
        }
        else
        {
            return Unauthorized();
        }

        if (!result.IsSuccess)
        {
            return this.ToResult(result.Error);
        }

        Response.Headers.CacheControl = "private, no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(result.Value.Content, result.Value.ContentType, result.Value.Name);
    }
}
