using Microsoft.EntityFrameworkCore;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Notifications.Settings;

/// <summary>
/// CR-5 (p13): records in the audit log, with the system as actor, every change of the server setting
/// <c>Sms:AllowFreeTestSenderInProduction</c>. Run once at API start. No table of its own: the latest audit row of the two actions below is the
/// last recorded value. First ever start with the setting off writes nothing. Two instances starting together may both write (accepted).
/// </summary>
public static class TestSenderOverrideAudit
{
    public const string ActionOn = "SMS_TEST_SENDER_OVERRIDE_ON";
    public const string ActionOff = "SMS_TEST_SENDER_OVERRIDE_OFF";

    /// <summary>Returns the action written, or null when nothing changed.</summary>
    public static async Task<string?> RecordIfChangedAsync(AppDbContext db, bool current, TimeProvider clock, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(clock);
        var last = (await db.Database
            .SqlQuery<string>($"SELECT action AS \"Value\" FROM app.audit_log WHERE entity_type = 'PLATFORM_SETTINGS' AND action IN ('SMS_TEST_SENDER_OVERRIDE_ON', 'SMS_TEST_SENDER_OVERRIDE_OFF') ORDER BY seq DESC LIMIT 1")
            .ToListAsync(ct)).FirstOrDefault();
        var previous = last == ActionOn;
        if (previous == current)
        {
            return null;   // same as the last recorded value (or no entry and off)
        }

        var action = current ? ActionOn : ActionOff;
        var id = Guid.CreateVersion7();
        var now = clock.GetUtcNow();
        var json = $"{{\"testSenderOverride\":{(current ? "true" : "false")}}}";
        var before = $"{{\"testSenderOverride\":{(previous ? "true" : "false")}}}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO app.audit_log (id, occurred_at, actor_type, action, entity_type, entity_id, old_values, new_values) VALUES ({id}, {now}, 'SYSTEM', {action}, 'PLATFORM_SETTINGS', {SmsSettingsAdminService.AuditEntityId}, {before}::jsonb, {json}::jsonb)",
            ct);
        return action;
    }
}
