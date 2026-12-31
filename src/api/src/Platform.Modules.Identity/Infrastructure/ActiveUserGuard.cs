using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Platform.Modules.Identity.Domain;
using Platform.Persistence;

namespace Platform.Modules.Identity.Infrastructure;

/// <summary>
/// Rejects access tokens of users who are no longer ACTIVE (deleted now, deactivated in M2/FR-16). The status is cached
/// for a short time per user; the instance that changes a status calls <see cref="Invalidate"/>, other instances wait out
/// the time to live.
/// </summary>
public sealed class ActiveUserGuard(IMemoryCache cache, TimeProvider? clock = null)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    /// <summary>How long a status answer is reused (at most one minute: the longest a token of a deactivated user can live elsewhere).</summary>
    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(30);

    private static string Key(Guid userId) => "user-active:" + userId.ToString("N");

    /// <summary>True when the user exists and has status ACTIVE.</summary>
    public async Task<bool> IsActiveAsync(Guid userId, AppDbContext db, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        if (cache.TryGetValue(Key(userId), out bool known))
        {
            return known;
        }

        var now = _clock.GetUtcNow();   // p11: an account locked after too many wrong codes is not active until the lock ends
        var active = await db.Set<AppUser>().AsNoTracking().AnyAsync(u => u.Id == userId && u.Status == UserStatus.Active && (u.LockedUntil == null || u.LockedUntil <= now), ct);
        cache.Set(Key(userId), active, Ttl);
        return active;
    }

    /// <summary>Forget the cached status (call after deleting or deactivating an account).</summary>
    public void Invalidate(Guid userId) => cache.Remove(Key(userId));
}
