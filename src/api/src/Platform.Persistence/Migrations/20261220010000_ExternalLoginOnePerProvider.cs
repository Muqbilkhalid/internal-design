using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Platform.Persistence.Migrations;

/// <summary>
/// B1 M2 t1: P3M1-4, client decision 2026-12-20: one linked login per provider per user. The service already refuses a
/// second Google/Apple account (409 provider_already_linked); this unique index makes the database enforce it too.
/// It replaces the plain index ix_external_logins__user_id (the unique index serves the same user_id lookups).
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261220010000_ExternalLoginOnePerProvider")]
public sealed class ExternalLoginOnePerProvider : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            CREATE UNIQUE INDEX uq_external_logins__user_provider ON app.external_logins (user_id, login_provider);
            DROP INDEX app.ix_external_logins__user_id;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            CREATE INDEX ix_external_logins__user_id ON app.external_logins (user_id);
            DROP INDEX app.uq_external_logins__user_provider;
            """);
    }
}
