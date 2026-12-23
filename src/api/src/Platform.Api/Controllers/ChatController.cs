using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Platform.Api.Problems;
using Platform.Modules.Chat.Application;
using Platform.SharedKernel;

namespace Platform.Api.Controllers;

/// <summary>
/// The project chat (SRS FR-53..55). Participants: the project's client, the freelancers with access under DA-02 and all admins;
/// anyone else gets 404. Messages are text and/or files (upload them first with purpose <c>chat_attachment</c>); there is no edit or delete.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1")]
public sealed class ChatController(ChatService chat) : ControllerBase
{
    /// <summary>
    /// Messages of the project chat, newest first. <c>before</c> is the <c>seq</c> of the oldest message you already have;
    /// <c>nextBefore</c> in the answer is the next cursor (null at the end). A hidden message has no text for non-admins.
    /// </summary>
    [HttpGet("projects/{id:guid}/messages")]
    [Authorize(Policy = Policies.AnyRole)]
    [ProducesResponseType<ChatPageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> List(Guid id, [FromQuery] long? before, [FromQuery] int? limit, CancellationToken ct)
        => Respond(await chat.ListAsync(User.ToCurrentUser(), id, before, limit, ct));

    /// <summary>Sends a message: <c>body</c> (1-4000 characters) and/or up to 10 <c>fileIds</c> (scanned clean, uploaded by you). 403 <c>chat_read_only</c> for a reassigned freelancer.</summary>
    [HttpPost("projects/{id:guid}/messages")]
    [Authorize(Policy = Policies.AnyRole)]
    [ProducesResponseType<ChatMessageDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Send(Guid id, [FromBody] SendMessageRequest request, CancellationToken ct)
    {
        var result = await chat.SendAsync(User.ToCurrentUser(), id, request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : this.ToResult(result.Error);
    }

    /// <summary>Marks the chat as read up to <c>messageId</c> (or the latest message). The marker never moves back.</summary>
    [HttpPost("projects/{id:guid}/messages/read")]
    [Authorize(Policy = Policies.AnyRole)]
    [ProducesResponseType<ChatUnreadDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkRead(Guid id, [FromBody] MarkReadRequest? request, CancellationToken ct)
        => Respond(await chat.MarkReadAsync(User.ToCurrentUser(), id, request, ct));

    /// <summary>My chats with unread messages (the inbox badge) and the total.</summary>
    [HttpGet("chats/unread")]
    [Authorize(Policy = Policies.AnyRole)]
    [ProducesResponseType<MyChatsUnreadDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Unread(CancellationToken ct)
        => Ok(await chat.MyUnreadAsync(User.ToCurrentUser(), ct));

    /// <summary>Admin: hides an abusive message with a reason (5-500 characters); the action is audited (AUD-07). 409 <c>already_hidden</c>.</summary>
    [HttpPost("admin/messages/{messageId:guid}/hide")]
    [Authorize(Policy = Policies.Admin)]
    [ProducesResponseType<ChatMessageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Hide(Guid messageId, [FromBody] HideMessageRequest request, CancellationToken ct)
        => Respond(await chat.HideAsync(User.ToCurrentUser(), messageId, request, ct));

    private IActionResult Respond<T>(Result<T> result) => result.IsSuccess ? Ok(result.Value) : this.ToResult(result.Error);
}
