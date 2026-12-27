# p8 M5 t1 – Backend go-live settings

Closes SEC-03, SEC-04 (API side) and PERF-02. Setting names only; no values or secrets.

## 1. SEC-03 per-user rate limits
- New middleware `UseUserRateLimiting` (`src/api/src/Platform.Api/RateLimiting/UserRateLimiting.cs`), placed after authentication and before authorization in `Program.cs`.
- Partition = the signed-in user's `sub`, else the client IP, per category. The `/api/v1/auth/*` endpoints keep their own limiter.
- Categories (non-GET calls under `/api/v1`, except auth): **Write** (POST/PUT/PATCH/DELETE), **Chat** (POST `.../messages`), **Upload** (POST `/api/v1/files`), **Search** (GET with `q` or `search`). Other GETs are not limited.
- Over the limit: `429`, `Retry-After`, Problem Details `code = rate_limited` with `traceId` (same format as the auth limiter).
- Settings (section `RateLimiting`, read per request) and defaults: `WritePerUserPerWindow` 60, `ChatPerUserPerWindow` 30, `UploadPerUserPerWindow` 20, `SearchPerUserPerWindow` 120, `WindowSeconds` 60 (shared with the auth limits). Development and Staging files raise them to 1000 / 500 / 300 / 1000. Production uses the defaults unless overridden with environment variables (`RateLimiting__...`).
- The k6 run (100 users, 0% errors) was done on staging with raised limits; re-check the production numbers with k6 on staging using the default values before go-live (open item below).

## 2. SEC-04 forwarded headers
- `ForwardedHeadersSetup.cs`: `UseForwardedHeaders` (X-Forwarded-For, X-Forwarded-Proto) is added first in the pipeline, **only** when `ForwardedHeaders:KnownProxies` (IP addresses) or `ForwardedHeaders:KnownNetworks` (CIDR) is set, and not when `ForwardedHeaders:Enabled` is `false`. The loopback defaults are cleared; there is no trust-all switch. `ForwardedHeaders:ForwardLimit` (default 1 hop).
- `ProductionStartupGuard` (API): Production refuses to start without `KnownProxies` or `KnownNetworks`, unless `ForwardedHeaders:Enabled=false` is set on purpose (no proxy in front).
- Local/staging: not configured (direct connection), unchanged behaviour. SEC-10 (web host headers) is not part of this task.

## 3. PERF-02 pool cap
- Connection strings must contain `Maximum Pool Size` (and should set `Timeout`, e.g. connect/command timeouts). The guard **refuses to start** in Production (API: `ConnectionStrings:Default`; Worker: `ConnectionStrings:Default` and `ConnectionStrings:Retention`) when it is missing or not a positive number. A refusal rather than a warning, because an uncapped pool is what exhausted the PostgreSQL connection slots (53300).
- Development and staging: `AddPersistence` appends `Maximum Pool Size=30` (`PersistenceServiceCollectionExtensions.DefaultMaxPoolSize`) when the string has none. No change to staging secrets.
- Sizing rule for the runbook (M5): instances × `Maximum Pool Size` (API + Worker + migrator/retention logins) must stay below PostgreSQL `max_connections` minus a reserve of about 10.

## 4. Files changed
`Platform.Api/RateLimiting/UserRateLimiting.cs` (new), `ForwardedHeadersSetup.cs` (new), `AuthRateLimiting.cs` (options), `Program.cs`, `appsettings.Development.json`, `appsettings.Staging.json`; `Platform.Persistence/ProductionStartupGuard.cs`, `PersistenceServiceCollectionExtensions.cs`; tests: `UserRateLimitTests.cs` (new), `ProductionStartupGuardTests.cs`, `ApiFactory.cs` (limits raised for unrelated tests).

## 5. Results
- `dotnet build`: 0 warnings, 0 errors.
- Tests: unit 169/169, architecture 6/6, integration: the full run passed 302 of 303 (the one failure was my new forwarded-headers test, fixed in the test; unit count fixed too); after the fix the 5 new tests pass on re-run ( 429 + Retry-After + problem body, per-user isolation, chat/upload/search categories, IP fallback, auth paths excluded, forwarded header trusted only from a listed proxy, per-client budgets behind the proxy).
- Staging API redeployed (`scripts/deploy-api.ps1 -Environment staging`, ready 200); `scripts/smoke.ps1 -Environment staging`: **PASS 41, FAIL 0, SKIP 10** (`docs/testing/smoke/2026-12-23-staging.md`).
- No dev server, browser or test runner left running; staging services stay up.

## 6. Open items for M5 (other tasks)
- Set `ForwardedHeaders__KnownProxies__0` / `KnownNetworks__0` and `Maximum Pool Size` in the production configuration and secrets checklist; pass Production defaults through the compose file.
- Run a k6 pass on staging with the Production default limits (override the staging values) to confirm the 60/30/20/120 per minute fit real use; the web app's search-as-you-type may need debouncing if it hits 120.
- The full integration run was not repeated after the last test fix (only the new test class and the unit suite were re-run).
