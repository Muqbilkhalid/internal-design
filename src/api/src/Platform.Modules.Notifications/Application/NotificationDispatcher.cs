using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Platform.Modules.Identity.Domain;
using Platform.Modules.Notifications.Domain;
using Platform.Modules.Projects.Domain;
using Platform.Modules.Workflow.Application;
using Platform.Modules.Workflow.Domain;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Notifications.Application;

/// <summary>
/// Reads the outbox after the commit (NFR-17): resolves the recipients and channels of each N-event (SRS §7), writes the in-app
/// rows and one dispatch row per email or push, then sends the dispatches with retries. A failure here never touches the workflow
/// change that raised the event. Rules: the actor is never told about their own action, deactivated and deleted users get
/// nothing, push goes to clients only (ids and event code only), and a chat or reminder email is skipped when the user turned it off.
/// </summary>
public sealed class NotificationDispatcher(
    AppDbContext db, NotificationRenderer renderer, INotificationRealtime realtime, IEmailSender email, IPushSender push,
    TimeProvider clock, ILogger<NotificationDispatcher> logger)
{
    public const int MaxAttempts = 5;
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(5);

    /// <summary>One resolved recipient of an event.</summary>
    public sealed record Planned(Guid UserId, Audience Audience, Channels Channels);

    // ---------- step 1: outbox → in-app rows + dispatch rows ----------

    /// <summary>Handles the due N-events of the outbox. Returns how many were handled.</summary>
    public async Task<int> ProcessOutboxAsync(CancellationToken ct, int batch = 50)
    {
        var now = clock.GetUtcNow();
        var due = await db.Set<OutboxMessage>().AsNoTracking()
            .Where(o => o.EventCode.StartsWith("N-") && o.NextAttemptAt <= now && (o.Status == "PENDING" || o.Status == "FAILED" || o.Status == "PROCESSING"))
            .OrderBy(o => o.OccurredAt).Select(o => o.Id).Take(batch).ToListAsync(ct);
        var handled = 0;
        foreach (var id in due)
        {
            var claimed = await db.Set<OutboxMessage>()
                .Where(o => o.Id == id && o.NextAttemptAt <= now && (o.Status == "PENDING" || o.Status == "FAILED" || o.Status == "PROCESSING"))
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, "PROCESSING").SetProperty(o => o.NextAttemptAt, now + Lease).SetProperty(o => o.Attempts, o => (short)(o.Attempts + 1)), ct);
            if (claimed == 0)
            {
                continue;
            }

            var message = await db.Set<OutboxMessage>().FirstAsync(o => o.Id == id, ct);
            try
            {
                var unreadFor = await HandleAsync(message, ct);
                handled++;
                foreach (var userId in unreadFor)
                {
                    await TryRealtimeAsync(userId, ct);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                db.ChangeTracker.Clear();
                logger.LogError(ex, "Notification event {OutboxId} failed", id);
                var attempts = await db.Set<OutboxMessage>().Where(o => o.Id == id).Select(o => (int)o.Attempts).FirstAsync(ct);
                var dead = attempts >= MaxAttempts;
                var next = now + TimeSpan.FromSeconds(Math.Pow(2, attempts) * 15);
                await db.Set<OutboxMessage>().Where(o => o.Id == id).ExecuteUpdateAsync(s => s
                    .SetProperty(o => o.Status, dead ? "DEAD" : "FAILED").SetProperty(o => o.NextAttemptAt, next).SetProperty(o => o.LastError, ex.GetType().Name), ct);
            }
        }

        return handled;
    }

    private async Task<IReadOnlyCollection<Guid>> HandleAsync(OutboxMessage message, CancellationToken ct)
    {
        var p = NotificationRenderer.ParseParams(message.Payload);
        var planned = await PlanAsync(message.EventCode, message.AggregateId, p, ct);
        var now = clock.GetUtcNow();
        var variant = p.GetValueOrDefault("transition") ?? p.GetValueOrDefault("variant");
        var projectId = Guid.TryParse(p.GetValueOrDefault("projectId"), out var pid) ? pid : (Guid?)null;
        var serviceId = Guid.TryParse(p.GetValueOrDefault("serviceId"), out var sid) ? sid : (Guid?)null;
        var category = NotificationRules.CategoryOf(message.EventCode);
        var userIds = planned.Select(q => q.UserId).ToList();
        var emailOff = category is null ? [] : await db.Set<NotificationPreference>().AsNoTracking()
            .Where(x => x.Category == category && x.Channel == "EMAIL" && !x.Enabled && userIds.Contains(x.UserId))
            .Select(x => x.UserId).ToListAsync(ct);
        var withDevice = await db.Set<UserDevice>().AsNoTracking()
            .Where(d => d.DisabledAt == null && userIds.Contains(d.UserId)).Select(d => d.UserId).Distinct().ToListAsync(ct);
        var emails = await db.Set<AppUser>().AsNoTracking().Where(u => userIds.Contains(u.Id) && u.Email != null).Select(u => u.Id).ToListAsync(ct);

        var inApp = new List<Guid>();
        foreach (var r in planned)
        {
            if (r.Channels.HasFlag(Channels.InApp))
            {
                var stored = new Dictionary<string, string?>
                {
                    ["variant"] = variant,
                    ["projectId"] = projectId?.ToString(),
                    ["serviceId"] = serviceId?.ToString(),
                    ["audience"] = r.Audience == Audience.Admins ? "admin" : r.Audience == Audience.Client ? "client" : null,
                    ["freelancerId"] = message.EventCode == "N-03" && r.Audience == Audience.Client ? p.GetValueOrDefault("freelancerAfter") : null,
                };
                db.Set<Notification>().Add(new Notification
                {
                    Id = Guid.CreateVersion7(),
                    UserId = r.UserId,
                    EventCode = message.EventCode,
                    TemplateKey = variant is null ? message.EventCode : $"{message.EventCode}.{variant}",
                    Params = JsonSerializer.Serialize(stored.Where(x => x.Value is not null).ToDictionary(x => x.Key, x => x.Value)),
                    ProjectId = projectId,
                    ProjectServiceId = serviceId,
                    CreatedAt = now,
                });
                inApp.Add(r.UserId);
            }

            if (r.Channels.HasFlag(Channels.Email))
            {
                var skip = emailOff.Contains(r.UserId) || !emails.Contains(r.UserId);
                db.Set<NotificationDispatch>().Add(NewDispatch(message.Id, r.UserId, DispatchChannels.Email, skip, now));
            }

            if (r.Channels.HasFlag(Channels.Push))
            {
                db.Set<NotificationDispatch>().Add(NewDispatch(message.Id, r.UserId, DispatchChannels.Push, !withDevice.Contains(r.UserId), now));
            }
        }

        message.Status = "PROCESSED";
        message.ProcessedAt = now;
        message.LastError = null;
        await db.SaveChangesAsync(ct);
        return inApp;
    }

    private static NotificationDispatch NewDispatch(Guid outboxId, Guid userId, string channel, bool skipped, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        OutboxMessageId = outboxId,
        RecipientUserId = userId,
        Channel = channel,
        IdempotencyKey = $"{outboxId}:{userId}:{channel}",
        Status = skipped ? DispatchStatuses.Skipped : DispatchStatuses.Pending,
        NextAttemptAt = now,
        CreatedAt = now,
    };

    /// <summary>Who gets the event, with the merged channels. Pure data → recipients; the tests call it for every N-event.</summary>
    public async Task<IReadOnlyList<Planned>> PlanAsync(string eventCode, Guid aggregateId, IReadOnlyDictionary<string, string> p, CancellationToken ct)
    {
        var variant = p.GetValueOrDefault("transition") ?? p.GetValueOrDefault("variant");
        Guid? Id(string key) => Guid.TryParse(p.GetValueOrDefault(key), out var g) ? g : null;
        var actor = Id("actorUserId");
        var projectId = Id("projectId") ?? (eventCode == "N-01" ? aggregateId : null);
        var clientId = projectId is null ? null : await db.Set<Project>().AsNoTracking().Where(x => x.Id == projectId).Select(x => (Guid?)x.ClientId).FirstOrDefaultAsync(ct);

        var merged = new Dictionary<Guid, Planned>();
        foreach (var rule in NotificationRules.For(eventCode, variant))
        {
            IReadOnlyCollection<Guid> users = rule.Audience switch
            {
                Audience.Client => clientId is { } c ? [c] : [],
                Audience.Freelancer => (Id("freelancerAfter") ?? Id("freelancerBefore")) is { } f ? [f] : [],
                Audience.PreviousFreelancer => Id("freelancerBefore") is { } b ? [b] : [],
                Audience.Admins => await db.Set<RoleGrant>().AsNoTracking().Where(g => g.Role == "ADMIN" && g.RevokedAt == null).Select(g => g.UserId).Distinct().ToListAsync(ct),
                Audience.Participants => await ParticipantsAsync(projectId, clientId, ct),
                Audience.TheUser => Id("userId") is { } u ? [u] : [],
                _ => [],
            };
            foreach (var user in users)
            {
                merged[user] = merged.TryGetValue(user, out var existing)
                    ? existing with { Channels = existing.Channels | rule.Channels }
                    : new Planned(user, rule.Audience, rule.Channels);
            }
        }

        if (actor is { } a)
        {
            merged.Remove(a);   // nobody is told about their own action
        }

        var ids = merged.Keys.ToList();
        var active = await db.Set<AppUser>().AsNoTracking().Where(u => ids.Contains(u.Id) && u.Status == UserStatus.Active && u.AnonymizedAt == null).Select(u => u.Id).ToListAsync(ct);
        var clients = await db.Set<RoleGrant>().AsNoTracking().Where(g => g.Role == "CLIENT" && g.RevokedAt == null && ids.Contains(g.UserId)).Select(g => g.UserId).ToListAsync(ct);
        return merged.Values
            .Where(r => active.Contains(r.UserId))
            .Select(r => clients.Contains(r.UserId) ? r : r with { Channels = r.Channels & ~Channels.Push })   // push is for clients only
            .Where(r => r.Channels != Channels.None)
            .ToList();
    }

    private async Task<IReadOnlyCollection<Guid>> ParticipantsAsync(Guid? projectId, Guid? clientId, CancellationToken ct)
    {
        var list = new List<Guid>();
        if (clientId is { } c)
        {
            list.Add(c);
        }

        if (projectId is { } p)
        {
            list.AddRange(await db.Set<ProjectServiceItem>().AsNoTracking()
                .Where(s => s.ProjectId == p && s.CurrentFreelancerId != null && s.Status != ServiceStatuses.Cancelled)
                .Select(s => s.CurrentFreelancerId!.Value).Distinct().ToListAsync(ct));
        }

        return list;
    }

    private async Task TryRealtimeAsync(Guid userId, CancellationToken ct)
    {
        try
        {
            var unread = await db.Set<Notification>().AsNoTracking().CountAsync(n => n.UserId == userId && n.ReadAt == null, ct);
            await realtime.UnreadChangedAsync(userId, unread, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not push the unread counter");
        }
    }

    // ---------- step 2: dispatch rows → email / push ----------

    /// <summary>Sends the due email and push dispatches. Returns how many were sent.</summary>
    public async Task<int> SendDueAsync(CancellationToken ct, int batch = 100)
    {
        var now = clock.GetUtcNow();
        var due = await db.Set<NotificationDispatch>().AsNoTracking()
            .Where(d => d.NextAttemptAt <= now && (d.Status == DispatchStatuses.Pending || d.Status == DispatchStatuses.Failed || d.Status == DispatchStatuses.Sending) && d.Channel != DispatchChannels.InApp)
            .OrderBy(d => d.CreatedAt).Select(d => d.Id).Take(batch).ToListAsync(ct);
        var sent = 0;
        foreach (var id in due)
        {
            var claimed = await db.Set<NotificationDispatch>()
                .Where(d => d.Id == id && d.NextAttemptAt <= now && (d.Status == DispatchStatuses.Pending || d.Status == DispatchStatuses.Failed || d.Status == DispatchStatuses.Sending))
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, DispatchStatuses.Sending).SetProperty(d => d.NextAttemptAt, now + Lease).SetProperty(d => d.Attempts, d => (short)(d.Attempts + 1)), ct);
            if (claimed == 0)
            {
                continue;
            }

            db.ChangeTracker.Clear();
            var dispatch = await db.Set<NotificationDispatch>().FirstAsync(d => d.Id == id, ct);
            try
            {
                var outcome = await SendOneAsync(dispatch, ct);
                dispatch.Status = outcome ? DispatchStatuses.Sent : DispatchStatuses.Skipped;
                dispatch.SentAt = outcome ? clock.GetUtcNow() : null;
                dispatch.LastError = null;
                sent += outcome ? 1 : 0;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Sending dispatch {DispatchId} failed", id);
                dispatch.LastError = ex.GetType().Name;
                dispatch.Status = dispatch.Attempts >= MaxAttempts ? DispatchStatuses.Dead : DispatchStatuses.Failed;
                dispatch.NextAttemptAt = now + TimeSpan.FromSeconds(Math.Pow(2, dispatch.Attempts) * 15);
            }

            await db.SaveChangesAsync(ct);
        }

        return sent;
    }

    private async Task<bool> SendOneAsync(NotificationDispatch dispatch, CancellationToken ct)
    {
        var outbox = await db.Set<OutboxMessage>().AsNoTracking().FirstAsync(o => o.Id == dispatch.OutboxMessageId, ct);
        var user = await db.Set<AppUser>().AsNoTracking().FirstAsync(u => u.Id == dispatch.RecipientUserId, ct);
        if (user.Status != UserStatus.Active || user.AnonymizedAt is not null)
        {
            return false;
        }

        var p = NotificationRenderer.ParseParams(outbox.Payload);
        var variant = p.GetValueOrDefault("transition") ?? p.GetValueOrDefault("variant");
        var language = string.Equals(user.PreferredLanguage, "EN", StringComparison.OrdinalIgnoreCase) ? "EN" : "AR";
        if (dispatch.Channel == DispatchChannels.Push)
        {
            var devices = await db.Set<UserDevice>().AsNoTracking().Where(d => d.UserId == user.Id && d.DisabledAt == null).ToListAsync(ct);
            if (devices.Count == 0)
            {
                return false;
            }

            var data = new Dictionary<string, string> { ["eventCode"] = outbox.EventCode };   // ids and the event code only
            foreach (var key in new[] { "projectId", "serviceId" })
            {
                if (p.TryGetValue(key, out var value))
                {
                    data[key] = value;
                }
            }

            // The outbox id collapses a repeat (same id) into the earlier banner on the device.
            var collapseId = outbox.Id.ToString("N");
            var result = await PushDelivery.SendToDevicesAsync(
                push, devices.Select(d => (d.Id, new PushMessage(d.PushToken, d.Platform, outbox.EventCode, data, collapseId))),
                (wait, token) => Task.Delay(wait, clock, token), logger, ct);

            foreach (var deviceId in result.DeadDevices)
            {
                // The provider says this token is dead (app uninstalled, token rotated): stop sending to it. The app registers a fresh token on its next start.
                await db.Set<UserDevice>().Where(d => d.Id == deviceId && d.DisabledAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(d => d.DisabledAt, clock.GetUtcNow()), ct);
            }

            if (result.Delivered == 0 && result.FirstFailure is not null)
            {
                // Nobody got the push, so a retry of the whole row cannot duplicate anything.
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(result.FirstFailure).Throw();
            }

            return result.Delivered > 0;
        }

        var audience = (await PlanAsync(outbox.EventCode, outbox.AggregateId, p, ct)).FirstOrDefault(r => r.UserId == user.Id)?.Audience;
        var storedParams = new Dictionary<string, string>(p);
        if (outbox.EventCode == "N-03" && audience == Audience.Client)
        {
            storedParams["freelancerId"] = p.GetValueOrDefault("freelancerAfter") ?? string.Empty;
        }

        storedParams["variant"] = variant ?? string.Empty;
        if (audience is Audience.Admins) { storedParams["audience"] = "admin"; }
        if (audience is Audience.Client) { storedParams["audience"] = "client"; }
        var role = audience == Audience.Admins ? Roles.Admin : audience == Audience.Client ? Roles.Client : Roles.Freelancer;
        var rendered = (await renderer.RenderAsync([new NotificationRenderer.Item(outbox.EventCode, storedParams)], language, role, ct))[0];
        var message = new EmailMessage(user.Email!, $"notif.{outbox.EventCode}", language, rendered.Title, rendered.Body,
            new Dictionary<string, string> { ["eventCode"] = outbox.EventCode, ["route"] = rendered.Link.Route });
        await email.SendAsync(message, ct);
        return true;
    }
}
