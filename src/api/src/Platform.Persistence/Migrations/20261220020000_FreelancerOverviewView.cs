using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Platform.Persistence.Migrations;

/// <summary>
/// B1 M2 t2: the read-only view <c>v_freelancer_overview</c> (ERD section 2.2, FR-17): per freelancer the open workload
/// (AWAITING_CLIENT_APPROVAL / ACTIVE assignments), pending offers (OFFERED) and the rating average and count.
/// Admin only; the API never exposes it to freelancers or clients (OQ-5).
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261220020000_FreelancerOverviewView")]
public sealed class FreelancerOverviewView : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            CREATE VIEW app.v_freelancer_overview AS
            SELECT p.user_id AS freelancer_id,
                   COALESCE(a.open_workload, 0)::int AS open_workload,
                   COALESCE(a.pending_offers, 0)::int AS pending_offers,
                   r.avg_rating,
                   COALESCE(r.ratings_count, 0)::int AS ratings_count
            FROM app.freelancer_profiles p
            LEFT JOIN (
                SELECT freelancer_id,
                       count(*) FILTER (WHERE state IN ('AWAITING_CLIENT_APPROVAL', 'ACTIVE')) AS open_workload,
                       count(*) FILTER (WHERE state = 'OFFERED') AS pending_offers
                FROM app.service_assignments
                WHERE state IN ('OFFERED', 'AWAITING_CLIENT_APPROVAL', 'ACTIVE')
                GROUP BY freelancer_id) a ON a.freelancer_id = p.user_id
            LEFT JOIN (
                SELECT freelancer_id, round(avg(stars), 2) AS avg_rating, count(*) AS ratings_count
                FROM app.ratings
                GROUP BY freelancer_id) r ON r.freelancer_id = p.user_id;
            GRANT SELECT ON app.v_freelancer_overview TO dsr_app, dsr_retention;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("DROP VIEW app.v_freelancer_overview;");
    }
}
