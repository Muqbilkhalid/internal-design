using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Platform.Api.Problems;
using Platform.Modules.Chat.Application;
using Platform.SharedKernel;

namespace Platform.Api.Hubs;

/// <summary>
/// Real-time channel (<c>/hubs/realtime</c>, contract §11). Chat part: a client calls <see cref="JoinProject"/> and then receives
/// <c>messageCreated</c>, <c>messageHidden</c> and <c>unreadChanged</c>. Sending stays on REST: the hub has no send method.
/// A connection joins a project only after the same DA-02 check as the REST endpoints.
/// </summary>
[Authorize(Policy = Policies.AnyRole)]
public sealed class RealtimeHub(ChatAccessResolver access) : Hub
{
    public const string Path = "/hubs/realtime";

    /// <summary>The group of one participant in one project (their copy of each message is shaped for them).</summary>
    public static string Group(Guid projectId, Guid userId) => $"project:{projectId}:user:{userId}";

    /// <summary>Joins the chat of a project. <c>HubException("not_found")</c> for a non-participant, <c>"chat_read_only"</c> for a reassigned freelancer (nothing new is delivered to them).</summary>
    public async Task JoinProject(Guid projectId)
    {
        var user = Context.User!.ToCurrentUser();
        var grant = await access.ResolveAsync(user, projectId, Context.ConnectionAborted);
        if (grant is null)
        {
            throw new HubException("not_found");
        }

        if (!grant.CanWrite)
        {
            throw new HubException("chat_read_only");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, Group(projectId, user.Id), Context.ConnectionAborted);
    }

    public Task LeaveProject(Guid projectId)
        => Groups.RemoveFromGroupAsync(Context.ConnectionId, Group(projectId, Context.User!.ToCurrentUser().Id), Context.ConnectionAborted);
}

/// <summary>SignalR user id = the <c>sub</c> claim (inbound claim mapping is off).</summary>
public sealed class SubUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection) => connection.User.FindFirst("sub")?.Value;
}

/// <summary>
/// Pushes the chat events when the REST API writes. Every participant gets their own copy (name and hidden rules per viewer) and the
/// recipients are computed from the database for each event, so access that ended (reassignment) stops the delivery at once, also
/// on a connection that is still open. With a Redis backplane the groups work across instances.
/// </summary>
public sealed class SignalRChatEvents(IHubContext<RealtimeHub> hub, IServiceScopeFactory scopes) : IChatEvents
{
    public async Task MessageCreatedAsync(ChatMessageCreated message, CancellationToken cancellationToken)
    {
        foreach (var view in await RecipientsAsync(message.MessageId, cancellationToken))
        {
            await hub.Clients.Group(RealtimeHub.Group(message.ProjectId, view.UserId)).SendAsync("messageCreated", view.Message, cancellationToken);
            if (view.UserId != message.SenderUserId)
            {
                await hub.Clients.User(view.UserId.ToString()).SendAsync("unreadChanged", new { projectId = message.ProjectId, unread = view.Unread }, cancellationToken);
            }
        }
    }

    public async Task MessageHiddenAsync(ChatMessageHidden message, CancellationToken cancellationToken)
    {
        foreach (var view in await RecipientsAsync(message.MessageId, cancellationToken))
        {
            await hub.Clients.Group(RealtimeHub.Group(message.ProjectId, view.UserId)).SendAsync("messageHidden", view.Message, cancellationToken);
            await hub.Clients.User(view.UserId.ToString()).SendAsync("unreadChanged", new { projectId = message.ProjectId, unread = view.Unread }, cancellationToken);
        }
    }

    /// <summary>The reader's other devices update their badge.</summary>
    public Task MessagesReadAsync(ChatMessagesRead read, CancellationToken cancellationToken)
        => hub.Clients.User(read.UserId.ToString()).SendAsync("unreadChanged", new { projectId = read.ProjectId, unread = read.Unread }, cancellationToken);

    private async Task<IReadOnlyList<ChatRecipientView>> RecipientsAsync(Guid messageId, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ChatService>().RecipientsAsync(messageId, ct);
    }
}

/// <summary>
/// PERF-01: runs the wrapped events after the request has answered. The fan-out loads every recipient (client, freelancers, all admins)
/// with several queries each, which made the send take seconds under load. Concurrency is bounded; failures are logged only.
/// </summary>
public sealed class BackgroundChatEvents(IChatEvents inner, ILogger<BackgroundChatEvents> logger, int maxConcurrency = 8) : IChatEvents
{
    private readonly SemaphoreSlim gate = new(maxConcurrency);

    public Task MessageCreatedAsync(ChatMessageCreated message, CancellationToken cancellationToken)
        => Enqueue(ct => inner.MessageCreatedAsync(message, ct), "created");

    public Task MessageHiddenAsync(ChatMessageHidden message, CancellationToken cancellationToken)
        => Enqueue(ct => inner.MessageHiddenAsync(message, ct), "hidden");

    public Task MessagesReadAsync(ChatMessagesRead read, CancellationToken cancellationToken)
        => Enqueue(ct => inner.MessagesReadAsync(read, ct), "read");

    private Task Enqueue(Func<CancellationToken, Task> work, string kind)
    {
        _ = Task.Run(async () =>
        {
            await gate.WaitAsync();
            try { await work(CancellationToken.None); }
            catch (Exception ex) { logger.LogError(ex, "Background chat event {Kind} failed", kind); }
            finally { gate.Release(); }
        });
        return Task.CompletedTask;
    }
}

/// <summary>Runs every chat reaction one after the other; one failing does not stop the next (a failure never fails the request).</summary>
public sealed class CompositeChatEvents(params IChatEvents[] inner) : IChatEvents
{
    public Task MessageCreatedAsync(ChatMessageCreated message, CancellationToken cancellationToken)
        => RunAsync(e => e.MessageCreatedAsync(message, cancellationToken));

    public Task MessageHiddenAsync(ChatMessageHidden message, CancellationToken cancellationToken)
        => RunAsync(e => e.MessageHiddenAsync(message, cancellationToken));

    public Task MessagesReadAsync(ChatMessagesRead read, CancellationToken cancellationToken)
        => RunAsync(e => e.MessagesReadAsync(read, cancellationToken));

    private async Task RunAsync(Func<IChatEvents, Task> call)
    {
        List<Exception>? errors = null;
        foreach (var e in inner)
        {
            try { await call(e); }
            catch (Exception ex) when (ex is not OperationCanceledException) { (errors ??= []).Add(ex); }
        }

        if (errors is not null) { throw new AggregateException(errors); }
    }
}

/// <summary>Pushes the new unread-notification count to the user's open connections (SignalR event <c>unreadNotifications</c>).</summary>
public sealed class SignalRNotificationRealtime(IHubContext<RealtimeHub> hub) : Platform.Modules.Notifications.Application.INotificationRealtime
{
    public Task UnreadChangedAsync(Guid userId, int unread, CancellationToken cancellationToken)
        => hub.Clients.User(userId.ToString()).SendAsync("unreadNotifications", new { unread }, cancellationToken);
}
