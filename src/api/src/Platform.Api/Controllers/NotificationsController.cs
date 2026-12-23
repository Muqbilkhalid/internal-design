using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Platform.Api.Problems;
using Platform.Modules.Notifications.Application;
using Platform.SharedKernel;

namespace Platform.Api.Controllers;

/// <summary>
/// The caller's notifications (SRS FR-57..FR-60): the in-app inbox, push tokens of the client app and email preferences. Everything
/// is scoped to the caller; another user's notification is 404. Texts follow the caller's current language.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1")]
public sealed class NotificationsController(NotificationService notifications) : ControllerBase
{
    /// <summary>My notifications, newest first (<c>page</c> from 1, <c>pageSize</c> up to 100; <c>unreadOnly</c> optional). Each item has the event code, title and body in my language, and a link.</summary>
    [HttpGet("notifications")]
    [Authorize(Policy = Policies.AnyRole)]
    [ProducesResponseType<PagedResult<NotificationDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] int? page, [FromQuery] int? pageSize, [FromQuery] bool unreadOnly, CancellationToken ct)
        => Ok(await notifications.ListAsync(User.ToCurrentUser(), page, pageSize, unreadOnly, ct));

    /// <summary>How many of my notifications are unread (the bell badge).</summary>
    [HttpGet("notifications/unread-count")]
    [Authorize(Policy = Policies.AnyRole)]
    [ProducesResponseType<UnreadCountDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UnreadCount(CancellationToken ct) => Ok(await notifications.UnreadAsync(User.ToCurrentUser(), ct));

    /// <summary>Marks one notification read. 404 for a notification that is not mine.</summary>
    [HttpPost("notifications/{id:guid}/read")]
    [Authorize(Policy = Policies.AnyRole)]
    [ProducesResponseType<MarkedReadDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkRead(Guid id, CancellationToken ct)
    {
        var result = await notifications.MarkReadAsync(User.ToCurrentUser(), id, ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToResult(result.Error);
    }

    /// <summary>Marks all my notifications read.</summary>
    [HttpPost("notifications/read-all")]
    [Authorize(Policy = Policies.AnyRole)]
    [ProducesResponseType<MarkedReadDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> MarkAllRead(CancellationToken ct) => Ok(await notifications.MarkAllReadAsync(User.ToCurrentUser(), ct));

    /// <summary>Registers the push token of the client app (<c>platform</c> android|ios). A token held by another account moves to me. Clients only (403 for other roles).</summary>
    [HttpPost("me/devices")]
    [Authorize(Policy = Policies.Client)]
    [ProducesResponseType<DeviceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> RegisterDevice([FromBody] RegisterDeviceRequest request, CancellationToken ct)
    {
        var result = await notifications.RegisterDeviceAsync(User.ToCurrentUser(), request, ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToResult(result.Error);
    }

    /// <summary>Removes my push token (sign-out from the app). 204 also when the token is unknown.</summary>
    [HttpDelete("me/devices/{token}")]
    [Authorize(Policy = Policies.Client)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> UnregisterDevice(string token, CancellationToken ct)
    {
        await notifications.UnregisterDeviceAsync(User.ToCurrentUser(), token, ct);
        return NoContent();
    }

    /// <summary>My email preferences. Only the chat and reminder categories can be turned off; workflow notifications are always on.</summary>
    [HttpGet("me/notification-preferences")]
    [Authorize(Policy = Policies.AnyRole)]
    [ProducesResponseType<NotificationPreferencesDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPreferences(CancellationToken ct) => Ok(await notifications.PreferencesAsync(User.ToCurrentUser(), ct));

    /// <summary>Turns email on or off for <c>CHAT_MESSAGES</c> and <c>REMINDERS</c>. Any other category or channel is 400 <c>validation_failed</c>.</summary>
    [HttpPut("me/notification-preferences")]
    [Authorize(Policy = Policies.AnyRole)]
    [ProducesResponseType<NotificationPreferencesDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> PutPreferences([FromBody] UpdatePreferencesRequest request, CancellationToken ct)
    {
        var result = await notifications.UpdatePreferencesAsync(User.ToCurrentUser(), request, ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToResult(result.Error);
    }
}
