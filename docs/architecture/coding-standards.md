# Coding standards: Phase 1

Version 1.0 · 2026-12-17 · Tech Lead / Architect. Applies to every pull request. Reviewers check the
"Must" rules; a PR that breaks one is not merged.

> **Until go-live there is no CI** (client decision 2026-12-18). Wherever this document says "in CI" or "CI green",
> read: `pwsh scripts/check.ps1` passes (see `scripts/README.md`; migrations and Workflow/Identity code with
> `-Integration`). Code lives in the monorepo folders `src/api`, `src/web`, `src/mobile` (git.md §1).

## 1. Common rules (all apps)
- **Must:** English for code, identifiers, comments, commits. User-facing text only in resource files (AR + EN), never
  hard-coded.
- **Must:** no secrets, keys, connection strings or tokens in code, config files or the repo. Use the secret manager /
  CI secrets. A leaked secret is rotated immediately.
- **Must:** no personal data (names, email, mobile, address, tokens, OTPs) in logs, error messages, analytics or push
  payloads.
- **Must:** business rules and status transitions live only in the backend. Apps read `allowedActions` from the API
  and never decide on their own whether an action is allowed.
- Dates: store/transport UTC ISO-8601; display in Asia/Riyadh. Money: `decimal`/`numeric` in SAR, never float.
- Small PRs (< ~400 changed lines excluding generated code), one concern each.
- Tests are part of the change, not a follow-up.

## 2. Backend (ASP.NET Core, C#)

### 2.1 Solution layout
```
src/
  Platform.Api/                 # host: controllers, SignalR hub, middleware, DI, OpenAPI
  Platform.Worker/              # host: Hangfire server, outbox dispatcher, scanners
  Platform.Modules.<Module>/    # Identity, Users, Catalog, Projects, Workflow, Assignments,
                                # Deliverables, Files, Chat, Ratings, Notifications, Audit
    Domain/                     # entities, value objects, domain events, enums
    Application/                # commands, queries, handlers, validators, DTOs, interfaces
    Infrastructure/             # EF configurations, external adapters
  Platform.SharedKernel/        # Result, errors, clock, current user, access policy interfaces
  Platform.Persistence/         # AppDbContext, migrations
tests/
  Platform.UnitTests/  Platform.IntegrationTests/  Platform.ArchitectureTests/
```
- A module references another module only through its `Application` interfaces or domain events, never its
  `Infrastructure` or entities (architecture test).

### 2.2 Naming
- PascalCase types/methods/properties, camelCase locals/parameters, `_camelCase` private fields, `I` prefix for interfaces,
  `Async` suffix on async methods.
- Commands `VerbNounCommand` (`AssignFreelancerCommand`), queries `GetNounQuery`, handlers `...Handler`, DTOs `...Dto`,
  requests `...Request`.
- Database: snake_case (naming convention package); tables plural; constraints `pk_`, `fk_`, `uq_`, `ck_`, `ix_` as in
  the ERD.
- Routes: kebab-case plural nouns, `/api/v1/projects/{id}/services`; actions as `/actions/{verb-noun}`.

### 2.3 Rules
- **Must:** every controller/action has an explicit policy (`[Authorize(Policy = ...)]`) or `[AllowAnonymous]`; the
  fallback policy requires authentication.
- **Must:** every read or write of a project/service goes through `IAccessPolicy` (record-level, DA-01..DA-04).
- **Must:** `project_services.status` and the assignment/revision fields are changed **only** by `IWorkflowService`
  (architecture test).
- **Must:** append-only entities are never updated or removed (architecture test); history rows are written in the same
  transaction as the change.
- **Must:** database access only through EF Core (LINQ). Raw SQL only in migrations; if ever needed elsewhere, it must use
  `FromSql` with parameters and be approved in review.
- **Must:** validate every request with FluentValidation; never trust client-sent ids for ownership (load and check).
- **Must:** DTOs per audience; never return entities. Freelancer DTOs never contain client contact data or ratings.
- Async all the way; pass `CancellationToken`; no `.Result`/`.Wait()`.
- Use `TimeProvider` (no `DateTime.Now`); `DateTimeOffset`/UTC only.
- Nullable reference types on; warnings as errors; `dotnet format` + analyzers (`Microsoft.CodeAnalysis.NetAnalyzers`,
  SonarAnalyzer) in CI.

### 2.4 Errors
- Expected failures return a `Result`/error code from handlers, mapped once (middleware) to RFC 9457 Problem Details
  with `code` (architecture §11.4). No exceptions for control flow.
