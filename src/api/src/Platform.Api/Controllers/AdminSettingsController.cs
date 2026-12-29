using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Platform.Api.Problems;
using Platform.Modules.Notifications.Settings;
using Platform.SharedKernel;

namespace Platform.Api.Controllers;

/// <summary>
/// SMS and code-security settings (p11, CR-2/CR-3). Admin policy: role Admin with a second factor. Credentials (Msegat user name and key) are never
/// shown or accepted here: they stay in the server secret file; only <c>credentialsSet</c> says whether they are there.
/// </summary>
[ApiController]
[Authorize(Policy = Policies.Admin)]
[Route("api/v1/admin/settings/sms")]
public sealed class AdminSmsSettingsController(SmsSettingsAdminService settings) : ControllerBase
{
    /// <summary>
    /// The current settings, <c>credentialsSet</c> and the provider balance (<c>balance</c> null with <c>balanceError</c> =
    /// <c>not_configured</c> | <c>timeout</c> | <c>unavailable</c> | a provider reason such as <c>invalid_login</c>; the call waits at most 4 seconds).
    /// </summary>
    [HttpGet]
    [ProducesResponseType<SmsSettingsView>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) => Respond(await settings.GetAsync(cancellationToken));

    /// <summary>
    /// Replaces the settings. Send every field and the <c>version</c> from the GET. 400 <c>validation_failed</c> with field errors
    /// (<c>required</c>, <c>too_long</c>, <c>must_contain_code</c>, <c>out_of_range</c>, <c>invalid_value</c>, <c>invalid_email</c>,
    /// <c>not_allowed_in_production</c>); 409 <c>concurrency_conflict</c> when someone else saved first. Applies at once (no restart).
    /// </summary>
    [HttpPut]
    [ProducesResponseType<SmsSettingsView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Put([FromBody] SmsSettingsUpdate request, CancellationToken cancellationToken)
        => Respond(await settings.UpdateAsync(User.ToCurrentUser(), request, cancellationToken));

    /// <summary>
    /// Sends one test SMS (current template, dummy code) to a Saudi mobile number. 5 per admin per hour (429 <c>rate_limited</c>);
    /// 422 <c>sms_test_failed</c> with <c>errors.reason</c> (the provider's failure reason) when the provider refuses.
    /// </summary>
    [HttpPost("test")]
    [ProducesResponseType<SmsTestResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Test([FromBody] SmsTestRequest request, CancellationToken cancellationToken)
        => Respond(await settings.SendTestAsync(User.ToCurrentUser(), request, cancellationToken));

    private IActionResult Respond<T>(Result<T> result) => result.IsSuccess ? Ok(result.Value) : this.ToResult(result.Error);
}
