using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Npgsql;
using Platform.Modules.Identity.Domain;
using Platform.Modules.Identity.Infrastructure;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Identity.Application;

/// <summary>
/// p11 (CR-3): counts the codes of a user that failed completely and locks the account after N in a row (default 3) for a while (default 24 h).
/// <list type="bullet">
/// <item>Only the one try that uses the LAST attempt of a code counts (<see cref="CountWrongTryAsync"/> tells which one, atomically), so a parallel burst
/// on one code counts once, and unused, expired or resent codes never count.</item>
/// <item>The counter is a single <c>UPDATE … RETURNING</c> (row lock), so N parallel failed codes get N different values and exactly one lock is set.</item>
/// <item>A success resets it. The lock lifts by itself (lazily, on the next check after <c>locked_until</c>).</item>
/// <item>Admins are only ever locked temporarily and the last active, unlocked admin is never locked (rows of all active admins are locked
/// <c>FOR UPDATE</c> in one transaction, so two admins cannot both be locked by parallel requests).</item>
/// </list>
/// Raw SQL on purpose: <c>users</c> rows carry an xmin concurrency token that a tracked entity would trip over.
/// </summary>
public sealed class CodeLockService(AppDbContext db, ISecuritySettings settings, TimeProvider clock, ActiveUserGuard activeUsers, ILogger<CodeLockService> logger)
{
    public const string LockReason = "too_many_wrong_codes";
    public const string LockedErrorCode = "account_locked";

    /// <summary>The code tables that hold a per-code try counter.</summary>
    public enum CodeTable
    {
        OtpRequest,
        ActionToken,
    }

    /// <summary><see cref="Exhausted"/>: this try used the last attempt (or none was left); <see cref="Completed"/>: this very try is the one that used it (true for exactly one try per code).</summary>
    public readonly record struct WrongTry(bool Exhausted, bool Completed);

    // ------------------------------------------------------------------ the try counter of one code

    /// <summary>Counts one wrong try of a code: <c>UPDATE … WHERE attempts &lt; max_attempts RETURNING</c>, so parallel tries cannot buy extra attempts.</summary>
    public async Task<WrongTry> CountWrongTryAsync(CodeTable table, Guid codeId, CancellationToken ct)
    {
        var sql = table == CodeTable.OtpRequest
            ? "UPDATE app.otp_requests SET attempts = attempts + 1 WHERE id = @id AND attempts < max_attempts RETURNING attempts, max_attempts"
            : "UPDATE app.user_action_tokens SET attempts = attempts + 1 WHERE id = @id AND attempts < max_attempts RETURNING attempts, max_attempts";
        return await RunAsync(sql, p => p.AddWithValue("id", codeId), async cmd =>
        {
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
            {
                return new WrongTry(true, false);   // already used up
            }

            var done = reader.GetInt16(0) >= reader.GetInt16(1);
            return new WrongTry(done, done);
        }, ct);
    }

    // ------------------------------------------------------------------ counting and locking

    /// <summary>
    /// Call when <see cref="WrongTry.Completed"/> was true (a code failed completely). <paramref name="userId"/> null (a number or email without an
    /// account) locks nothing. Never throws for a missing user.
    /// </summary>
    public async Task CodeFailedAsync(Guid? userId, WrongTry result, CancellationToken ct)
    {
        if (userId is not { } id || !result.Completed)
        {
            return;
        }

        var now = clock.GetUtcNow();
        var s = await settings.GetAsync(ct);
        var count = await RunAsync(
            "UPDATE app.users SET consecutive_failed_codes = consecutive_failed_codes + 1 " +
            "WHERE id = @id AND status = 'ACTIVE' AND (locked_until IS NULL OR locked_until <= @now) RETURNING consecutive_failed_codes",
            p => { p.AddWithValue("id", id); p.AddWithValue("now", now); },
            async cmd => await cmd.ExecuteScalarAsync(ct) is int n ? n : 0,
            ct);
        if (count >= s.FailedCodesBeforeLock)   // >=: the setting may have been lowered below a running count
        {
            await LockAsync(id, now, s, ct);
        }
    }