- Unexpected exceptions → 500 Problem Details with `traceId` only (no stack trace outside development).
- Concurrency conflicts → 409 `status_changed`; unique-violation races → 409.

### 2.5 Logging
- Serilog structured logs: message templates, not string concatenation. Enrich with correlation id, user id (GUID only),
  route, module. Levels: `Information` for business events (transition done), `Warning` for rejected actions,
  `Error` for failures.
- Security events (sign-in, OTP, reset, deletion) are written to `security_events` (AUD-08), not only to logs.

### 2.6 Tests
- Unit tests for domain rules and the **full transition matrix** (status × transition × actor).
- Integration tests (Testcontainers PostgreSQL) for every endpoint: happy path + **authorization tests** (wrong role,
  other client's record, past freelancer) + validation.
- Migrations tested by applying them to an empty DB in CI and checking the append-only triggers.
- Coverage target: ≥ 80% lines on `Domain`/`Application` of Workflow, Assignments, Identity; no global vanity target.

### 2.7 Security
- OWASP ASVS L2 as the checklist for auth, session, access control, input, files.
- Passwords via Identity hasher; OTPs and refresh tokens stored hashed; constant-time comparison.
- File uploads: allow-list by extension **and** content type, size check, scan before use, served via presigned URLs.
- CORS allow-list per environment; HSTS; no wildcard origins with credentials.

## 3. Web (React + TypeScript + Vite)

### 3.1 Structure (feature-first)
```
src/
  app/            # router, providers, layout shells per role
  features/       # auth, projects, services, assignments, deliverables, chat, notifications, admin-*
    <feature>/    # components/, hooks/, routes/, api/ (thin wrappers over generated client), types.ts
  shared/         # ui/ (design-system components), lib/ (i18n, dates, money), api/ (generated), hooks/
  locales/ar/*.json  locales/en/*.json
```
### 3.2 Rules
- **Must:** TypeScript `strict`; no `any` (use `unknown` + narrowing); ESLint + Prettier pass in CI.
- **Must:** only logical CSS (`ms-*`, `me-*`, `ps-*`, `start-*`, `text-start`); no `left/right` utilities except for
  non-directional cases approved in review. Every screen is checked in AR (RTL) and EN.
- **Must:** action buttons come from `allowedActions`; route guards are UX only.
- **Must:** no tokens in `localStorage`; access token in memory, refresh token in HttpOnly cookie.
- Components: PascalCase files `ServiceTimeline.tsx`; hooks `useXxx.ts`; one component per file; props typed.
- Data fetching only with TanStack Query (generated hooks); invalidate the affected queries after mutations; handle
  409 `status_changed` with the refresh banner (design system).
- Forms: React Hook Form + Zod; show server field errors from Problem Details `errors`.
- Accessibility: semantic HTML, labels for inputs, focus management in dialogs, axe checks in tests (WCAG 2.1 AA).
- Tests: Vitest + Testing Library for components with logic; Playwright E2E for main flows per role in AR and EN.

## 4. Mobile (Flutter, client app)

### 4.1 Structure (feature-first)
```
lib/
  app/            # app widget, router (go_router), theme (from design tokens), l10n
  core/           # api (generated client, dio interceptors), auth, storage, push, realtime, errors
  features/<feature>/{data,domain,presentation}/
  l10n/app_ar.arb  l10n/app_en.arb
```
### 4.2 Rules
- **Must:** `flutter analyze` with `very_good_analysis` (or `flutter_lints` strict) passes; `dart format`.
- **Must:** only `EdgeInsetsDirectional`, `AlignmentDirectional`, `PositionedDirectional`; test every screen in AR and EN.
- **Must:** refresh token only in `flutter_secure_storage`; no personal data in local logs or crash reports.
- **Must:** action buttons from `allowedActions`; handle 409 (refresh), 426 (force update screen), 401 (refresh then
  sign-in).
- Riverpod providers per feature; no business logic in widgets; immutable models with `freezed`.
- Naming: files `snake_case.dart`, classes PascalCase, providers `xxxProvider`.
- Accessibility: `Semantics` labels on icon buttons, support text scaling to 200%, minimum 48 dp touch targets.
- Tests: unit tests for providers/repositories, widget tests for key screens (AR + EN), one integration test per main flow.

## 5. Definition of Done (every task)
1. Code follows this document; CI green (build, lint, tests, security scan).
2. Authorization covered by tests for every new endpoint.
3. AR and EN texts added; RTL checked.
4. API contract (OpenAPI) updated and clients regenerated if the API changed.
5. Reviewed and approved per `git.md`.
