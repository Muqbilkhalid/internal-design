# Tech stack decisions: Phase 1

| Item | Value |
|---|---|
| Version | 1.0 · 2026-12-17 · Tech Lead / Architect |
| Fixed by the client | ASP.NET Core Web API, PostgreSQL, React + TypeScript + Vite with routes (web, all roles), Flutter (client mobile app) |
| Rule | Changing a fixed choice needs the client's approval through the PM. Library choices below are Tech Lead decisions |

## 1. Backend

| Area | Choice | Alternatives considered | Why |
|---|---|---|---|
| Runtime | **.NET 10 (LTS)**, ASP.NET Core Web API (controllers) | .NET 9 (STS); minimal APIs | LTS support to Nov 2028 covers the first releases. Controllers give clearer grouping, filters and OpenAPI for ~90 endpoints |
| Architecture | **Modular monolith** (one deployable API + one worker), clean layers inside each module | Microservices | Team size and volumes don't justify distributed systems; module boundaries keep the later split possible |
| ORM | **EF Core 10 + Npgsql**, snake_case via `EFCore.NamingConventions` | Dapper | Required rule: DB access only through EF; migrations, concurrency token (`xmin`), LINQ filters for record-level access |
| Validation | **FluentValidation** | DataAnnotations | Rules per command, testable, localized messages |
| Auth | **ASP.NET Core Identity** (user store, hashing, lockout) + own JWT issuing (`Microsoft.IdentityModel.JsonWebTokens`) | Duende IdentityServer, Keycloak, Auth0 / Firebase Auth | Our needs (4 sign-in methods, 3 roles, admin OTP) fit in-house; avoids licence cost (Duende) and keeps identity data in KSA (hosted IdPs are outside KSA) |
| External sign-in | Server-side ID-token validation for Google and Apple (`Google.Apis.Auth`, Apple JWKS) | OAuth redirect flows on the server | Mobile and web both get native ID tokens; one simple server endpoint each |
| Real time | **ASP.NET Core SignalR** + Redis backplane | Polling; third-party chat (Stream, Sendbird) | Built in, meets < 3 s; third-party chat would store messages outside KSA |
| Background jobs | **Hangfire** (PostgreSQL storage) + transactional outbox table | Quartz.NET; cloud queues | Recurring jobs (reminders, digest, retention) + retries + dashboard, no extra infrastructure |
| Files | **S3-compatible object storage** via `AWSSDK.S3` (works with any S3-compatible KSA provider), presigned URLs | Storing files in PostgreSQL; provider-specific SDK | Portable across KSA providers, offloads 100 MB uploads from the API |
| Malware scan | **ClamAV** container (clamd) called by the worker | Cloud scanning service | Runs inside the KSA region, free |
| Email / SMS | Interfaces `IEmailSender`, `ISmsSender` with one adapter per provider | — | Providers are the client's choice (OQ-9); adapters keep it swappable |
| Push | **Firebase Cloud Messaging HTTP v1** (Android + iOS via APNs) | Direct APNs + FCM; OneSignal | One API for both platforms; no personal data in payloads |
| Logging / tracing | **Serilog** (JSON) + **OpenTelemetry** (traces, metrics) | NLog; vendor agents | Standard, exporter-agnostic so it works with the provider's monitoring |
| Error tracking | **Sentry** (self-hosted in KSA, or SaaS if Q-2 allows) | Application Insights | Good .NET, React and Flutter SDKs |
| API docs / clients | OpenAPI (`Microsoft.AspNetCore.OpenApi`) + **Scalar** UI; generated clients | Swashbuckle | Built in for .NET 9+; generated TS and Dart clients keep the contract in sync |
| Testing | **xUnit**, **FluentAssertions** (or Shouldly), **Testcontainers** (real PostgreSQL), **WebApplicationFactory**, **NetArchTest** | In-memory DB | Real PostgreSQL catches constraint/trigger behaviour; architecture tests enforce module and workflow rules |
| Rate limiting | Built-in `Microsoft.AspNetCore.RateLimiting` (+ Redis counters for OTP) | — | Built in |

## 2. Database and infrastructure

