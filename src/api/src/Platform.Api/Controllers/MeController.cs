using Microsoft.AspNetCore.Mvc;
using Platform.Api.Problems;
using Platform.Modules.Identity.Application;
using Platform.SharedKernel;

namespace Platform.Api.Controllers;

/// <summary>The signed-in account.</summary>
[ApiController]
[Route("api/v1/me")]
public sealed class MeController(AuthService auth) : ControllerBase
{
    /// <summary>Profile and roles of the caller.</summary>
    [HttpGet]
    [ProducesResponseType<MeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        var result = await auth.GetMeAsync(User.ToCurrentUser().Id, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToResult(result.Error);
    }

    /// <summary>Changes the interface language (<c>ar</c> | <c>en</c>, FR-11) and/or the display name. Emails and SMS follow the language.</summary>
    [HttpPatch]
    [ProducesResponseType<MeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Update([FromBody] UpdateProfileBody request, CancellationToken cancellationToken)
    {
        var result = await auth.UpdateProfileAsync(User.ToCurrentUser().Id, request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToResult(result.Error);
    }

    /// <summary>
    /// Deletes the client's account (FR-10): personal data is anonymized and all sessions end. Header <c>X-Reauth-Token</c> is
    /// required (403 <c>reauth_required</c>); 409 <c>account_has_active_services</c> while a service is in progress,
    /// awaiting review, delivered or in revision.
    /// </summary>
    [HttpDelete]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete([FromHeader(Name = "X-Reauth-Token")] string? reauthToken, CancellationToken cancellationToken)
    {
        var result = await auth.DeleteAccountAsync(User.ToCurrentUser().Id, reauthToken, cancellationToken);
        if (!result.IsSuccess)
        {
            return this.ToResult(result.Error);
        }

        DeleteRefreshCookie();
        return NoContent();
    }

    /// <summary>PDPL right of access: the personal data held about the caller as JSON (no secrets).</summary>
    [HttpGet("export")]
    [ProducesResponseType<PersonalDataExport>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Export(CancellationToken cancellationToken)
    {
        var result = await auth.ExportPersonalDataAsync(User.ToCurrentUser().Id, cancellationToken);
        if (!result.IsSuccess)
        {
            return this.ToResult(result.Error);
        }

        Response.Headers.CacheControl = "no-store";
        return Ok(result.Value);
    }

    private void DeleteRefreshCookie()
    {
        var name = HttpContext.RequestServices.GetRequiredService<Microsoft.Extensions.Options.IOptions<AuthOptions>>().Value.RefreshCookieName;
        Response.Cookies.Delete(name, new CookieOptions { HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = "/api/v1/auth", IsEssential = true });
    }
}

/// <summary>Sign-in methods of the signed-in account: re-authentication, link and unlink Google / Apple (FR-04).</summary>
[ApiController]
[Route("api/v1/me")]
public sealed class MeLoginsController(AuthService auth) : ControllerBase
{
    /// <summary>The account's sign-in methods: password, confirmed mobile, linked Google/Apple.</summary>
    [HttpGet("logins")]
    [ProducesResponseType<LoginMethodsResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await auth.GetLoginMethodsAsync(User.ToCurrentUser().Id, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToResult(result.Error);
    }

    /// <summary>Confirms the caller again with the password or a linked provider's ID token; returns a 5-minute <c>reauthToken</c>.</summary>
    [HttpPost("reauth")]
    [ProducesResponseType<ReauthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Reauth([FromBody] ReauthBody request, CancellationToken cancellationToken)
    {
        var result = await auth.ReauthAsync(User.ToCurrentUser().Id, request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToResult(result.Error);
    }

    /// <summary>Sends a code (4-8 digits, the length is <c>codeLength</c> in the answer) by SMS to the confirmed mobile, for <c>POST /me/reauth</c> with <c>otpCode</c> (accounts without a password).</summary>
    [HttpPost("reauth/otp")]
    [ProducesResponseType<OtpRequestedResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ReauthOtp(CancellationToken cancellationToken)
    {
        var result = await auth.RequestReauthOtpAsync(User.ToCurrentUser().Id, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToResult(result.Error);
    }

    /// <summary>Links a Google/Apple account (<c>provider</c> = google | apple). Header <c>X-Reauth-Token</c> is required (403 <c>reauth_required</c>).</summary>
    [HttpPost("logins/{provider}")]
    [ProducesResponseType<LoginMethodsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Link(string provider, [FromBody] LinkLoginBody request, [FromHeader(Name = "X-Reauth-Token")] string? reauthToken, CancellationToken cancellationToken)
    {
        var result = await auth.LinkLoginAsync(User.ToCurrentUser().Id, provider, request, reauthToken, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToResult(result.Error);
    }

    /// <summary>Unlinks a Google/Apple account. Header <c>X-Reauth-Token</c> is required; the last sign-in method cannot be removed (422 <c>last_sign_in_method</c>).</summary>
    [HttpDelete("logins/{provider}")]
    [ProducesResponseType<LoginMethodsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Unlink(string provider, [FromHeader(Name = "X-Reauth-Token")] string? reauthToken, CancellationToken cancellationToken)
    {
        var result = await auth.UnlinkLoginAsync(User.ToCurrentUser().Id, provider, reauthToken, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToResult(result.Error);
    }
}
