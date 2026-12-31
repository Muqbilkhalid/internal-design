using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Platform.Modules.Notifications.Settings;
using Platform.SharedKernel;

namespace Platform.IntegrationTests;

/// <summary>Shared helpers for tests that need a known <c>platform_settings</c> row (p11 M1 t1).</summary>
internal static class PlatformSettingsDb
{
    public static async Task<NpgsqlConnection> OpenMigratorAsync(ApiFactory factory)
    {
        var configuration = factory.Services.GetRequiredService<IConfiguration>();
        var connection = new NpgsqlConnection(configuration.GetConnectionString("Migrator") ?? throw new InvalidOperationException("Migrator connection string missing"));
        await connection.OpenAsync(CancellationToken.None);
        return connection;
    }

    public static async Task ExecAsync(ApiFactory factory, string sql)
    {
        await using var c = await OpenMigratorAsync(factory);
        await using var cmd = new NpgsqlCommand(sql, c);
        await cmd.ExecuteNonQueryAsync(CancellationToken.None);
    }

    /// <summary>
    /// Makes the row hold exactly the given column assignments (on top of the defaults from the configuration) and resets it again on dispose,
    /// so the next test seeds from its own configuration. The host's cache is dropped both times; a derived host created afterwards loads fresh.
    /// </summary>
    public static async Task<IAsyncDisposable> SetAsync(ApiFactory factory, string setClause)
    {
        await ResetAsync(factory);
        _ = await factory.Services.GetRequiredService<ISmsSettings>().GetAsync(CancellationToken.None);   // creates the row
        await ExecAsync(factory, "update app.platform_settings set " + setClause);
        factory.Services.GetRequiredService<ISettingsCache>().Invalidate();
        return new Restore(factory);
    }

    private sealed class Restore(ApiFactory factory) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await ResetAsync(factory);
    }

    /// <summary>Deletes the row: the next read creates it again from the configuration. Also drops the factory's cache.</summary>
    public static async Task ResetAsync(ApiFactory factory)
    {
        await ExecAsync(factory, "delete from app.platform_settings");
        factory.Services.GetRequiredService<ISettingsCache>().Invalidate();
    }
}