| Area | Choice | Alternatives | Why |
|---|---|---|---|
| Database | **PostgreSQL 17** managed (HA, PITR), extensions `pg_trgm`, `pgcrypto` | Self-managed on VMs | Fixed by client; managed service gives backups/PITR/HA for NFR-08 |
| Cache / backplane | **Redis 7** (managed) | In-memory only | Needed for SignalR with 2+ instances and shared rate-limit counters |
| Hosting | Containers on **managed Kubernetes** (or the provider's managed container service) in a **Saudi region** | VMs; App Service-type PaaS outside KSA | Residency (NFR-14), rolling deploys, 2+ instances. Provider: **client decision Q-1** |
| IaC | **Terraform** | Provider templates | Portable if the provider changes |
| CI/CD | **GitHub Actions** (or Azure DevOps if the client prefers) | Jenkins | Hosted, integrates with PR rules in `git.md`; build artifacts are container images |
| Secrets | Provider **secret manager + KMS** | Env files | No secrets in code or repo |
| CDN / WAF | Provider load balancer with WAF; web static files from object storage + CDN in KSA | — | TLS, basic attack protection |

## 3. Web app

| Area | Choice | Alternatives | Why |
|---|---|---|---|
| Framework | **React 19 + TypeScript (strict) + Vite** | Next.js | Fixed by client; SPA is enough (no SEO need: everything is behind sign-in except a few public pages) |
| Routing | **React Router v7** (data mode: route loaders, lazy routes) | TanStack Router | Client asked for routes; most used, good docs |
| Server state | **TanStack Query** | Redux Toolkit Query | Caching, retries, invalidation after actions |
| Client state | React context + small **Zustand** store (auth/session, UI prefs) | Redux | Little global state |
| Forms | **React Hook Form + Zod** | Formik | Performance, schema validation shared with generated types |
| API client | Generated from OpenAPI with **orval** (TanStack Query hooks) | Hand-written fetch | Contract stays in sync |
| UI | **Tailwind CSS v4** (logical utilities `ms-/me-/ps-/pe-`) + headless **Radix UI** (or React Aria; designer leaves the choice) | MUI, Ant Design | Full control of the custom design system, good RTL with logical properties, accessible primitives |
| i18n | **i18next / react-i18next**, `Intl` for dates (Asia/Riyadh, `ar-SA-u-nu-latn`) and SAR | FormatJS | Mature, namespaces, lazy loading |
| Real time | `@microsoft/signalr` | — | Matches the hub |
| Tests | **Vitest** + **Testing Library**, **Playwright** (E2E, AR and EN), **axe-core** (accessibility) | Jest, Cypress | Vite-native; Playwright covers Chrome/Edge/Safari/Firefox (NFR-09) |

## 4. Mobile app (clients only)

| Area | Choice | Alternatives | Why |
|---|---|---|---|
| Framework | **Flutter (stable, Dart 3)**, Android 8+ (API 26) and iOS 15+ | — | Fixed by client |
| State | **Riverpod** | Bloc | Less boilerplate, testable, good async support |
| Navigation | **go_router** (deep links) | auto_route | Official package, deep/universal links |
| HTTP | **dio** + client generated from OpenAPI (`openapi-generator` dart-dio) | http | Interceptors for token refresh, retries |
| Models | **freezed** + **json_serializable** | — | Immutable models |
| Secure storage | **flutter_secure_storage** | shared_preferences | Refresh token in Keychain/Keystore |
| Sign-in | `google_sign_in`, `sign_in_with_apple` | Firebase Auth | Native ID tokens sent to our API; identity stays in our DB |
| Push | `firebase_messaging` + `flutter_local_notifications` | OneSignal | FCM for both platforms |
| Real time | `signalr_netcore` | — | Matches the hub |
| i18n | `flutter_localizations` + ARB (`intl`) | easy_localization | Official tooling |
| Files | `file_picker`, `image_picker`, upload to presigned URL with progress | — | Direct-to-storage uploads |
| Tests | `flutter_test`, `mocktail`, `integration_test` | — | Standard |
| Builds | **Fastlane** + CI; TestFlight and Google Play internal testing | Codemagic | Free, scriptable. Store uploads only in an approved release phase, done by the client |

## 5. Versions policy
- Pin exact versions in lock files (`packages.lock.json`, `package-lock.json`/`pnpm-lock.yaml`, `pubspec.lock`).
- Renovate/Dependabot weekly; security patches within 7 days.
- Upgrade .NET, React, Flutter majors only in a planned task with full regression.
