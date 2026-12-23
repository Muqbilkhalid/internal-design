using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Platform.Persistence.Migrations;

/// <summary>
/// B4 M2 (p7): P6M2-5 answered questions are frozen (trigger like <c>tg_ratings_immutable</c>) and P6M2-6 a maintained rating summary per
/// freelancer (<c>freelancer_rating_summary</c>, kept by a trigger on <c>ratings</c>) that <c>v_freelancer_overview</c> reads instead of
/// aggregating all ratings on every query. The Q6 search fix needs no schema change (the trigram indexes of B2IndexesAndGuards are used).
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261223010000_B4SearchAndGuards")]
public sealed class B4SearchAndGuards : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            -- P6M2-5: a question never changes; an answered or closed request is final
            CREATE FUNCTION app.tg_info_requests_guard() RETURNS trigger LANGUAGE plpgsql AS $fn$
            BEGIN
              IF (NEW.id, NEW.project_service_id, NEW.asked_by, NEW.asked_at, NEW.question)
                 IS DISTINCT FROM (OLD.id, OLD.project_service_id, OLD.asked_by, OLD.asked_at, OLD.question) THEN
                RAISE EXCEPTION 'app.service_info_requests: the question is frozen' USING ERRCODE = '42501';
              END IF;
              IF OLD.status IN ('ANSWERED', 'CLOSED')
                 AND (NEW.status, NEW.answer, NEW.answered_by, NEW.answered_at) IS DISTINCT FROM (OLD.status, OLD.answer, OLD.answered_by, OLD.answered_at) THEN
                RAISE EXCEPTION 'app.service_info_requests: an answered or closed question is read-only' USING ERRCODE = '42501';
              END IF;
              RETURN NEW;
            END $fn$;
            CREATE TRIGGER trg_service_info_requests_guard BEFORE UPDATE ON app.service_info_requests
              FOR EACH ROW EXECUTE FUNCTION app.tg_info_requests_guard();

            -- P6M2-6: maintained rating summary (ratings are append-only, so sum and count are enough; delete = retention purge)
            CREATE TABLE app.freelancer_rating_summary (
                freelancer_id uuid NOT NULL,
                ratings_count integer NOT NULL,
                stars_sum integer NOT NULL,
                avg_rating numeric GENERATED ALWAYS AS (round(stars_sum::numeric / ratings_count, 2)) STORED,
                CONSTRAINT pk_freelancer_rating_summary PRIMARY KEY (freelancer_id),
                CONSTRAINT fk_freelancer_rating_summary__user FOREIGN KEY (freelancer_id) REFERENCES app.users (id),
                CONSTRAINT ck_freelancer_rating_summary__count CHECK (ratings_count > 0 AND stars_sum >= ratings_count AND stars_sum <= ratings_count * 5)
            );
            CREATE INDEX ix_freelancer_rating_summary__avg ON app.freelancer_rating_summary (avg_rating DESC, freelancer_id);
            INSERT INTO app.freelancer_rating_summary (freelancer_id, ratings_count, stars_sum)
              SELECT freelancer_id, count(*), sum(stars) FROM app.ratings GROUP BY freelancer_id;

            CREATE FUNCTION app.tg_ratings_summary() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = app, pg_temp AS $fn$
            BEGIN
              IF TG_OP = 'INSERT' THEN
                INSERT INTO app.freelancer_rating_summary (freelancer_id, ratings_count, stars_sum) VALUES (NEW.freelancer_id, 1, NEW.stars)
                ON CONFLICT (freelancer_id) DO UPDATE SET ratings_count = freelancer_rating_summary.ratings_count + 1,
                                                          stars_sum = freelancer_rating_summary.stars_sum + EXCLUDED.stars_sum;
              ELSE
                UPDATE app.freelancer_rating_summary SET ratings_count = ratings_count - 1, stars_sum = stars_sum - OLD.stars
                 WHERE freelancer_id = OLD.freelancer_id AND ratings_count > 1;
                IF NOT FOUND THEN
                  DELETE FROM app.freelancer_rating_summary WHERE freelancer_id = OLD.freelancer_id;
                END IF;
              END IF;
              RETURN NULL;
            END $fn$;
            CREATE TRIGGER trg_ratings_summary AFTER INSERT OR DELETE ON app.ratings
              FOR EACH ROW EXECUTE FUNCTION app.tg_ratings_summary();

            CREATE OR REPLACE VIEW app.v_freelancer_overview AS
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
            LEFT JOIN app.freelancer_rating_summary r ON r.freelancer_id = p.user_id;

            GRANT SELECT ON app.freelancer_rating_summary TO dsr_app, dsr_retention;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            CREATE OR REPLACE VIEW app.v_freelancer_overview AS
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
            DROP TRIGGER trg_ratings_summary ON app.ratings;
            DROP FUNCTION app.tg_ratings_summary();
            DROP TABLE app.freelancer_rating_summary;
            DROP TRIGGER trg_service_info_requests_guard ON app.service_info_requests;
            DROP FUNCTION app.tg_info_requests_guard();
            """);
    }
}
