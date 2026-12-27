using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Platform.Modules.Notifications.Application;
using Platform.Persistence;

namespace Platform.IntegrationTests;

/// <summary>
/// B5 M1 (carry-over): the Worker's purge of notifications, outbox messages and device rows per <c>app.retention_policies</c>, run on the
/// <c>Retention</c> login against dsr_dev, with a moved clock. Every row the tests insert carries a marker and is removed afterwards.
/// </summary>
[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public class NotificationRetentionPurgeTests(ApiFactory factory)
{
    private const string Marker = "p8m1-purge";

    private string Cs(string name) => factory.Services.GetRequiredService<IConfiguration>().GetConnectionString(name)
        ?? throw new InvalidOperationException("Connection string " + name + " is not configured");

    [Fact]
    public async Task Purge_removes_expired_notifications_outbox_and_devices_and_keeps_the_rest()
    {
        await using var owner = new NpgsqlConnection(Cs("Migrator"));
        await owner.OpenAsync(CancellationToken.None);
        await Exec(owner, "SET ROLE dsr_owner");
        var userId = (Guid)(await new NpgsqlCommand("SELECT id FROM app.users LIMIT 1", owner).ExecuteScalarAsync())!;
        await CleanAsync(owner);

        try
        {
            // Policy periods: NOTIFICATIONS 12 months, OUTBOX_PROCESSED 30 days, OUTBOX_DEAD 90 days, devices disabled 30 days / unseen 180 days.
            await Exec(owner, $@"
INSERT INTO app.notifications (id, user_id, event_code, template_key, created_at) VALUES
 (gen_random_uuid(), '{userId}', 'N-01', '{Marker}-old', now() - interval '13 months'),
 (gen_random_uuid(), '{userId}', 'N-01', '{Marker}-new', now() - interval '11 months');
INSERT INTO app.outbox_messages (id, event_code, aggregate_type, aggregate_id, payload, correlation_id, occurred_at, status, processed_at) VALUES
 (gen_random_uuid(), 'N-01', 'Test', gen_random_uuid(), '{{}}', '{Marker}', now() - interval '40 days', 'PROCESSED', now() - interval '31 days'),
 (gen_random_uuid(), 'N-01', 'Test', gen_random_uuid(), '{{}}', '{Marker}', now() - interval '40 days', 'PROCESSED', now() - interval '29 days'),
 (gen_random_uuid(), 'N-01', 'Test', gen_random_uuid(), '{{}}', '{Marker}', now() - interval '91 days', 'DEAD', NULL),
 (gen_random_uuid(), 'N-01', 'Test', gen_random_uuid(), '{{}}', '{Marker}', now() - interval '89 days', 'DEAD', NULL),
 (gen_random_uuid(), 'N-01', 'Test', gen_random_uuid(), '{{}}', '{Marker}', now() - interval '200 days', 'PENDING', NULL);
INSERT INTO app.user_devices (id, user_id, platform, push_token, last_seen_at, disabled_at) VALUES
 (gen_random_uuid(), '{userId}', 'ANDROID', '{Marker}-disabled-old', now(), now() - interval '31 days'),
 (gen_random_uuid(), '{userId}', 'ANDROID', '{Marker}-disabled-new', now(), now() - interval '29 days'),
 (gen_random_uuid(), '{userId}', 'IOS',     '{Marker}-unseen-old',   now() - interval '181 days', NULL),
 (gen_random_uuid(), '{userId}', 'IOS',     '{Marker}-unseen-new',   now() - interval '179 days', NULL)");

            var assemblies = factory.Services.GetRequiredService<ModelAssemblies>();
            await using var db = NotificationRetentionPurger.CreateRetentionContext(Cs("Retention"), assemblies);
            var result = await new NotificationRetentionPurger(db, TimeProvider.System).PurgeAsync(CancellationToken.None);

            Assert.True(result.Notifications >= 1);
            Assert.True(result.OutboxProcessed >= 1);
            Assert.True(result.OutboxDead >= 1);
            Assert.True(result.DevicesDisabled >= 1);
            Assert.True(result.DevicesUnseen >= 1);

            Assert.Equal(new[] { Marker + "-new" }, await Strings(owner, $"SELECT template_key FROM app.notifications WHERE template_key LIKE '{Marker}%'"));
            Assert.Equal(new[] { "DEAD", "PENDING", "PROCESSED" }, await Strings(owner, $"SELECT status FROM app.outbox_messages WHERE correlation_id = '{Marker}' ORDER BY status"));
            Assert.Equal(new[] { Marker + "-disabled-new", Marker + "-unseen-new" },
                await Strings(owner, $"SELECT push_token FROM app.user_devices WHERE push_token LIKE '{Marker}%' ORDER BY push_token"));
        }
        finally
        {
            await CleanAsync(owner);
        }
    }

    [Fact]
    public async Task A_clock_moved_back_keeps_what_the_real_clock_expires()
    {
        await using var owner = new NpgsqlConnection(Cs("Migrator"));
        await owner.OpenAsync(CancellationToken.None);
        await Exec(owner, "SET ROLE dsr_owner");
        var userId = (Guid)(await new NpgsqlCommand("SELECT id FROM app.users LIMIT 1", owner).ExecuteScalarAsync())!;
        await CleanAsync(owner);
        try
        {
            await Exec(owner, $"INSERT INTO app.notifications (id, user_id, event_code, template_key, created_at) VALUES (gen_random_uuid(), '{userId}', 'N-01', '{Marker}-fresh', now() - interval '13 months')");
            var assemblies = factory.Services.GetRequiredService<ModelAssemblies>();
            await using var db = NotificationRetentionPurger.CreateRetentionContext(Cs("Retention"), assemblies);

            // A clock one year back puts the cutoff two years back: the 13-month-old row stays; the real clock removes it.
            await new NotificationRetentionPurger(db, new Microsoft.Extensions.Time.Testing.FakeTimeProvider(DateTimeOffset.UtcNow.AddYears(-1))).PurgeAsync(CancellationToken.None);
            Assert.Single(await Strings(owner, $"SELECT template_key FROM app.notifications WHERE template_key = '{Marker}-fresh'"));

            await new NotificationRetentionPurger(db, TimeProvider.System).PurgeAsync(CancellationToken.None);
            Assert.Empty(await Strings(owner, $"SELECT template_key FROM app.notifications WHERE template_key = '{Marker}-fresh'"));
        }
        finally
        {
            await CleanAsync(owner);
        }
    }

    private static Task CleanAsync(NpgsqlConnection c) => Exec(c,
        $"DELETE FROM app.notifications WHERE template_key LIKE '{Marker}%'; DELETE FROM app.outbox_messages WHERE correlation_id = '{Marker}'; DELETE FROM app.user_devices WHERE push_token LIKE '{Marker}%'");

    private static async Task Exec(NpgsqlConnection c, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, c);
        await cmd.ExecuteNonQueryAsync(CancellationToken.None);
    }

    private static async Task<string[]> Strings(NpgsqlConnection c, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, c);
        await using var r = await cmd.ExecuteReaderAsync(CancellationToken.None);
        var list = new List<string>();
        while (await r.ReadAsync(CancellationToken.None)) { list.Add(r.GetString(0)); }
        return [.. list];
    }
}
