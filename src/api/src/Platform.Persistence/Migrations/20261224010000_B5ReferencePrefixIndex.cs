using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Platform.Persistence.Migrations;

/// <summary>
/// B5 M1 (DBA p5 M2 follow-up on P5M2-4): a reference typed from its start ("PRJ-2026-0001") is searched as a prefix, which a
/// <c>varchar_pattern_ops</c> index serves with a range scan (the trigram GIN indexes keep serving the "contains" search for digits and
/// fragments). <c>projects.reference</c> already has one (<c>uq_projects__reference</c>); the services column only had a plain unique index,
/// which does not serve <c>LIKE 'x%'</c> under the ICU database collation.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261224010000_B5ReferencePrefixIndex")]
public sealed class B5ReferencePrefixIndex : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("CREATE INDEX ix_project_services__reference_prefix ON app.project_services (reference varchar_pattern_ops);");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("DROP INDEX app.ix_project_services__reference_prefix;");
    }
}
