using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Platform.Modules.Chat.Domain;
using Platform.Modules.Identity.Domain;
using Platform.Modules.Notifications.Domain;
using Platform.Modules.Projects.Domain;
using Platform.Modules.Workflow.Application;
using Platform.Modules.Workflow.Domain;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Notifications.Application;

/// <summary>Thresholds of the jobs (section <c>Notifications:Jobs</c>); the defaults are the SRS values (FR-40, §7 N-21, N-19).</summary>
public sealed class ReminderOptions(IConfiguration configuration)
{
    private IConfigurationSection S => configuration.GetSection("Notifications:Jobs");

    /// <summary>An offer waiting longer than this gets N-21 OFFER_48H (and again every window).</summary>
    public TimeSpan OfferAfter => TimeSpan.FromHours(S.GetValue("OfferHours", 48.0));

    /// <summary>A service waiting for the client longer than this gets N-21 CLIENT_3D (and again every window).</summary>
    public TimeSpan ClientInactiveAfter => TimeSpan.FromDays(S.GetValue("ClientInactiveDays", 3.0));

    /// <summary>A chat message must be unread for this long before it goes into the email digest.</summary>
    public TimeSpan DigestMinAge => TimeSpan.FromMinutes(S.GetValue("DigestMinAgeMinutes", 30.0));

    public TimeSpan DigestLookback => TimeSpan.FromDays(S.GetValue("DigestLookbackDays", 7.0));

    /// <summary>How often the host runs the reminder job (idempotent, so a short interval is safe).</summary>
    public TimeSpan ReminderInterval => TimeSpan.FromMinutes(S.GetValue("ReminderIntervalMinutes", 60.0));

    public TimeSpan DigestInterval => TimeSpan.FromMinutes(S.GetValue("DigestIntervalMinutes", 30.0));
}

/// <summary>
/// The scheduled jobs. Reminders write N-21 events into the outbox (the dispatcher sends them); a service is reminded at most once per
/// window (the outbox row itself is the marker). The chat digest sends one email per recipient and uses
/// <c>chat_read_markers.digest_notified_seq</c> as its marker. Admins get no chat digest.
/// </summary>
public sealed class ReminderJobs(AppDbContext db, IEmailSender email, ReminderOptions options, TimeProvider clock, ILogger<ReminderJobs> logger)
{
    public const string OfferVariant = "OFFER_48H";
    public const string ClientVariant = "CLIENT_3D";

    private static readonly string[] ClientWaiting = [ServiceStatuses.Delivered, ServiceStatuses.AwaitingClient, ServiceStatuses.PendingClientApproval];

    /// <summary>(a) offers in PENDING_ACCEPTANCE for more than the threshold. Returns how many reminders were raised.</summary>
    public async Task<int> RemindPendingOffersAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var limit = now - options.OfferAfter;
        var services = await db.Set<ProjectServiceItem>().AsNoTracking()
            .Where(s => s.Status == ServiceStatuses.PendingAcceptance && s.CurrentFreelancerId != null && s.StatusChangedAt <= limit)
            .Select(s => new { s.Id, s.ProjectId, s.CurrentFreelancerId }).ToListAsync(ct);
        var done = await RecentlyRemindedAsync(OfferVariant, now - options.OfferAfter, ct);
        var count = 0;
        foreach (var s in services.Where(s => !done.Contains(s.Id)))
        {
            Raise(s.Id, s.ProjectId, OfferVariant, s.CurrentFreelancerId, now);
            count++;
        }

