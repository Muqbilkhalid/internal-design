using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Platform.Persistence.Migrations;

/// <summary>
/// B1 M1 t1: two security-event types for the email verification flow and the MARKETING consent document
/// (the opt-in checkbox of the sign-up form; stored as an insert-only consent row, only when ticked).
/// Constraint changes only: no new table, so no new grant is needed.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261219000000_AuthFoundation")]
public sealed class AuthFoundation : Migration
{
    private const string EventTypesBefore =
        "'SIGN_IN_SUCCEEDED','SIGN_IN_FAILED','MFA_SUCCEEDED','MFA_FAILED','OTP_REQUESTED','OTP_VERIFIED','OTP_FAILED','OTP_RATE_LIMITED','ACCOUNT_LOCKED','PASSWORD_RESET_REQUESTED','PASSWORD_RESET_COMPLETED','PASSWORD_CHANGED','EMAIL_VERIFIED','INVITATION_ACCEPTED','LOGIN_LINKED','LOGIN_UNLINKED','REFRESH_TOKEN_REUSE','SIGNED_OUT','ACCOUNT_DELETED'";

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql($"""
            ALTER TABLE app.security_events DROP CONSTRAINT ck_security_events__event_type;
            ALTER TABLE app.security_events ADD CONSTRAINT ck_security_events__event_type
                CHECK (event_type IN ({EventTypesBefore},'EMAIL_VERIFICATION_REQUESTED','EMAIL_VERIFICATION_FAILED'));
            ALTER TABLE app.consents DROP CONSTRAINT ck_consents__document_type;
            ALTER TABLE app.consents ADD CONSTRAINT ck_consents__document_type
                CHECK (document_type IN ('TERMS','PRIVACY','MARKETING'));
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql($"""
            DELETE FROM app.consents WHERE document_type = 'MARKETING';
            ALTER TABLE app.consents DROP CONSTRAINT ck_consents__document_type;
            ALTER TABLE app.consents ADD CONSTRAINT ck_consents__document_type CHECK (document_type IN ('TERMS','PRIVACY'));
            ALTER TABLE app.security_events DROP CONSTRAINT ck_security_events__event_type;
            ALTER TABLE app.security_events ADD CONSTRAINT ck_security_events__event_type CHECK (event_type IN ({EventTypesBefore}));
            """);
    }
}
