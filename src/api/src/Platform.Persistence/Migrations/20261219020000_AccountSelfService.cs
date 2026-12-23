using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Platform.Persistence.Migrations;

/// <summary>
/// B1 M1 t3: DBA findings M2-2, M2-3 and M2-4 (docs/database/reviews/2026-12-18-m2-migration.md) and the schema the
/// account self-service needs: OTP purpose REAUTH (re-authentication of an OTP-only account before deleting it) and the
/// security event DATA_EXPORTED (PDPL export). M2-5 (role settings) is an ALTER ROLE, which the migrator may not run: it is
/// in DbTool setup and db/00-roles-and-database.sql.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261219020000_AccountSelfService")]
public sealed class AccountSelfService : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            -- M2-3: USAGE (may use the role's privileges) instead of MEMBER. The function is redefined from its own definition.
            DO $do$
            DECLARE d text;
            BEGIN
                d := pg_get_functiondef('app.retention_delete_allowed(timestamptz,text)'::regprocedure);
                IF position('''MEMBER''' in d) = 0 THEN RAISE EXCEPTION 'retention_delete_allowed: unexpected definition'; END IF;
                EXECUTE replace(d, '''MEMBER''', '''USAGE''');
            END $do$;

            -- M2-2: a project is purgeable 30 days after (closed_at + retention), so rows written after the closure
            -- (last rating, late chat, a later admin audit row) are old enough for the row triggers too.
            DO $do$
            DECLARE d text;
            BEGIN
                d := pg_get_functiondef('app.purge_project(uuid)'::regprocedure);
                IF position('v_closed >= now() - v_keep' in d) = 0 THEN RAISE EXCEPTION 'purge_project: unexpected definition'; END IF;
                EXECUTE replace(d, 'v_closed >= now() - v_keep', 'v_closed >= now() - v_keep - interval ''30 days''');
            END $do$;

            -- M2-4: no EXECUTE for PUBLIC on the functions of schema app (now and later); dsr_app and dsr_retention keep theirs.
            ALTER DEFAULT PRIVILEGES FOR ROLE dsr_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
            REVOKE EXECUTE ON ALL FUNCTIONS IN SCHEMA app FROM PUBLIC;
            GRANT EXECUTE ON ALL FUNCTIONS IN SCHEMA app TO dsr_app, dsr_retention;

            -- Account self-service.
            ALTER TABLE app.otp_requests DROP CONSTRAINT ck_otp_requests__purpose;
            ALTER TABLE app.otp_requests ADD CONSTRAINT ck_otp_requests__purpose CHECK (purpose IN ('SIGN_IN','MFA','VERIFY_MOBILE','REAUTH'));
            ALTER TABLE app.security_events DROP CONSTRAINT ck_security_events__event_type;
            ALTER TABLE app.security_events ADD CONSTRAINT ck_security_events__event_type CHECK (event_type IN ('SIGN_IN_SUCCEEDED','SIGN_IN_FAILED','MFA_SUCCEEDED','MFA_FAILED','OTP_REQUESTED','OTP_VERIFIED','OTP_FAILED','OTP_RATE_LIMITED','ACCOUNT_LOCKED','PASSWORD_RESET_REQUESTED','PASSWORD_RESET_COMPLETED','PASSWORD_CHANGED','EMAIL_VERIFIED','INVITATION_ACCEPTED','LOGIN_LINKED','LOGIN_UNLINKED','REFRESH_TOKEN_REUSE','SIGNED_OUT','ACCOUNT_DELETED','EMAIL_VERIFICATION_REQUESTED','EMAIL_VERIFICATION_FAILED','DATA_EXPORTED'));
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            DELETE FROM app.otp_requests WHERE purpose = 'REAUTH';
            ALTER TABLE app.otp_requests DROP CONSTRAINT ck_otp_requests__purpose;
            ALTER TABLE app.otp_requests ADD CONSTRAINT ck_otp_requests__purpose CHECK (purpose IN ('SIGN_IN','MFA','VERIFY_MOBILE'));
            -- security_events is append-only: rows of type DATA_EXPORTED stay, so the old constraint is added NOT VALID.
            ALTER TABLE app.security_events DROP CONSTRAINT ck_security_events__event_type;
            ALTER TABLE app.security_events ADD CONSTRAINT ck_security_events__event_type CHECK (event_type IN ('SIGN_IN_SUCCEEDED','SIGN_IN_FAILED','MFA_SUCCEEDED','MFA_FAILED','OTP_REQUESTED','OTP_VERIFIED','OTP_FAILED','OTP_RATE_LIMITED','ACCOUNT_LOCKED','PASSWORD_RESET_REQUESTED','PASSWORD_RESET_COMPLETED','PASSWORD_CHANGED','EMAIL_VERIFIED','INVITATION_ACCEPTED','LOGIN_LINKED','LOGIN_UNLINKED','REFRESH_TOKEN_REUSE','SIGNED_OUT','ACCOUNT_DELETED','EMAIL_VERIFICATION_REQUESTED','EMAIL_VERIFICATION_FAILED')) NOT VALID;
            DO $do$
            DECLARE d text;
            BEGIN
                d := pg_get_functiondef('app.purge_project(uuid)'::regprocedure);
                EXECUTE replace(d, 'v_closed >= now() - v_keep - interval ''30 days''', 'v_closed >= now() - v_keep');
                d := pg_get_functiondef('app.retention_delete_allowed(timestamptz,text)'::regprocedure);
                EXECUTE replace(d, '''USAGE''', '''MEMBER''');
            END $do$;
            ALTER DEFAULT PRIVILEGES FOR ROLE dsr_owner GRANT EXECUTE ON FUNCTIONS TO PUBLIC;
            GRANT EXECUTE ON ALL FUNCTIONS IN SCHEMA app TO PUBLIC;
            """);
    }
}
