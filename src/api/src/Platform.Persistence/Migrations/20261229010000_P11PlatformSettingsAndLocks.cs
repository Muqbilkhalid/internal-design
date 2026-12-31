using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Platform.Persistence.Migrations;

/// <summary>
/// p11 M1 t1 (CR-2, CR-3): <c>platform_settings</c> (one row: SMS sender/texts/code length, wrong tries per code, failed codes before a
/// lock, lock duration, support email; no credentials) and the per-user code-lock columns on <c>users</c>. The settings row is created on the
/// first read from the configuration (so staging keeps its values), not here. Grants: dsr_app SELECT/INSERT/UPDATE on the settings, never DELETE
/// (default privileges give SELECT only: DBA rule from p8 M2). The <c>users</c> table already has UPDATE for dsr_app.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261229010000_P11PlatformSettingsAndLocks")]
public sealed class P11PlatformSettingsAndLocks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            CREATE TABLE app.platform_settings (
                id smallint NOT NULL DEFAULT 1,
                sms_provider text NOT NULL DEFAULT 'Dev',
                sms_sender_name text NOT NULL DEFAULT '',
                otp_template_ar text NOT NULL,
                otp_template_en text NOT NULL,
                otp_code_length integer NOT NULL DEFAULT 6,
                wrong_tries_per_code integer NOT NULL DEFAULT 3,
                failed_codes_before_lock integer NOT NULL DEFAULT 3,
                lock_minutes integer NOT NULL DEFAULT 1440,
                support_email text NOT NULL DEFAULT 'support@masar-tech.io',
                updated_at timestamptz NOT NULL DEFAULT now(),
                updated_by uuid NULL,
                CONSTRAINT pk_platform_settings PRIMARY KEY (id),
                CONSTRAINT fk_platform_settings__updated_by FOREIGN KEY (updated_by) REFERENCES app.users (id),
                CONSTRAINT ck_platform_settings__single_row CHECK (id = 1),
                CONSTRAINT ck_platform_settings__provider CHECK (sms_provider IN ('Msegat', 'Dev')),
                CONSTRAINT ck_platform_settings__sender CHECK (char_length(sms_sender_name) <= 30),
                CONSTRAINT ck_platform_settings__template_ar CHECK (char_length(otp_template_ar) <= 500 AND position('{code}' in otp_template_ar) > 0),
                CONSTRAINT ck_platform_settings__template_en CHECK (char_length(otp_template_en) <= 500 AND position('{code}' in otp_template_en) > 0),
                CONSTRAINT ck_platform_settings__code_length CHECK (otp_code_length BETWEEN 4 AND 8),
                CONSTRAINT ck_platform_settings__wrong_tries CHECK (wrong_tries_per_code BETWEEN 1 AND 10),
                CONSTRAINT ck_platform_settings__failed_codes CHECK (failed_codes_before_lock BETWEEN 1 AND 10),
                CONSTRAINT ck_platform_settings__lock_minutes CHECK (lock_minutes BETWEEN 1 AND 43200),
                CONSTRAINT ck_platform_settings__support_email CHECK (char_length(support_email) <= 254 AND position('@' in support_email) > 1)
            );
            -- Explicit REVOKE: on a brand-new database the initial default privileges still give dsr_app DELETE
            -- (the p8 M2 tightening lives in fix-grants-p8m2.sql, not in a migration). p11 t5 drill finding P11-DB-1.
            REVOKE ALL ON app.platform_settings FROM dsr_app, dsr_retention;
            GRANT SELECT, INSERT, UPDATE ON app.platform_settings TO dsr_app;
            GRANT SELECT ON app.platform_settings TO dsr_retention;

            ALTER TABLE app.users
                ADD COLUMN consecutive_failed_codes integer NOT NULL DEFAULT 0,
                ADD COLUMN locked_until timestamptz NULL,
                ADD COLUMN lock_reason text NULL,
                ADD COLUMN locked_at timestamptz NULL,
                ADD CONSTRAINT ck_users__failed_codes CHECK (consecutive_failed_codes >= 0),
                ADD CONSTRAINT ck_users__lock_reason CHECK (lock_reason IS NULL OR char_length(lock_reason) <= 100),
                ADD CONSTRAINT ck_users__lock_together CHECK ((locked_until IS NULL) = (locked_at IS NULL));
            CREATE INDEX ix_users__locked_until ON app.users (locked_until) WHERE locked_until IS NOT NULL;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            DROP INDEX app.ix_users__locked_until;
            ALTER TABLE app.users
                DROP CONSTRAINT ck_users__lock_together,
                DROP CONSTRAINT ck_users__lock_reason,
                DROP CONSTRAINT ck_users__failed_codes,
                DROP COLUMN locked_at,
                DROP COLUMN lock_reason,
                DROP COLUMN locked_until,
                DROP COLUMN consecutive_failed_codes;
            DROP TABLE app.platform_settings;
            """);
    }
}