[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public sealed class PlatformSettingsTests(ApiFactory factory)
{
    private const string StagingSender = "auth-mseg";
    private const string PinText = "Pin Code is: {code}";

    private static IConfiguration StagingLike() => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["Senders:Sms:Provider"] = "Msegat",
        ["Senders:Sms:Msegat:Sender"] = StagingSender,
        ["Sms:OtpCodeLength"] = "4",
        ["Sms:Templates:Otp:AR"] = PinText,
        ["Sms:Templates:Otp:EN"] = PinText,
    }).Build();

    private DbPlatformSettings New(IConfiguration configuration, TimeProvider? clock = null)
        => new(factory.Services.GetRequiredService<IServiceScopeFactory>(), configuration, NullLogger<DbPlatformSettings>.Instance, clock);

    private async Task<T> ScalarAsync<T>(string sql)
    {
        await using var c = await PlatformSettingsDb.OpenMigratorAsync(factory);
        await using var cmd = new NpgsqlCommand(sql, c);
        return (T)(await cmd.ExecuteScalarAsync(CancellationToken.None))!;
    }

    private sealed class ManualClock(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }

    [Fact]
    public async Task First_read_seeds_the_row_from_a_staging_like_configuration()
    {
        await PlatformSettingsDb.ResetAsync(factory);
        try
        {
            var settings = New(StagingLike());
            var sms = await ((ISmsSettings)settings).GetAsync(CancellationToken.None);
            Assert.Equal("Msegat", sms.Provider);
            Assert.Equal(StagingSender, sms.SenderName);
            Assert.Equal(4, sms.OtpCodeLength);
            Assert.Equal(PinText, sms.OtpTemplateAr);
            Assert.Equal(PinText, sms.OtpTemplateEn);
            Assert.Equal(3, sms.OtpMaxAttempts);

            var security = await ((ISecuritySettings)settings).GetAsync(CancellationToken.None);
            Assert.Equal(new SecuritySettingsSnapshot(3, 3, 1440, "support@masar-tech.io"), security);
            Assert.Equal(1L, await ScalarAsync<long>("select count(*) from app.platform_settings"));
        }
        finally
        {
            await PlatformSettingsDb.ResetAsync(factory);
        }
    }

    [Fact]
    public async Task Default_development_configuration_seeds_six_digits_and_the_default_texts()
    {
        await PlatformSettingsDb.ResetAsync(factory);
        try
        {
            var sms = await factory.Services.GetRequiredService<ISmsSettings>().GetAsync(CancellationToken.None);
            Assert.Equal(6, sms.OtpCodeLength);
            Assert.Equal(SmsTemplates.DefaultOtpEn, sms.OtpTemplateEn);
            Assert.Equal("Dev", sms.Provider);
        }
        finally
        {
            await PlatformSettingsDb.ResetAsync(factory);
        }
    }

    [Fact]
    public async Task The_database_wins_over_a_later_configuration()
    {
        await PlatformSettingsDb.ResetAsync(factory);
        try
        {
            _ = await ((ISmsSettings)New(StagingLike())).GetAsync(CancellationToken.None);   // seeds length 4
            var other = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Sms:OtpCodeLength"] = "8" }).Build();
            var sms = await ((ISmsSettings)New(other)).GetAsync(CancellationToken.None);
            Assert.Equal(4, sms.OtpCodeLength);
        }
        finally
        {
            await PlatformSettingsDb.ResetAsync(factory);
        }
    }

    [Fact]
    public async Task A_change_is_seen_after_Invalidate_or_after_the_cache_expires()
    {
        await PlatformSettingsDb.ResetAsync(factory);
        try
        {
            var clock = new ManualClock(DateTimeOffset.UtcNow);
            var settings = New(StagingLike(), clock);
            var sms = (ISmsSettings)settings;
            Assert.Equal(4, (await sms.GetAsync(CancellationToken.None)).OtpCodeLength);

            await PlatformSettingsDb.ExecAsync(factory, "update app.platform_settings set otp_code_length = 7, lock_minutes = 60");
            Assert.Equal(4, (await sms.GetAsync(CancellationToken.None)).OtpCodeLength);   // cached

            settings.Invalidate();
            Assert.Equal(7, (await sms.GetAsync(CancellationToken.None)).OtpCodeLength);
            Assert.Equal(60, (await ((ISecuritySettings)settings).GetAsync(CancellationToken.None)).LockMinutes);

            await PlatformSettingsDb.ExecAsync(factory, "update app.platform_settings set otp_code_length = 5");
            Assert.Equal(7, (await sms.GetAsync(CancellationToken.None)).OtpCodeLength);   // still cached
            clock.Advance(DbPlatformSettings.CacheLifetime + TimeSpan.FromSeconds(1));
            Assert.Equal(5, (await sms.GetAsync(CancellationToken.None)).OtpCodeLength);   // expired
        }
        finally
        {
            await PlatformSettingsDb.ResetAsync(factory);
        }
    }

    [Theory]
    [InlineData("otp_code_length = 3")]
    [InlineData("otp_code_length = 9")]
    [InlineData("wrong_tries_per_code = 0")]
    [InlineData("wrong_tries_per_code = 11")]
    [InlineData("failed_codes_before_lock = 0")]
    [InlineData("failed_codes_before_lock = 11")]
    [InlineData("lock_minutes = 0")]
    [InlineData("lock_minutes = 43201")]
    [InlineData("otp_template_en = 'no placeholder'")]
    [InlineData("otp_template_ar = 'no placeholder'")]
    [InlineData("sms_provider = 'Twilio'")]
    [InlineData("support_email = 'not-an-email'")]
    [InlineData("sms_sender_name = 'a-sender-name-that-is-far-too-long-to-accept'")]
    [InlineData("id = 2")]
    public async Task The_table_refuses_bad_values(string set)
    {
        await PlatformSettingsDb.ResetAsync(factory);
        _ = await factory.Services.GetRequiredService<ISmsSettings>().GetAsync(CancellationToken.None);   // make sure the row exists
        try
        {
            await using var c = await PlatformSettingsDb.OpenMigratorAsync(factory);
            await using var tx = await c.BeginTransactionAsync(CancellationToken.None);
            await using var cmd = new NpgsqlCommand($"update app.platform_settings set {set}", c, tx);
            var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync(CancellationToken.None));
            Assert.Equal("23514", ex.SqlState);
        }
        finally
        {
            await PlatformSettingsDb.ResetAsync(factory);
        }
    }

    [Fact]
    public async Task A_second_row_is_refused_and_the_app_role_cannot_delete_the_row()
    {
        await PlatformSettingsDb.ResetAsync(factory);
        _ = await factory.Services.GetRequiredService<ISmsSettings>().GetAsync(CancellationToken.None);
        try
        {
            await using (var c = await PlatformSettingsDb.OpenMigratorAsync(factory))
            {
                await using var cmd = new NpgsqlCommand("insert into app.platform_settings (id, otp_template_ar, otp_template_en) values (2, 'a {code}', 'b {code}')", c);
                var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync(CancellationToken.None));
                Assert.True(ex.SqlState is "23514" or "23505");
            }

            var configuration = factory.Services.GetRequiredService<IConfiguration>();
            await using var app = new NpgsqlConnection(configuration.GetConnectionString("Default"));
            await app.OpenAsync(CancellationToken.None);
            await using var del = new NpgsqlCommand("delete from app.platform_settings", app);
            var denied = await Assert.ThrowsAsync<PostgresException>(() => del.ExecuteNonQueryAsync(CancellationToken.None));
            Assert.Equal("42501", denied.SqlState);
            await using var upd = new NpgsqlCommand("update app.platform_settings set lock_minutes = lock_minutes", app);
            Assert.Equal(1, await upd.ExecuteNonQueryAsync(CancellationToken.None));
        }
        finally
        {
            await PlatformSettingsDb.ResetAsync(factory);
        }
    }

    [Fact]
    public async Task Users_have_the_lock_columns_with_safe_defaults()
    {
        Assert.Equal(4L, await ScalarAsync<long>(
            "select count(*) from information_schema.columns where table_schema = 'app' and table_name = 'users' and column_name in ('consecutive_failed_codes','locked_until','lock_reason','locked_at')"));
        Assert.Equal("0", await ScalarAsync<string>(
            "select column_default from information_schema.columns where table_schema = 'app' and table_name = 'users' and column_name = 'consecutive_failed_codes'"));
        Assert.Equal(0L, await ScalarAsync<long>("select count(*) from app.users where locked_until is not null or consecutive_failed_codes <> 0"));
    }

    // P11-DB-7: a reason only with a lock, and the lock never ends before it starts.
    [Theory]
    [InlineData("lock_reason = 'too_many_wrong_codes'")]
    [InlineData("locked_until = now(), locked_at = now() + interval '1 hour', lock_reason = 'too_many_wrong_codes'")]
    [InlineData("locked_until = now() + interval '1 day', locked_at = now()")]
    public async Task The_users_table_refuses_an_inconsistent_lock(string set)
    {
        await using var c = await PlatformSettingsDb.OpenMigratorAsync(factory);
        await using var tx = await c.BeginTransactionAsync(CancellationToken.None);
        await using var cmd = new NpgsqlCommand($"update app.users set {set} where id = (select id from app.users order by id limit 1)", c, tx);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync(CancellationToken.None));
        Assert.Equal("23514", ex.SqlState);
    }

    // P11-DB-6: the retention role has no use for the settings row.
    [Fact]
    public async Task The_retention_role_cannot_read_the_settings()
    {
        Assert.False(await ScalarAsync<bool>("select has_table_privilege('dsr_retention', 'app.platform_settings', 'SELECT')"));
    }
}
