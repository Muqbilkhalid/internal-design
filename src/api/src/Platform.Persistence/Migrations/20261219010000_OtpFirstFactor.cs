using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Platform.Persistence.Migrations;

/// <summary>
/// B1 M1 t2: the admin second factor remembers which first factor was passed and the client type, so the tokens
/// issued after the code carry <c>amr = [first factor, mfa]</c> and the web refresh cookie is shaped like the first step.
/// Two nullable columns on <c>app.otp_requests</c>; no new table, so no new grant is needed.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261219010000_OtpFirstFactor")]
public sealed class OtpFirstFactor : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            ALTER TABLE app.otp_requests
                ADD COLUMN first_factor text,
                ADD COLUMN client_type text,
                ADD CONSTRAINT ck_otp_requests__first_factor CHECK (first_factor IS NULL OR first_factor IN ('pwd','otp','google','apple')),
                ADD CONSTRAINT ck_otp_requests__client_type CHECK (client_type IS NULL OR client_type IN ('WEB','MOBILE'));
            CREATE INDEX ix_otp_requests__user_purpose_created ON app.otp_requests (user_id, purpose, created_at DESC) WHERE user_id IS NOT NULL;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            DROP INDEX app.ix_otp_requests__user_purpose_created;
            ALTER TABLE app.otp_requests
                DROP CONSTRAINT ck_otp_requests__client_type,
                DROP CONSTRAINT ck_otp_requests__first_factor,
                DROP COLUMN client_type,
                DROP COLUMN first_factor;
            """);
    }
}
