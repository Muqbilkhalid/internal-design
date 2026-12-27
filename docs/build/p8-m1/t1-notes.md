# p8 M1 t1: bell badge, leading-% search, retention purge

## (a) B4-BUG-05 freelancer bell badge (dev)
**Root cause (code analysis; not reproduced in a browser in this run).** The backend is fine: the hub pushes `unreadNotifications` to
`Clients.User(userId)` (`RealtimeHub.cs:118`) and `unread-count` returns 1. The fault is in `src/web/src/features/chat/realtime.ts`: the bell
only subscribes (no `join`). Under dev StrictMode the first connection's `start()` is stopped by the cleanup, and its late `.finally()`
reset the shared `starting = null` of the **second** connection. Also a failed start (no token yet on a fresh load) was never retried for a
subscriber without `join`, and nothing refetched the count once the hub finally connected, so the bell waited for the 60 s poll.
Chat worked because `join` retries `ensure()`.

**Fix (web only, no backend change).**
- `realtime.ts`: `starting` is cleared only by its own start; new `connected` event fired when a start succeeds; `subscribe` retries a failed start up to 5 times (1–5 s).
- `useNotifications.ts`: the bell refetches the count on `connected`.
- Not run: `tsc`, `vitest` and the Playwright `b4-freelancer` bell test (my shell may not run `node`/`npx`). **The QA tester must run
  `npm run e2e:dev -- b4-freelancer.spec.ts --project en` and `ar`, plus `npx vitest run` in `src/web`.**

## (b) Leading-% search
- Code from the earlier run: `AdminSearchService.cs`, `ProjectsService.cs` (reference typed from its start is a prefix search).
- Migration `20261224010000_B5ReferencePrefixIndex` (`ix_project_services__reference_prefix`, `varchar_pattern_ops`; attribute inline like the other migrations, no Designer file needed).
- **Applied to dsr_dev** (DbTool `migrate dsr_dev`). dsr_staging gets it at the t5 redeploy.

## (c) Worker purge
`NotificationRetentionPurger` + `NotificationRetentionWorker` (hourly, `ConnectionStrings:Retention`, registered in `Worker/Program.cs`) already cover
notifications (12 months), outbox PROCESSED (30 d) and DEAD (90 d), devices disabled (30 d) and unseen (180 d), read from `retention_policies`.
`dsr_retention` already has DELETE on these tables. The missing piece was tests: added
`tests/Platform.IntegrationTests/NotificationRetentionPurgeTests.cs` (2 tests: each category removed/kept at the boundary; moved clock).

## Tests
`dotnet test` Platform.IntegrationTests, filter NotificationRetentionPurge + P7M2Search + B2ProjectsApi: **19 passed, 0 failed**. Build green.
Test rows carry the marker `p8m1-purge` and are removed afterwards. No dev servers or browsers were started.

## Open
- Web checks above; mobile unaffected.
- Only the web `connected` event is new API surface (internal).