    private async Task LockAsync(Guid userId, DateTimeOffset now, SecuritySettingsSnapshot s, CancellationToken ct)
    {
        var until = now.AddMinutes(s.LockMinutes);
        var own = db.Database.CurrentTransaction is null;
        var tx = own ? await db.Database.BeginTransactionAsync(ct) : null;
        try
        {
            var admin = await RunAsync("SELECT EXISTS (SELECT 1 FROM app.role_grants WHERE user_id = @id AND role = 'ADMIN' AND revoked_at IS NULL)",
                p => p.AddWithValue("id", userId), async cmd => (bool)(await cmd.ExecuteScalarAsync(ct))!, ct);
            if (admin)
            {
                // Serialise every admin lock: take the rows of all active admins, then look for another admin who is active and not locked.
                await RunAsync(
                    "SELECT u.id FROM app.users u WHERE u.status = 'ACTIVE' AND EXISTS (SELECT 1 FROM app.role_grants g WHERE g.user_id = u.id AND g.role = 'ADMIN' AND g.revoked_at IS NULL) ORDER BY u.id FOR UPDATE",
                    _ => { }, async cmd => { await using var r = await cmd.ExecuteReaderAsync(ct); while (await r.ReadAsync(ct)) { } return 0; }, ct);
                var others = await RunAsync(
                    "SELECT count(*) FROM app.users u WHERE u.id <> @id AND u.status = 'ACTIVE' AND (u.locked_until IS NULL OR u.locked_until <= @now) " +
                    "AND EXISTS (SELECT 1 FROM app.role_grants g WHERE g.user_id = u.id AND g.role = 'ADMIN' AND g.revoked_at IS NULL)",
                    p => { p.AddWithValue("id", userId); p.AddWithValue("now", now); }, async cmd => Convert.ToInt64(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture), ct);
                if (others == 0)
                {
                    await WriteAuditAsync("USER_LOCK_SKIPPED", userId, now, "lock_skipped_last_admin", "{\"reason\":\"last_active_admin\"}", ct);
                    await RunAsync("UPDATE app.users SET consecutive_failed_codes = 0 WHERE id = @id", p => p.AddWithValue("id", userId), async cmd => await cmd.ExecuteNonQueryAsync(ct), ct);
                    if (tx is not null) { await tx.CommitAsync(ct); }

                    logger.LogWarning("Account {UserId} reached the failed-code limit but is the last active admin: not locked", userId);
                    return;
                }
            }

            var locked = await RunAsync(
                "UPDATE app.users SET locked_until = @until, locked_at = @now, lock_reason = @reason " +
                "WHERE id = @id AND status = 'ACTIVE' AND (locked_until IS NULL OR locked_until <= @now)",
                p => { p.AddWithValue("id", userId); p.AddWithValue("until", until); p.AddWithValue("now", now); p.AddWithValue("reason", LockReason); },
                async cmd => await cmd.ExecuteNonQueryAsync(ct), ct);
            if (locked == 1)
            {
                await RunAsync("UPDATE app.refresh_tokens SET revoked_at = @now, revoked_reason = 'LOCKED' WHERE user_id = @id AND revoked_at IS NULL",
                    p => { p.AddWithValue("id", userId); p.AddWithValue("now", now); }, async cmd => await cmd.ExecuteNonQueryAsync(ct), ct);
                await WriteAuditAsync("USER_LOCKED", userId, now, LockReason,
                    "{\"lockedUntil\":\"" + until.ToString("O", CultureInfo.InvariantCulture) + "\",\"lockMinutes\":" + s.LockMinutes.ToString(CultureInfo.InvariantCulture) + "}", ct);
            }

            if (tx is not null) { await tx.CommitAsync(ct); }
            if (locked == 1)
            {
                activeUsers.Invalidate(userId);   // existing access tokens stop working (the guard treats a locked user as not active)
                logger.LogInformation("Account {UserId} locked until {Until} after too many wrong codes", userId, until);
            }
        }
        finally
        {
            if (tx is not null) { await tx.DisposeAsync(); }
        }
    }

