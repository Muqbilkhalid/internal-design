# p8 M3 t5 – PERF-01: chat send latency and sign-in errors

## Cause (from the code path; not yet profiled with a trace)
`ChatService.SendAsync` committed the message, then **awaited** `events.MessageCreatedAsync` inside the request.
That ran `SignalRChatEvents` → `ChatService.RecipientsAsync`, which loads the client, the project's freelancers and
**every active admin**, and for each one runs `access.ResolveAsync`, `ToDtosAsync` and `UnreadAsync` (about 6 queries each),
then sends the SignalR messages one by one. The cost grows with the recipients and with load, so send was ~10× slower than
the reads. Notifications were already one outbox insert, and the seq UPDATE lock is held only for the short transaction,
so neither is the main cause.

## Fix
`Platform.Api/Hubs/RealtimeHub.cs`: new `BackgroundChatEvents` wraps `SignalRChatEvents` and runs it after the request
returns (max 8 at a time, errors logged). `Program.cs` wires it. The N-19 outbox write stays inline (durable).
Behaviour is the same: messages, unread counters, realtime events and notifications still happen; the realtime push
arrives a moment later.

## Tests
`dotnet test`: unit 167, architecture 6, integration 297, all passed. No new test (only timing moved).
Staging API redeployed with the fix (`/health/ready` 200).

## Sign-in HTTP 500 under load (fixed)
Cause: `DbUpdateConcurrencyException` in `AuthService.CompleteFirstFactorAsync`. `app.users` uses `xmin` as a concurrency
token and every sign-in wrote `LastSignInAt` on the tracked user row, so parallel sign-ins of one account (5 shared accounts
in the load test) made all but one fail with 500. Reproduced by `AuthApiTests.Parallel_sign_ins_of_one_account_all_succeed`
(12 parallel logins; 1 got 500).
Fix: `LastSignInAt` is written with `ExecuteUpdateAsync` (no token, so a normal sign-in no longer writes the user row), and the
final `SaveChanges` retries up to 10 times if the only conflict is the user row (failed-count reset, password rehash).
Lockout logic is unchanged. Tests: unit 167, architecture 6, integration 298 passed. Staging redeployed.
(The section below is the earlier guess, now confirmed.)

## Sign-in errors (earlier analysis)
The runner did not record the status. I added per-status counts (a `codes` line) to `workspace/p8m3/node-load.mjs`.
Likely reason (unconfirmed): the runner signs the same 5 client accounts in concurrently, so they collide on one user row
(failed-login/lockout or refresh-token write), or on a rate limiter (429 is counted separately). Confirm with the `codes` output.

## Not done: after-fix load numbers
This run could not execute `node` (denied), so the 50 VU × 120 s and 100 VU × 60 s runs were **not executed**.
Remaining plan: run `node node-load.mjs <seed> 50 120` and `... 100 60`, fill the table in `docs/testing/b5-performance.md`,
read the `codes` line and fix the sign-in cause.
Before (measured): 50 VUs chat_send p50 1321 / p95 1999 ms; 100 VUs p50 2997 / p95 4695 ms.
