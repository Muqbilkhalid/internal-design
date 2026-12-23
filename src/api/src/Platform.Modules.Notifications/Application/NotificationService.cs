using Microsoft.EntityFrameworkCore;
using Platform.Modules.Identity.Domain;
using Platform.Modules.Notifications.Domain;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Notifications.Application;

/// <summary>The caller's own inbox, push tokens and email preferences (FR-57..FR-60). Every query is filtered by the caller's id, so nobody reaches another user's rows.</summary>
public sealed class NotificationService(AppDbContext db, NotificationRenderer renderer, INotificationRealtime realtime, TimeProvider clock)
{
    public const int MaxPageSize = 100;

    public async Task<PagedResult<NotificationDto>> ListAsync(CurrentUser user, int? page, int? pageSize, bool unreadOnly, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var p = Math.Max(page ?? 1, 1);
        var size = Math.Clamp(pageSize ?? 20, 1, MaxPageSize);
        var query = db.Set<Notification>().AsNoTracking().Where(n => n.UserId == user.Id);
        if (unreadOnly)
        {
            query = query.Where(n => n.ReadAt == null);
        }

        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).Skip((p - 1) * size).Take(size).ToListAsync(ct);
        var rendered = await renderer.RenderAsync(rows.Select(n => new NotificationRenderer.Item(n.EventCode, NotificationRenderer.ParseParams(n.Params))).ToList(), await LanguageAsync(user.Id, ct), RoleOf(user), ct);
        var items = rows.Select((n, i) => new NotificationDto(n.Id, n.EventCode, rendered[i].Title, rendered[i].Body, n.CreatedAt, n.ReadAt, n.ReadAt is not null, rendered[i].Link)).ToList();
        return new PagedResult<NotificationDto>(items, p, size, total);
    }

    public async Task<UnreadCountDto> UnreadAsync(CurrentUser user, CancellationToken ct)
        => new(await UnreadCountAsync(user.Id, ct));

    /// <summary>Marks one notification read. Someone else's or a missing id is 404 <c>not_found</c> (nothing about other users is revealed).</summary>
    public async Task<Result<MarkedReadDto>> MarkReadAsync(CurrentUser user, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var exists = await db.Set<Notification>().AnyAsync(n => n.Id == id && n.UserId == user.Id, ct);
        if (!exists)
        {
            return Result.Failure<MarkedReadDto>(NotificationErrors.NotFound);
        }

        var now = clock.GetUtcNow();
        var marked = await db.Set<Notification>().Where(n => n.Id == id && n.UserId == user.Id && n.ReadAt == null).ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now), ct);
        return Result.Success(await AfterReadAsync(user.Id, marked, ct));
    }

    public async Task<MarkedReadDto> MarkAllReadAsync(CurrentUser user, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var now = clock.GetUtcNow();
        var marked = await db.Set<Notification>().Where(n => n.UserId == user.Id && n.ReadAt == null).ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now), ct);
        return await AfterReadAsync(user.Id, marked, ct);
    }

    private async Task<MarkedReadDto> AfterReadAsync(Guid userId, int marked, CancellationToken ct)
    {
        var unread = await UnreadCountAsync(userId, ct);
        if (marked > 0)
        {
            try { await realtime.UnreadChangedAsync(userId, unread, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException) { /* the other devices catch up on their next call */ }
        }

        return new MarkedReadDto(marked, unread);
    }

    private Task<int> UnreadCountAsync(Guid userId, CancellationToken ct) => db.Set<Notification>().CountAsync(n => n.UserId == userId && n.ReadAt == null, ct);

    private async Task<string> LanguageAsync(Guid userId, CancellationToken ct)
        => await db.Set<AppUser>().AsNoTracking().Where(u => u.Id == userId).Select(u => u.PreferredLanguage).FirstOrDefaultAsync(ct) is "EN" ? "EN" : "AR";

    private static string RoleOf(CurrentUser user)
        => user.IsInRole(Roles.Admin) ? Roles.Admin : user.IsInRole(Roles.Freelancer) ? Roles.Freelancer : Roles.Client;

    // ---------- devices ----------

    /// <summary>Registers (or refreshes) the push token of a client's phone. A token already held by another account moves to the caller (a shared phone).</summary>
    public async Task<Result<DeviceDto>> RegisterDeviceAsync(CurrentUser user, RegisterDeviceRequest? request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var errors = new Dictionary<string, string[]>();
        var token = request?.Token?.Trim();
        if (string.IsNullOrEmpty(token)) { errors["token"] = ["required"]; }
        else if (token.Length > 512) { errors["token"] = ["max_length_512"]; }
        var platform = request?.Platform?.Trim().ToUpperInvariant();
        if (platform is not ("ANDROID" or "IOS")) { errors["platform"] = ["android_or_ios"]; }
        var version = request?.AppVersion?.Trim();
        if (version is { Length: > 32 }) { errors["appVersion"] = ["max_length_32"]; }
        if (errors.Count > 0)
        {
            return Result.Failure<DeviceDto>(new Error("validation_failed", "One or more fields are invalid.", errors));
        }

        var now = clock.GetUtcNow();
        var language = await db.Set<AppUser>().AsNoTracking().Where(u => u.Id == user.Id).Select(u => u.PreferredLanguage).FirstOrDefaultAsync(ct);
        var device = await db.Set<UserDevice>().FirstOrDefaultAsync(d => d.PushToken == token, ct);
        if (device is null)
        {
            device = new UserDevice { Id = Guid.CreateVersion7(), PushToken = token!, CreatedAt = now };
            db.Set<UserDevice>().Add(device);
        }

        device.UserId = user.Id;
        device.Platform = platform!;
        device.AppVersion = string.IsNullOrEmpty(version) ? null : version;
        device.Language = language;
        device.LastSeenAt = now;
        device.DisabledAt = null;
        await db.SaveChangesAsync(ct);
        return Result.Success(new DeviceDto(device.Id, device.Platform, device.AppVersion, device.LastSeenAt));
    }

    /// <summary>Removes the caller's token (sign-out from the app). Always succeeds, also for a token that is unknown or belongs to someone else.</summary>
    public async Task UnregisterDeviceAsync(CurrentUser user, string token, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        await db.Set<UserDevice>().Where(d => d.PushToken == token && d.UserId == user.Id).ExecuteDeleteAsync(ct);
    }

    // ---------- preferences ----------

    public async Task<NotificationPreferencesDto> PreferencesAsync(CurrentUser user, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var stored = await db.Set<NotificationPreference>().AsNoTracking().Where(p => p.UserId == user.Id && p.Channel == "EMAIL").ToListAsync(ct);
        return new NotificationPreferencesDto(NotificationRules.Categories
            .Select(c => new PreferenceDto(c, "EMAIL", stored.FirstOrDefault(p => p.Category == c)?.Enabled ?? true)).ToList());
    }

    /// <summary>Turns email on or off for the chat and reminder categories. Anything else (a workflow category, another channel) is 400 <c>validation_failed</c> (FR-59).</summary>
    public async Task<Result<NotificationPreferencesDto>> UpdatePreferencesAsync(CurrentUser user, UpdatePreferencesRequest? request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (request?.Items is null)
        {
            return Result.Failure<NotificationPreferencesDto>(NotificationErrors.Invalid("items", "required"));
        }

        var errors = new Dictionary<string, string[]>();
        for (var i = 0; i < request.Items.Count; i++)
        {
            var item = request.Items[i];
            if (item is null || !NotificationRules.Categories.Contains(item.Category?.ToUpperInvariant() ?? string.Empty))
            {
                errors[$"items[{i}].category"] = ["cannot_be_turned_off"];
            }
            else if (!string.Equals(item.Channel, "EMAIL", StringComparison.OrdinalIgnoreCase))
            {
                errors[$"items[{i}].channel"] = ["only_email"];
            }
        }

        if (errors.Count > 0)
        {
            return Result.Failure<NotificationPreferencesDto>(new Error("validation_failed", "One or more fields are invalid.", errors));
        }

        var now = clock.GetUtcNow();
        var existing = await db.Set<NotificationPreference>().Where(p => p.UserId == user.Id).ToListAsync(ct);
        foreach (var item in request.Items)
        {
            var category = item.Category!.ToUpperInvariant();
            var row = existing.FirstOrDefault(p => p.Category == category && p.Channel == "EMAIL");
            if (row is null)
            {
                db.Set<NotificationPreference>().Add(new NotificationPreference { UserId = user.Id, Category = category, Channel = "EMAIL", Enabled = item.Enabled, UpdatedAt = now });
            }
            else
            {
                row.Enabled = item.Enabled;
                row.UpdatedAt = now;
            }
        }

        await db.SaveChangesAsync(ct);
        return Result.Success(await PreferencesAsync(user, ct));
    }
}