    private Task WriteAuditAsync(string action, Guid userId, DateTimeOffset now, string reason, string json, CancellationToken ct)
        => RunAsync(
            "INSERT INTO app.audit_log (id, occurred_at, actor_type, action, entity_type, entity_id, reason, new_values) VALUES (@id, @now, 'SYSTEM', @action, 'USER', @uid, @reason, @json::jsonb)",
            p => { p.AddWithValue("id", Guid.CreateVersion7()); p.AddWithValue("now", now); p.AddWithValue("action", action); p.AddWithValue("uid", userId); p.AddWithValue("reason", reason); p.AddWithValue("json", json); },
            async cmd => await cmd.ExecuteNonQueryAsync(ct), ct);

    // ------------------------------------------------------------------ checking, lifting, resetting

    /// <summary>
    /// Null when the user may continue. While <c>locked_until</c> is in the future the <c>account_locked</c> error (with lockedUntil and the support
    /// email). An expired lock is lifted here (lazily): the columns and the counter are cleared on the entity (saved with the caller's changes when it is
    /// tracked) or in the database (when it is not tracked).
    /// </summary>
    public async Task<Error?> CheckAsync(AppUser user, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (user.LockedUntil is not { } until)
        {
            return null;
        }

        var now = clock.GetUtcNow();
        if (until > now)
        {
            return await LockedErrorAsync(until, ct);
        }

        if (db.Entry(user).State == EntityState.Detached)
        {
            await RunAsync("UPDATE app.users SET locked_until = NULL, locked_at = NULL, lock_reason = NULL, consecutive_failed_codes = 0 WHERE id = @id AND locked_until <= @now",
                p => { p.AddWithValue("id", user.Id); p.AddWithValue("now", now); }, async cmd => await cmd.ExecuteNonQueryAsync(ct), ct);
        }

        user.LockedUntil = null;
        user.LockedAt = null;
        user.LockReason = null;
        user.ConsecutiveFailedCodes = 0;
        activeUsers.Invalidate(user.Id);
        return null;
    }

    /// <summary><see cref="CheckAsync(AppUser, CancellationToken)"/> for a user id (loads the user row without tracking).</summary>
    public async Task<Error?> CheckAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Set<AppUser>().AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        return user is null ? null : await CheckAsync(user, ct);
    }

    public async Task<Error> LockedErrorAsync(DateTimeOffset until, CancellationToken ct)
    {
        var s = await settings.GetAsync(ct);
        return new Error(LockedErrorCode, "This account is locked for a while after too many wrong codes. Contact support if you need access sooner.", null,
            new Dictionary<string, object?> { ["lockedUntil"] = until, ["supportEmail"] = s.SupportEmail });
    }

    /// <summary>A success (sign-in, code accepted) resets the failed-codes-in-a-row counter of an account that is not tracked by the context.</summary>
    public Task ResetAsync(Guid userId, CancellationToken ct)
        => RunAsync("UPDATE app.users SET consecutive_failed_codes = 0 WHERE id = @id AND consecutive_failed_codes <> 0",
            p => p.AddWithValue("id", userId), async cmd => await cmd.ExecuteNonQueryAsync(ct), ct);

    // ------------------------------------------------------------------ plumbing

    private async Task<T> RunAsync<T>(string sql, Action<NpgsqlParameterCollection> bind, Func<NpgsqlCommand, Task<T>> run, CancellationToken ct)
    {
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await using var cmd = new NpgsqlCommand(sql, (NpgsqlConnection)db.Database.GetDbConnection());
            if (db.Database.CurrentTransaction is { } current)
            {
                cmd.Transaction = (NpgsqlTransaction)current.GetDbTransaction();
            }

            bind(cmd.Parameters);
            return await run(cmd);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }
}
