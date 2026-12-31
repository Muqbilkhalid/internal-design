using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Platform.Modules.Identity.Domain;
using Platform.Persistence;

namespace Platform.Modules.Identity.Application;

/// <summary>
/// p8 M7 rule 1 (client decision 2026-12-27): an email/password sign-up whose email is still not verified after
/// <see cref="AuthOptions.UnverifiedAccountDays"/> days is closed and anonymized (<see cref="AccountAnonymizer"/>), and an
/// <c>ACCOUNT_DELETED</c> / <c>unverified_expired</c> security event is written (no method: system job). Only plain client
/// sign-ups qualify: a confirmed mobile, a Google/Apple login, a freelancer/admin role or any project keeps the account.
/// Runs in the Worker on the app connection (the same rights as the client's own deletion).
/// </summary>
public sealed class UnverifiedAccountCleaner(AppDbContext db, IOptions<AuthOptions> options, TimeProvider clock, ILogger<UnverifiedAccountCleaner> logger)
{
    public const int BatchSize = 200;

    public async Task<int> RunAsync(CancellationToken ct)
    {
        var days = options.Value.UnverifiedAccountDays;
        if (days <= 0)
        {
            return 0;
        }

        var now = clock.GetUtcNow();
        var cutoff = now.AddDays(-days);
        var closed = 0;

        // M4A-1: candidates are read page by page (keyset on CreatedAt, Id). Project owners are skipped inside the loop,
        // so a page made only of them must not end the run: keep paging until BatchSize accounts are closed or the
        // candidates run out.
        DateTimeOffset? afterCreated = null;
        var afterId = Guid.Empty;
        while (closed < BatchSize)
        {
            var query = db.Set<AppUser>().AsNoTracking()
                .Where(u => u.Status == UserStatus.Active && !u.EmailConfirmed && u.Email != null && u.PasswordHash != null && !u.MobileConfirmed && u.CreatedAt < cutoff)
                .Where(u => !db.Set<ExternalLogin>().Any(l => l.UserId == u.Id))
                .Where(u => !db.Set<RoleGrant>().Any(g => g.UserId == u.Id && g.Role != "CLIENT"));
            if (afterCreated is { } ac)
            {
                var aid = afterId;
                query = query.Where(u => u.CreatedAt > ac || (u.CreatedAt == ac && u.Id.CompareTo(aid) > 0));
            }

            var page = await query
                .OrderBy(u => u.CreatedAt).ThenBy(u => u.Id)
                .Select(u => new { u.Id, u.CreatedAt })
                .Take(BatchSize)
                .ToListAsync(ct);
            if (page.Count == 0)
            {
                break;
            }

            afterCreated = page[^1].CreatedAt;
            afterId = page[^1].Id;
            closed += await CloseAsync(page.Select(p => p.Id), now, BatchSize - closed, ct);
            if (page.Count < BatchSize)
            {
                break;
            }
        }

        if (closed > 0)
        {
            logger.LogInformation("Closed {Count} sign-ups not verified within {Days} days", closed, days);
        }

        return closed;
    }

    private async Task<int> CloseAsync(IEnumerable<Guid> ids, DateTimeOffset now, int limit, CancellationToken ct)
    {
        var closed = 0;
        foreach (var id in ids)
        {
            if (closed >= limit)
            {
                break;
            }

            var hasProjects = await db.Database
                .SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM app.projects WHERE client_id = {id}")
                .SingleAsync(ct) > 0;
            if (hasProjects)
            {
                continue;   // created before the rule: never remove work silently
            }

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var user = await db.Set<AppUser>().FirstOrDefaultAsync(u => u.Id == id && u.Status == UserStatus.Active && !u.EmailConfirmed, ct);
            if (user is null)
            {
                continue;   // verified or closed meanwhile
            }

            await AccountAnonymizer.AnonymizeAsync(db, user, now, ct);
            db.Add(new SecurityEvent
            {
                Id = Guid.CreateVersion7(),
                OccurredAt = now,
                EventType = "ACCOUNT_DELETED",
                Outcome = "SUCCESS",
                UserId = id,
                Method = null,   // system job (the method check allows sign-in methods only)
                FailureReason = "unverified_expired",
            });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            db.ChangeTracker.Clear();
            closed++;
        }

        return closed;
    }
}