        await db.SaveChangesAsync(ct);
        return count;
    }

    /// <summary>(b) services waiting for the client (delivered, a question, a hand-over approval) for more than the threshold.</summary>
    public async Task<int> RemindInactiveClientsAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var limit = now - options.ClientInactiveAfter;
        var services = await db.Set<ProjectServiceItem>().AsNoTracking()
            .Where(s => ClientWaiting.Contains(s.Status) && s.StatusChangedAt <= limit)
            .Select(s => new { s.Id, s.ProjectId }).ToListAsync(ct);
        var done = await RecentlyRemindedAsync(ClientVariant, now - options.ClientInactiveAfter, ct);
        var count = 0;
        foreach (var s in services.Where(s => !done.Contains(s.Id)))
        {
            Raise(s.Id, s.ProjectId, ClientVariant, null, now);
            count++;
        }

        await db.SaveChangesAsync(ct);
        return count;
    }

    private Task<List<Guid>> RecentlyRemindedAsync(string variant, DateTimeOffset since, CancellationToken ct)
        => db.Database.SqlQuery<Guid>($"SELECT aggregate_id AS \"Value\" FROM app.outbox_messages WHERE event_code = 'N-21' AND payload->>'variant' = {variant} AND occurred_at > {since}").ToListAsync(ct);

    private void Raise(Guid serviceId, Guid projectId, string variant, Guid? freelancerId, DateTimeOffset now)
    {
        var payload = new Dictionary<string, string> { ["variant"] = variant, ["projectId"] = projectId.ToString(), ["serviceId"] = serviceId.ToString() };
        if (freelancerId is { } f) { payload["freelancerAfter"] = f.ToString(); }
        db.Set<OutboxMessage>().Add(new OutboxMessage
        {
            Id = Guid.CreateVersion7(),
            EventCode = "N-21",
            AggregateType = "PROJECT_SERVICE",
            AggregateId = serviceId,
            Payload = JsonSerializer.Serialize(payload),
            OccurredAt = now,
            NextAttemptAt = now,
        });
    }

    // ---------- chat email digest ----------

    /// <summary>
    /// One email per recipient with the chat messages that stayed unread for the minimum age since the last digest. Skips admins,
    /// users who turned the chat email off (their marker still moves, so turning it on later does not flood), and users without an email.
    /// Returns the number of emails sent.
    /// </summary>
    public async Task<int> SendChatDigestsAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var cutoff = now - options.DigestMinAge;
        var from = now - options.DigestLookback;
        var query = db.Set<ChatMessage>().AsNoTracking()
            .Join(db.Set<Conversation>().AsNoTracking(), m => m.ConversationId, c => c.Id, (m, c) => new { m, c })
            .Where(x => !x.m.IsHidden && x.m.CreatedAt <= cutoff && x.m.CreatedAt > from)
            .Select(x => new { x.m.ConversationId, x.c.ProjectId, x.m.Seq, x.m.SenderUserId });
        var messages = await query.ToListAsync(ct);
        if (messages.Count == 0)
        {
            return 0;
        }

        var projectIds = messages.Select(m => m.ProjectId).Distinct().ToList();
        var projects = await db.Set<Project>().AsNoTracking().Where(p => projectIds.Contains(p.Id)).Select(p => new { p.Id, p.ClientId, p.Reference }).ToListAsync(ct);
        var freelancers = await db.Set<ProjectServiceItem>().AsNoTracking()
            .Where(s => projectIds.Contains(s.ProjectId) && s.CurrentFreelancerId != null && s.Status != ServiceStatuses.Cancelled)
            .Select(s => new { s.ProjectId, Id = s.CurrentFreelancerId!.Value }).Distinct().ToListAsync(ct);
        var conversationIds = messages.Select(m => m.ConversationId).Distinct().ToList();
        var markers = await db.Set<ChatReadMarker>().Where(x => conversationIds.Contains(x.ConversationId)).ToListAsync(ct);

        var digest = new Dictionary<Guid, List<(string Reference, int Count)>>();
        foreach (var group in messages.GroupBy(m => m.ConversationId))
        {
            var projectId = group.First().ProjectId;
            var project = projects.FirstOrDefault(p => p.Id == projectId);
            if (project is null) { continue; }
            var participants = freelancers.Where(f => f.ProjectId == projectId).Select(f => f.Id).Append(project.ClientId).Distinct().ToList();
            foreach (var user in participants)
            {
                var marker = markers.FirstOrDefault(x => x.ConversationId == group.Key && x.UserId == user);
                var after = Math.Max(marker?.LastReadSeq ?? 0, marker?.DigestNotifiedSeq ?? 0);
                var unread = group.Where(m => m.SenderUserId != user && m.Seq > after).ToList();
                if (unread.Count == 0) { continue; }
                if (marker is null)
                {
                    marker = new ChatReadMarker { ConversationId = group.Key, UserId = user, LastReadSeq = 0 };
                    db.Set<ChatReadMarker>().Add(marker);
                    markers.Add(marker);
                }

                marker.DigestNotifiedSeq = unread.Max(m => m.Seq);
                if (!digest.TryGetValue(user, out var list)) { digest[user] = list = []; }
                list.Add((project.Reference, unread.Count));
            }
        }

        var userIds = digest.Keys.ToList();
        var users = await db.Set<AppUser>().AsNoTracking().Where(u => userIds.Contains(u.Id) && u.Status == UserStatus.Active && u.AnonymizedAt == null && u.Email != null)
            .Select(u => new { u.Id, u.Email, u.PreferredLanguage }).ToListAsync(ct);
        var off = await db.Set<NotificationPreference>().AsNoTracking()
            .Where(p => p.Category == NotificationRules.CategoryChat && p.Channel == "EMAIL" && !p.Enabled && userIds.Contains(p.UserId)).Select(p => p.UserId).ToListAsync(ct);
        var admins = await db.Set<RoleGrant>().AsNoTracking().Where(g => g.Role == "ADMIN" && g.RevokedAt == null && userIds.Contains(g.UserId)).Select(g => g.UserId).ToListAsync(ct);
        await db.SaveChangesAsync(ct);   // the markers move first: a failed send is not repeated (at most once)

        var sent = 0;
        foreach (var u in users.Where(u => !off.Contains(u.Id) && !admins.Contains(u.Id)))
        {
            var ar = !string.Equals(u.PreferredLanguage, "EN", StringComparison.OrdinalIgnoreCase);
            var lines = digest[u.Id].OrderBy(x => x.Reference, StringComparer.Ordinal)
                .Select(x => ar ? $"{x.Reference}: {x.Count} رسالة جديدة" : $"{x.Reference}: {x.Count} new message(s)");
            var message = new EmailMessage(u.Email!, "notif.N-19.digest", ar ? "AR" : "EN",
                ar ? "رسائل جديدة لم تقرأها" : "You have unread messages",
                string.Join("\n", lines), new Dictionary<string, string> { ["eventCode"] = "N-19" });
            try
            {
                await email.SendAsync(message, ct);
                sent++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Chat digest email failed");
            }
        }

        return sent;
    }
}
