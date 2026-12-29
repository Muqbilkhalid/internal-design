using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Platform.Api.Problems;
using Platform.Modules.Identity.Application;
using Platform.SharedKernel;

namespace Platform.Api.Controllers;

/// <summary>
/// Email + password authentication, email verification and password reset (architecture sections 2 and 11).
/// Web clients send <c>clientType: "web"</c>: the refresh token then travels only in an HttpOnly, Secure,
/// SameSite=Strict cookie (path <c>/api/v1/auth</c>) and is not in the JSON body. Mobile clients get it in the body.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/v1/auth")]
public sealed class AuthController(
    AuthService auth,
    EmailAccountService emailAccounts,
    IOptions<AuthOptions> authOptions,
    IOptions<JwtOptions> jwtOptions,
    TimeProvider clock) : ControllerBase
{
    private static bool IsWeb(string? clientType) => string.Equals(clientType, "web", StringComparison.OrdinalIgnoreCase);

    /// <summary>Client sign-up with consent. Sends the 6-digit verification code; returns no tokens (p8 M7).</summary>
    /// <remarks>
    /// Duplicate email: always 409 <c>email_already_registered</c>, whoever owns the email (client, freelancer or admin; P3M6-15).
    /// Continue with <c>POST /auth/verify-email</c> (<c>email</c>, <c>code</c>, <c>clientType</c>): that signs the client in.
    /// Accounts not verified within <c>Auth:UnverifiedAccountDays</c> (7) are closed by the Worker.
    /// </remarks>
    [HttpPost("register/email")]
    [ProducesResponseType<RegisterResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Register([FromBody] RegisterEmailRequest request, CancellationToken cancellationToken)
    {
        var result = await auth.RegisterAsync(request, cancellationToken);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : this.ToResult(result.Error);
    }

    /// <summary>Email + password sign-in. A wrong password returns 401 <c>unauthenticated</c>; repeated failures lock the account.</summary>
    /// <remarks>p8 M7: the right password on an unverified sign-up returns 403 <c>email_not_verified</c> (no tokens): show the code screen.</remarks>
    /// <remarks>An admin gets <c>200 { mfaRequired: true, mfaToken, ... }</c> and no tokens: continue with <c>POST /auth/mfa/verify</c>.</remarks>
    [HttpPost("login/email")]
    [ProducesResponseType<AuthTokens>(StatusCodes.Status200OK)]
    [ProducesResponseType<MfaChallenge>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Login([FromBody] LoginEmailRequest request, CancellationToken cancellationToken)
        => Respond(await auth.LoginAsync(request, cancellationToken));

    /// <summary>Sends a code (4-8 digits, the length is <c>codeLength</c> in the answer) by SMS to a Saudi mobile number (05XXXXXXXX or +9665XXXXXXXX). Always 202 for valid numbers; 60 s between codes, 5 per day.</summary>
    [HttpPost("otp/request")]
    [ProducesResponseType<OtpRequestedResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> RequestOtp([FromBody] OtpRequestBody request, CancellationToken cancellationToken)
    {
        var result = await auth.RequestOtpAsync(request, cancellationToken);
        return result.IsSuccess ? Accepted(result.Value) : this.ToResult(result.Error);
    }

    /// <summary>Verifies the code and signs in. An unknown number creates a Client (consent fields required then). 5 wrong tries kill the code.</summary>
    [HttpPost("otp/verify")]
    [ProducesResponseType<AuthTokens>(StatusCodes.Status200OK)]
    [ProducesResponseType<MfaChallenge>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> VerifyOtp([FromBody] OtpVerifyBody request, CancellationToken cancellationToken)
        => Respond(await auth.VerifyOtpAsync(request, cancellationToken));

    /// <summary>Signs in or up with a Google ID token (audience = a configured client id). A first sign-in needs the consent fields.</summary>
    [HttpPost("external/google")]
    [ProducesResponseType<AuthTokens>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Google([FromBody] ExternalSignInBody request, CancellationToken cancellationToken)
        => Respond(await auth.ExternalSignInAsync("google", request, cancellationToken));

    /// <summary>Signs in or up with an Apple ID token. <c>nonce</c> is required. "Hide my email" accounts are matched by Apple id only.</summary>
    [HttpPost("external/apple")]
    [ProducesResponseType<AuthTokens>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Apple([FromBody] ExternalSignInBody request, CancellationToken cancellationToken)
        => Respond(await auth.ExternalSignInAsync("apple", request, cancellationToken));

    /// <summary>Admin second step: the email code from the login (or mfa/send) answer. Tokens carry <c>amr</c> with <c>mfa</c>.</summary>
    [HttpPost("mfa/verify")]
    [ProducesResponseType<AuthTokens>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> VerifyMfa([FromBody] MfaVerifyBody request, CancellationToken cancellationToken)
        => Respond(await auth.VerifyMfaAsync(request, cancellationToken));

    /// <summary>Sends a new second-factor code. Only <c>channel: "email"</c> exists. Returns a new <c>mfaToken</c>; 60 s between codes.</summary>
    [HttpPost("mfa/send")]
    [ProducesResponseType<MfaChallenge>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> SendMfa([FromBody] MfaSendBody request, CancellationToken cancellationToken)
    {
        var result = await auth.SendMfaAsync(request, cancellationToken);
        return result.IsSuccess ? Accepted(result.Value) : this.ToResult(result.Error);
    }

    /// <summary>Freelancer/admin invitation: sets the password with the emailed token and records the consent. An admin continues with the second factor.</summary>
    [HttpPost("invitations/accept")]
    [ProducesResponseType<AuthTokens>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> AcceptInvitation([FromBody] AcceptInvitationBody request, CancellationToken cancellationToken)
        => Respond(await auth.AcceptInvitationAsync(request, cancellationToken));

    /// <summary>Tokens (200), or the second-factor challenge (200, no tokens). The web refresh token goes into the cookie.</summary>
    private IActionResult Respond(Result<SignInOutcome> result)
    {
        if (result.IsFailure)
        {
            return this.ToResult(result.Error);
        }

        var outcome = result.Value;
        return outcome.Mfa is not null ? Ok(outcome.Mfa) : Ok(Shape(outcome.Tokens!, outcome.ClientType == "WEB"));
    }

    /// <summary>
    /// Rotates the refresh token. Reusing a rotated token revokes the whole family. The token comes from the body
    /// (mobile) or, when the body has none, from the cookie (web); the new one is returned the same way.
    /// </summary>
    [HttpPost("refresh")]
    [ProducesResponseType<AuthTokens>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Refresh([FromBody] RefreshRequest? request, CancellationToken cancellationToken)
    {
        var (token, fromCookie) = ReadRefreshToken(request);
        var result = await auth.RefreshAsync(new RefreshRequest(token), cancellationToken);
        if (result.IsFailure)
        {
            if (fromCookie)
            {
                ClearCookie();
            }

            return this.ToResult(result.Error);
        }

        return Ok(Shape(result.Value, fromCookie));
    }

    /// <summary>Revokes the refresh token family and clears the cookie. Always 204.</summary>
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout([FromBody] RefreshRequest? request, CancellationToken cancellationToken)
    {
        var (token, _) = ReadRefreshToken(request);
        await auth.LogoutAsync(new RefreshRequest(token), cancellationToken);
        ClearCookie();
        return NoContent();
    }

    /// <summary>Verifies the email with the link <c>token</c>, or with <c>email</c> + the 6-digit <c>code</c> (max 5 wrong tries per code).</summary>
    /// <remarks>
    /// p8 M7: with <c>email</c> + <c>code</c> + <c>clientType</c> (web|mobile) a client or freelancer is signed in and the
    /// response is the token pair (as <c>POST /auth/login/email</c>; web: refresh token in the cookie). Without
    /// <c>clientType</c>, with the link token or for an admin the response stays <c>{ emailVerified: true }</c>.
    /// </remarks>
    [HttpPost("verify-email")]
    [ProducesResponseType<VerifiedResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<AuthTokens>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> VerifyEmail([FromBody] VerifyEmailRequest request, CancellationToken cancellationToken)
    {
        var result = await auth.VerifyEmailAsync(request, cancellationToken);
        if (result.IsFailure)
        {
            return this.ToResult(result.Error);
        }

        return result.Value is { } outcome ? Respond(Result.Success(outcome)) : Ok(new VerifiedResponse(true));
    }

    /// <summary>p8 M7: corrects the email of a sign-up that is not verified yet. Needs the current email and password; a new code goes to <c>newEmail</c>.</summary>
    /// <remarks>401 wrong email/password, 409 <c>email_already_registered</c> (new email taken) or <c>email_already_verified</c>, 429 within 60 s of the last code.</remarks>
    [HttpPost("verify-email/change-email")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ChangeSignUpEmail([FromBody] ChangeSignUpEmailRequest request, CancellationToken cancellationToken)
    {
        var result = await auth.ChangeSignUpEmailAsync(request, cancellationToken);
        return result.IsSuccess ? Accepted() : this.ToResult(result.Error);
    }

    /// <summary>Sends a new verification email. Always 202 (no account enumeration); 60 s between emails, 5 per day.</summary>
    [HttpPost("verify-email/resend")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ResendVerification([FromBody] EmailOnlyRequest request, CancellationToken cancellationToken)
    {
        await emailAccounts.ResendVerificationAsync(request, cancellationToken);
        return Accepted();
    }

    /// <summary>Sends a password reset link if the account exists. Always 202 (no account enumeration).</summary>
    [HttpPost("password/forgot")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ForgotPassword([FromBody] EmailOnlyRequest request, CancellationToken cancellationToken)
    {
        await emailAccounts.ForgotPasswordAsync(request, cancellationToken);
        return Accepted();
    }

    /// <summary>Sets a new password with the emailed token, ends every session of the account and clears any lockout.</summary>
    [HttpPost("password/reset")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        var result = await emailAccounts.ResetPasswordAsync(request, cancellationToken);
        return result.IsSuccess ? NoContent() : this.ToResult(result.Error);
    }

    private (string? Token, bool FromCookie) ReadRefreshToken(RefreshRequest? request)
    {
        if (!string.IsNullOrWhiteSpace(request?.RefreshToken))
        {
            return (request.RefreshToken, false);
        }

        return Request.Cookies.TryGetValue(authOptions.Value.RefreshCookieName, out var cookie) && !string.IsNullOrWhiteSpace(cookie)
            ? (cookie, true)
            : (null, false);
    }

    /// <summary>Web: moves the refresh token into the cookie and drops it from the body. Mobile: unchanged.</summary>
    private AuthTokens Shape(AuthTokens tokens, bool web)
    {
        if (!web)
        {
            return tokens;
        }

        Response.Cookies.Append(authOptions.Value.RefreshCookieName, tokens.RefreshToken!, CookieOptions(clock.GetUtcNow().AddDays(jwtOptions.Value.RefreshTokenDays)));
        return tokens with { RefreshToken = null };
    }

    private void ClearCookie() => Response.Cookies.Delete(authOptions.Value.RefreshCookieName, CookieOptions(null));

    private static CookieOptions CookieOptions(DateTimeOffset? expires) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/api/v1/auth",
        IsEssential = true,
        Expires = expires,
    };
}

/// <summary>Response of POST /auth/verify-email.</summary>
public sealed record VerifiedResponse(bool EmailVerified);
