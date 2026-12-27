# 03 – Monitoring and alerts plan

Cloud-agnostic: use the provider's monitoring or any tool that can scrape HTTP checks, read container logs and metrics
(Prometheus/Grafana, the provider's native service, or a hosted uptime tool with a Saudi/PDPL-acceptable setup).
Logs may contain personal data: keep them in the Saudi region, 30 days online, no query strings of `/hubs` and `/files/*/content` (SEC-06, SEC-14).
Thresholds are **proposals**; tune them after the first two weeks of real traffic.

## 1. Health endpoints

| Target | Check | Interval | Healthy |
|---|---|---|---|
| Public site | `GET https://<domain>/` and `/healthz` (nginx) | 1 min, from outside | 200, and `ok` for `/healthz` |
| API liveness | `GET /health/live` | 30 s | 200 (process only, no dependencies) |
| API readiness | `GET /health/ready` | 30 s (also the container and load-balancer probe) | 200 (database answers) |
| API through the web proxy | `GET https://<domain>/api/health/ready` only if proxied; otherwise skip | 1 min | 200 |
| SignalR | external synthetic: negotiate `/hubs/realtime/negotiate` with a test user, daily | 1 day | 200 (manual or scripted; needs a test user kept after `qa-*` cleanup) |
| TLS | certificate expiry on the domain | 6 h | more than 21 days left |
| Worker | no port: **log line check** (§2) | 5 min | see below |
| Redis, ClamAV | container healthy; clamd `PING` | 1 min | PONG |
| Database | managed-service status, connectivity from the API (covered by `/health/ready`) | 1 min | up |

## 2. Logs

- Container stdout/stderr → the provider's log service (Serilog `Console`). Keep: 30 days; errors 90 days if the plan allows.
- Search keys: `traceId` (also in every Problem Details body, so a user report can be traced), status code, route template. Never log request bodies, tokens or passwords.
- **Worker silence:** the Worker logs `Application started` once, then `Idempotency purge removed N expired rows` and
  `Notification retention purge removed N rows (...)` on its schedule. Alert when **no** `purge removed` line was seen for 26 hours
  (confirm the schedule interval in `IdempotencyPurgeWorker`/`NotificationRetentionWorker` when setting the rule) or when the container restarted more than 3 times in 15 minutes
  (the guard exits on bad configuration).
- Alert on any log line with level `Critical`, and on the text `Production configuration is not valid`.
- `Rate limited` (429) responses are visible in access logs by status; see the metric rules.

## 3. Metrics to collect

| Metric | Source |
|---|---|
| HTTP requests by status class and route; p50/p95/p99 duration | load balancer or reverse proxy access log, or OpenTelemetry later (not built; log-based for go-live) |
| 429 count, split `rate_limited` | access log / Problem Details `code` |
| Container CPU, memory, restarts | provider/Docker metrics |
| PostgreSQL: connections (`pg_stat_activity` count vs `max_connections`), CPU, memory, storage used, replication/backup status, slow queries (log queries over 1 s), deadlocks | managed-service metrics |
| Disk / bucket size of uploads, growth per week | provider |
| Redis memory, connected clients | provider |
| Backup: last successful backup age, last restore drill date | provider + a manual log |
| Outbox: count of dead (undelivered) notification rows | SQL check once a day (`app` outbox table: processed vs dead; DBA gives the query) |

## 4. Alert rules

Severity: **P1** = wake someone, **P2** = act within the working day, **P3** = look at it this week.

| Alert | Condition | Sev |
|---|---|---|
| Site down | public check fails 3 times in a row (3 min) | P1 |
| API not ready | `/health/ready` not 200 for 3 min, or all API instances unhealthy | P1 |
| 5xx rate | more than 2 % of requests over 5 min (and at least 20 requests), or 5xx > 0.5 % over 1 h | P1 / P2 |
| Latency vs NFR-06 | p95 of list, detail, dashboard above 2 s, or chat send above 3 s, for 10 min | P2 |
| Database connections | above 70 % of `max_connections` for 5 min (P2), above 90 % (P1); any `53300` error in the log (P1) | P2 / P1 |
| Database storage | above 80 % | P2 |
| Disk / uploads storage | above 80 % of volume or quota | P2 |
| Backup | last backup older than 26 h, a failed backup, or no restore drill for 100 days | P1 / P1 / P3 |
| Certificate | fewer than 21 days left | P2 |
| Worker silent | see §2 | P2 |
| Container restarts | more than 3 in 15 min for any service | P1 |
| 429 spike | `rate_limited` above 5 % of requests for 10 min, or one client IP/user above 300 429s in 10 min (abuse or a client bug; check the web search debounce, limit 120/min) | P3 |
| Auth abuse | sign-in failures or lockouts above 10× the daily average | P3 |
| Email/SMS/push provider errors | outbox dead rows growing, or provider error rate above 5 % over 15 min | P2 |
| ClamAV down | uploads failing with scanner errors (the API cannot accept files without it) | P1 |
| Security | any 5xx burst after a deploy; unexpected admin creation (audit log); a read of `/scalar` or `/openapi` that answers 200 (config drift) | P1 |

## 5. Dashboards (minimum)

1. **Service:** requests, errors, p95 per route group, 429s, instances up.
2. **Database:** connections vs max, CPU, storage, slow queries, backup age.
3. **Business (read from the app's dashboards, not infra):** sign-ups per day, projects created, services waiting for assignment older than the SRS timers.
4. **Notifications:** outbox queue length, dead count, provider errors.

## 6. Who gets alerts

| Group | Gets | Channel |
|---|---|---|
| On-call ops person (named by the client; one primary, one backup) | P1 and P2 | phone call/SMS for P1, email + chat for P2 |
| Client project owner | P1, and a weekly P3 summary | email |
| DBA / DevOps (while engaged) | database and backup alerts | email |
| Developers | 5xx and deploy alerts, in working hours | chat/email |

Names, phone numbers and the on-call schedule are kept by the client outside the repository. Test every route once before go-live
(a test P1 must reach the phone). After an incident write a short note: cause, time to detect, time to fix, what changes.
