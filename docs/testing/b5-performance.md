# B5 performance: k6 load test on staging (p8 M3 t3)

**Status (2026-12-23): NFR-06 met on staging with an interim Node load runner (§5). k6 is still not installed (needs the
client's admin command below); the k6 scripts are written but not executed yet. Re-run them with k6 once installed.**

> **Client action, one line (admin PowerShell):** `choco install k6 -y`
> (or `winget install k6 --source winget`). Then open a new terminal and check `k6 version`.
> Alternative, no admin rights: download the Windows amd64 zip from github.com/grafana/k6/releases into
> `tools\k6\` and run `tools\k6\k6.exe`. `tools/` must be added to `.gitignore` (Tech Lead).

## 1. Why it stopped

The run that wrote this had no permission to run `choco`, `curl` or any command that changes the machine (every
shell call that is not read-only was refused, with no way to ask). So k6 could not be installed, the seed script
could not be run, and there are no numbers. Nothing was started, so nothing needs stopping; staging was not touched.

## 2. What is ready

| File | What it does |
|---|---|
| `tests/load/seed.mjs` | Node 22, no dependencies. Staging only. Creates `qa-p8m3-load-<run>-*` accounts (5 clients, 1 freelancer), 4 projects per client (20 in total), each with a design service assigned to the freelancer and accepted, and one chat message. Gets the admin token the same way as `scripts/smoke.ps1` (DbTool set-password in memory, admin MFA code from the dev outbox). Writes accounts and tokens to `%TEMP%\qa-p8m3-load.json`, outside the repo. |
| `tests/load/main-flows.js` | k6 script, staging only (refuses any other URL). Reads the seed file with `-e DATA=...`. |

Flows and tags: sign-in (`type:signin`), my projects list (`list`), project detail (`detail`), chat send (`chat_send`)
and chat list (`chat_list`), dashboards for client, freelancer and admin (`dashboard`).
Mix per iteration: 60% client browsing (list, detail, dashboard), 25% chat (send, then list), 10% freelancer
dashboard, 3% admin dashboard, 2% sign-in; 1–3 s think time.

Thresholds (from NFR-06): `list`, `detail`, `dashboard`, `chat_list` p95 < 2000 ms; `chat_send` p95 < 3000 ms;
failed requests < 1% (sign-in 429 is not an error, it is counted as `signin_rate_limited`); checks > 99%.
Note: chat "delivered < 3 s" means the SignalR push to the other side; this script measures the send call only. A
real delivery check needs a hub client (not in this run). That is a gap against NFR-06.

## 3. How to run (about 15 minutes, nothing in the repo is changed)

1. Staging up (API :5300). Run `node tests/load/seed.mjs`.
2. `k6 run -e DATA=%TEMP%\qa-p8m3-load.json -e PROFILE=smoke tests\load\main-flows.js` (1 VU, 20 s, checks the script).
3. `k6 run -e DATA=%TEMP%\qa-p8m3-load.json tests\load\main-flows.js` (load: 1 min ramp to 50 VUs, 3 min steady, 30 s down).
4. `k6 run -e DATA=%TEMP%\qa-p8m3-load.json -e PROFILE=spike tests\load\main-flows.js` (spike: 100 VUs for 40 s).
5. Delete `%TEMP%\qa-p8m3-load.json`. Staging data with the prefix `qa-p8m3-` is removed with the other QA accounts at go-live.

Access tokens expire. If the run starts more than a short time after the seed, run the seed again.
Staging has higher rate limits than production (`docs/operations/environments.md` §9), so sign-in numbers here are not
production numbers. Staging runs on the same server as its database and the load generator, so the results are a
lower bound for a separate cloud setup.

## 4. Load profile and why

NFR-07: 5,000 clients, 200 freelancers, 1,000 projects a month. Assumption: about 10% of clients active in a busy hour
(500) with one request every ~2 s while active gives well under 50 requests a second; 50 VUs with 1–3 s think time
produce roughly 25 requests a second, and the 100-VU spike is about 2x the busy hour. No data volume was seeded at
the NFR-07 size; the DBA's M2 check covered queries at 81,000 services (`docs/database/reviews/2026-12-23-p8-m2.md`).

## 5. Results

**Tool:** k6 could not be installed, so the Tech Lead measured with an interim Node 22 runner that uses the same flow
mix as `tests/load/main-flows.js`: 58% list → detail → client dashboard, 25% chat send + list, 10% freelancer
dashboard, 5% admin dashboard, 2% sign-in. Each user waits 1 s between iterations. The runner is in the project
workspace at `p8m3/node-load.mjs` (outside the repo). Data: `node tests/load/seed.mjs` (5 `qa-p8m3-load-*` clients ×
4 projects, 1 freelancer). Staging API :5300 and PostgreSQL run on the same server. Final runs on 2026-12-23,
after the PERF-01 fixes.

**NFR-07 sizing.** The first year has 5,000 clients and 200 freelancers. At about 5% concurrently active, that is
about 250 users. With 1 s think time, 50 users ≈ 70 requests/s and 100 users ≈ 100 requests/s, which is more than
that peak.

| Flow | 50 VUs n | p50 / p95 / max ms | 100 VUs n | p50 / p95 / max ms | Errors | Target | Result |
|---|---|---|---|---|---|---|---|
| Sign-in | 66 | 471 / 815 / 1185 | 45 | 772 / 1595 / 1731 | 0 | p95 < 2 s | pass |
| My projects list | 1597 | 174 / 420 / 847 | 1547 | 396 / 732 / 1560 | 0 | p95 < 2 s | pass |
| Project detail | 1597 | 201 / 469 / 890 | 1547 | 453 / 948 / 1793 | 0 | p95 < 2 s | pass |
| Chat send | 694 | 255 / 566 / 1149 | 671 | 540 / 1008 / 1868 | 0 | p95 < 3 s | pass |
| Chat list | 694 | 199 / 415 / 791 | 671 | 430 / 817 / 1525 | 0 | p95 < 2 s | pass |
| Dashboards (3 roles) | 2030 | 255 / 495 / 996 | 1951 | 511 / 914 / 1598 | 0 | p95 < 2 s | pass |
| **Total** | 6678 req, 73 req/s | | 6432 req, 104 req/s | | **0.00%** | < 1% | pass |

**One outlier run.** One 100-VU run, taken right after the test suite ran and the API was redeployed, had p95 values
of list 3.6 s, chat send 5.0 s and max 15 s, plus one `GET /projects` 500. The two runs after it were clean (the
table above). The 500 is logged as PERF-02 (low): check the staging log for it in M4.

**Not measured:**
- "Chat delivered < 3 s" end to end, meaning the SignalR push. The send response is measured, and the push now
  runs in the background after the response.
- Chat at 100k messages (DBA open item).

## 6. Open points

- ~~Install k6~~ done by the client (2026-12-23); k6 results in §7.
- ~~PERF-02~~ cause found in M4 (DB connection slots exhausted, 53300); closed as low, M5 sets `Maximum Pool Size`.
  Details: `b5-results.md` §6.
- Measure SignalR push latency with a hub client in M4.
- `tools/` in `.gitignore` is only needed if k6 is installed from the zip.

## PERF-01 – chat send latency (p8 M3 t5)
| | 50 VUs p50 / p95 | 100 VUs p50 / p95 |
|---|---|---|
| Before | 1321 / 1999 ms | 2997 / 4695 ms |
| After fix (SignalR fan-out moved to a background queue) | 255 / 566 ms | 540 / 1008 ms |

**Sign-in under load.** Before the fix, 2–3 of every 35–76 sign-ins returned HTTP 500. The cause was a conflict on
the user row (`xmin`) when one account signed in several times at once. Now `LastSignInAt` is written with a direct
update, and the save retries on that conflict. A new test, `Parallel_sign_ins_of_one_account_all_succeed`, covers it.
After the fix: 0 errors in 111 sign-ins.

Cause and fix in detail: `docs/build/p8-m3/t5-notes.md`. Measured by the Tech Lead on 2026-12-23.

## 7. k6 results on staging (p8 M4 t5, 2026-12-23)

Tool: **k6** (installed by the client), `tests/load/main-flows.js`, staging only (`http://localhost:5300`; the script refuses any other
API). Data: `node tests/load/seed.mjs` (5 clients x 4 projects, 1 freelancer, prefix `qa-p8m4-load-*`; accounts file in `%TEMP%`, outside
the repo). The seed prefix is now configurable (`QA_PREFIX`, default `qa-p8m4`). Same staging build as M3 plus the a11y web fixes.

