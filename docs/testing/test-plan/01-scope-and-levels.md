# 01 Scope and test levels

## 1. Scope by SRS v1.0 area

| SRS area | Requirements | Main risk | Build |
|---|---|---|---|
| 3.1 Accounts and authentication | FR-01..FR-11 | wrong role gets in; account linking; OTP abuse; Apple/Google on real devices | B0 (email sign-in), B1 (rest) |
| 3.2 User management (admin) | FR-12..FR-17 | deactivating a freelancer with active work (BR-22); deactivated user still signed in | B1 |
| 3.3 Catalog and lookups | FR-18..FR-21 | type/code changed after use; stopped service still selectable | B0 (seed), B1 |
| 3.4 Projects | FR-22..FR-28 | draft rules, mandatory fields, references unique, edit lock after IN_PROGRESS | B2 |
| 3.5 Project services | FR-29..FR-34 | design link rules (Yes / Optional / own files) | B2 |
| 3.6 Assignment and acceptance | FR-35..FR-40 | ineligible freelancer assigned; client told who was offered (DA-05) | B2 |
| 3.7 Work, deliverables, revisions | FR-41..FR-47 | 3-round limit, deleted deliverables, extra rounds | B3 |
| 3.8 Design → implementation hand-over | FR-48..FR-52 | double acceptance, WAITING_FOR_DESIGN assigned too early | B3 |
| 3.9 Chat | FR-53..FR-56 | wrong participants, real-time delay, hidden messages | B4 |
| 3.10 Notifications | FR-57..FR-60 | wrong recipient, wrong language, push with personal data | B4 |
| 3.11 Ratings | FR-61..FR-64 | freelancer sees a rating (must not), rating edited | B3 |
| 3.12 Tracking and dashboards | FR-65..FR-68 | role leakage in lists, wrong counts | B2 (timeline), B4 |
| 3.13 Localization | FR-69..FR-71 | RTL layout breaks, Hijri/Arabic digits, time zone | B0 onwards, full in B5 |
| §4–5 workflow and business rules | T-01..T-22, BR-xx | illegal transitions, concurrency (NFR-18) | B2, B3 |
| §7 notification events | N-01..N-22 | missing or duplicate events | B4 |
| §8 non-functional | NFR-01..NFR-22 | see part 04, table "NFR" | B0..B5 |
| §9 audit | AUD-01..AUD-08 | history editable, missing rows | B1..B3 |

**Out of scope for Phase 1 testing:** payments, quotations, organizations, marketplace, Hijri dates, dark theme.
Real SMS, email, push and map providers are tested only when the client has chosen them (Q-3); until then they are
tested against fakes (**assumption**).

## 2. Test levels

| Level | What | Tool | Where it runs | Owner |
|---|---|---|---|---|
| Unit | domain rules, workflow table, search normalization | xUnit (API), Vitest (web), `flutter test` (mobile) | `scripts/test.ps1` | Developers; QA reviews gaps |
| Integration | API + EF Core + **native PostgreSQL 17** (no Docker, no Testcontainers): migrations, repositories, authorization policies, outbox | xUnit, `[Trait("Category","Integration")]` | `scripts/test.ps1 -App api -Integration` | Backend; QA adds scenarios per slice |
| API (black box) | HTTP contract, status codes, 401/403, validation, problem+json | xUnit against a running API, or `scripts/smoke.ps1` (B0, next task) | dev and local staging | QA |
| Web end-to-end | role journeys in the browser | Vitest live sign-in tests now (`npm run verify:signin`); **Playwright when set up** (planned B2, **assumption**) | local staging :5301 | QA |
| Mobile | Flutter widget + integration tests; manual on Android 8+ / iOS 15+ | `flutter test` (not installed on this server) + `src/mobile/README.md` §8 | client's machine, devices | QA writes, client runs |
| Manual / exploratory | RTL look, usability, real devices, other browsers | checklist in `manual-checklist.md` | client | QA lists, client runs |
| Non-functional | performance (k6), security (OWASP ASVS L2), accessibility (WCAG 2.1 AA), backup/restore | k6, axe, manual | B5 | QA + Tech Lead + DevOps |
| Regression | cases that must pass every release | the suites above + `regression/<date>.md` | every milestone end | QA |

No CI/CD before go-live: every level runs from documented scripts (`scripts/README.md`). `scripts/check.ps1` is the
pre-merge gate. CI later calls the same scripts.

## 3. Platforms, devices, browsers (NFR-09)

| Platform | Matrix |
|---|---|
| Web (all roles) | Chrome, Edge, Safari, Firefox (current versions). Viewports: 360×640 small phone, 414×896 large phone, 768×1024 tablet, 1366×768 and 1920×1080 desktop. Both `dir=rtl` and `dir=ltr` |
| Android (client app) | Android 8 (API 26) minimum, Android 14+ current; small phone (≈360 dp wide), large phone, tablet. Font scale 100 % and 150 % |
| iOS (client app) | iOS 15 minimum, current iOS; small iPhone (SE), large iPhone, iPad. Dynamic Type default and large |

What the QA agent can run itself: API, integration, unit, and web through scripts on this server (Chrome-based
or HTTP level only). Real devices, Safari, Firefox, Edge, Android and iOS: **manual, by the client** (not run by QA).

## 4. Test types applied to every feature
Positive and negative input (validation, boundaries), roles and permissions (each role, record-level ownership),
state transitions (allowed and refused), AR/EN and RTL/LTR, Western digits, Asia/Riyadh time, slow and no network
(timeouts, retry, offline messages), concurrency (two actors, NFR-18), audit rows written (AUD-xx), no personal
data in logs/push, regression of earlier slices.