| Profile | VUs | Duration | Requests | req/s | Errors | Checks |
|---|---|---|---|---|---|---|
| `load` | ramp to 50, 3 min steady | 4 m 31 s | 12,457 | 45.9 | 0.00 % | 100 % |
| `spike` | 100 (10 s ramp, 40 s hold) | 1 m 0 s | 4,725 | 75.5 | 0.00 % | 100 % |

p95 per flow (target: < 2 s, chat send < 3 s):

| Flow | 50 VUs p95 | 100 VUs p95 | 100 VUs max |
|---|---|---|---|
| list | 118 ms | 424 ms | 5.7 s |
| detail | 160 ms | 450 ms | 6.5 s |
| dashboard | 211 ms | 527 ms | 4.7 s |
| chat list | 166 ms | 493 ms | 5.0 s |
| chat send | 198 ms | 547 ms | 4.5 s |
| sign-in | 493 ms | 869 ms | 1.6 s |
| all requests | 193 ms | 510 ms | 6.5 s |

**All k6 thresholds pass at 50 and 100 VUs; NFR-06 is met with k6.** The 4–6 s maxima at 100 VUs are single outliers in the 10 s
ramp (p95 stays < 0.9 s). k6's numbers are lower than the Node runner's in §5 mainly because k6's client is lighter. Raw output stays in the project
workspace (`p8m4/k6-load.txt`, `k6-spike.txt`), not in the repo. Go-live cleanup: `qa-p8m4-load-*` accounts and projects.
