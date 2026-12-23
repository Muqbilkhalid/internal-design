# p5 M4 verification: Mobile (project wizard, tracking, onboarding variant A)

Date 2026-12-21. Code only: no Flutter SDK on this server, so `flutter analyze` and `flutter test` were **not run**. Everything below was checked by reading the code against `docs/api/openapi.json` and contract §11.5.8. The client runs `src/mobile/README.md` §8 later.

## 1. T1: onboarding variant A, language save, projects API layer

### 1.1 Files

New:
- `src/mobile/assets/onboarding/slide1.svg`, `slide2.svg`, `slide3.svg`: khatam illustrations ported from the approved mockup (khatam drawn as two plain rects, no `<use>`, so flutter_svg renders it).
- `src/mobile/lib/features/projects/data/project_models.dart`: models, request inputs and enum constants.
- `src/mobile/lib/features/projects/data/projects_api.dart`: typed client (`ProjectsApi`) + `newIdempotencyKey()`. It is the repository layer (Dio only, no extra cache).
- `src/mobile/lib/features/projects/data/project_error_text.dart`: error code → l10n key, `projectErrorText`, `projectFieldErrors`.
- `src/mobile/lib/core/l10n/projects_strings.dart`: 22 error strings AR + EN (merged in `app_localizations.dart`).
- Tests: `test/features/projects/project_models_test.dart`, `projects_api_test.dart`, `project_error_text_test.dart`, `test/core/auth/pending_language_test.dart`.

Changed:
- `pubspec.yaml`: `flutter_svg ^2.0.17`, `assets: assets/onboarding/`.
- `lib/features/onboarding/presentation/onboarding_page.dart`: variant A (last slide [Create account] accent button → `/sign-up`, text [Sign in] → `/sign-in`; Skip hidden there, a same-height spacer keeps the layout; accent `actionAccent` main button on all slides; SVG art; all three buttons call `complete()` first).
- `lib/core/l10n/onboarding_strings.dart`: 2 new strings `onboardingCreateAccount`, `onboardingSignIn` (AR `إنشاء حساب` / `تسجيل الدخول`, EN `Create account` / `Sign in`). `onboardingStart` stays in the maps, unused.
- `lib/core/l10n/locale_controller.dart`: `pendingLanguageKey`.
- `lib/features/account/application/language_sync.dart` and `lib/core/auth/auth_controller.dart`: pending-language logic.
- `lib/core/api/api_providers.dart`: `projectsApiProvider`.
- Tests updated: `test/features/onboarding/onboarding_test.dart` (variant A cases), `test/core/l10n/app_localizations_test.dart` (parity + new keys), `test/support/test_support.dart` (`testMe(preferredLanguage:)`).

Note: the app has no ARB files (hand-written maps, `generate: false`). The "ARB parity test" is the existing `Arabic and English maps have the same keys` test, which covers every merged map including the new ones.

### 1.2 Language rule (P3M7-1: the last picked language wins)
1. `LanguageSync.change` signed out → saves `pending_language_sync` (shared prefs) and the device locale; no request.
2. After any sign-in (`AuthController.startSession`) a pending language is sent with `PATCH /api/v1/me {fullName, preferredLanguage: "AR"|"EN"}` and the device language stays. With no pending value the server language replaces the device language as before.
3. A failed save never blocks sign-in; the key is kept and retried on the next start (`_restore`) or on the next language change.
4. Signed in: a failed `PATCH` also keeps the pending key.

### 1.3 Endpoint → Dart method → openapi (all checked)

| Endpoint | Dart (`ProjectsApi` unless noted) | openapi path / fields matched |
|---|---|---|
| PATCH /api/v1/me | `AccountApi.updateProfile` (existing) | `UpdateProfileBody` required `preferredLanguage` (`AR`/`EN`), `fullName` |
| GET /api/v1/catalog/services | `catalogServices` | `PublicCatalogServiceDto` (id, code, nameAr/En, descriptionAr/En, type, designRequirement, displayOrder) |
| GET /api/v1/lookups/{type} | `lookups` | `PublicLookupDto`; types `property-types`, `cities`, `space-types`, `styles` (as the web app) |
| GET /api/v1/projects | `listProjects` | query `status`, `q`, `page`, `pageSize`; `PagedResultOfProjectSummaryDto` |
| POST /api/v1/projects (201) | `createProject` | `ProjectRequest` (all 17 fields) → `ProjectDetailDto` |
| GET /api/v1/projects/{id} | `getProject` | `ProjectDetailDto` (29 fields, `services[]`, `references[]`, `canEdit`, `version`) |
| PUT /api/v1/projects/{id} | `updateProject` | `ProjectRequest`; 400/409/422 |
| DELETE /api/v1/projects/{id} (204) | `deleteProject` | 409 `project_not_draft` |
| POST /api/v1/projects/{id}/submit | `submitProject` | header `Idempotency-Key`; 200 `ProjectDetailDto` |
| POST /api/v1/projects/{id}/services (201) | `addService` | `AddServiceRequest` (`catalogServiceId`, `note`, `linkedDesignServiceId`, `attachedDesignFileIds`) → `ServiceSummaryDto` |
| PUT /api/v1/projects/{id}/services/{serviceId} | `updateService` | `UpdateServiceRequest` (`note`, `linkedDesignServiceId`) |
| DELETE /api/v1/projects/{id}/services/{serviceId} (204) | `removeService` | 409 `service_not_draft` |
| POST /api/v1/projects/{id}/references (201) | `addReference` | `AddReferenceRequest` (`fileId`, `url`, `title`, `note`, `serviceId`) → `ReferenceDto` |
| DELETE /api/v1/projects/{id}/references/{referenceId} (204) | `removeReference` | 409 |
| POST /api/v1/files (201, multipart) | `uploadFileBytes`, `uploadFilePath` | parts `file`, `purpose` (`PROJECT_REFERENCE` / `CLIENT_DESIGN`) → `FileDto`; 400/422/503 |
| GET /api/v1/files/{id} | `getFile` | `FileDto` (`scanStatus` PENDING_SCAN/CLEAN/INFECTED) |
| GET /api/v1/files/{id}/url | `fileDownloadLink` | `DownloadLinkDto` (`url`, `expiresAt`) |
| GET /api/v1/services | `listServices` | PascalCase query `Status[]`, `ProjectId`, `Page`, `PageSize`; `PagedResultOfServiceSummaryDto` |
| GET /api/v1/services/{id} | `getService` | `ServiceSummaryDto` (19 fields + `offerSentAt`, `reminderDue`) |
| GET /api/v1/services/{id}/history | `serviceHistory` | array of `TimelineEventDto` |
| GET /api/v1/projects/{id}/history | `projectHistory` | array of `TimelineEventDto` |
| POST /api/v1/services/{id}/actions/cancel | `cancelService` | `ServiceActionRequest` (`version`, `reason`, `linkedAction`), header `Idempotency-Key`; 200 `ServiceSummaryDto`; 400/409 |

Error codes (contract §11.5.8) → l10n: 9 × 409, 8 × 422 (+ `file_not_ready`), `scanner_unavailable` (503), `validation_failed` (400); other 403/404/409 get a generic text; the rest falls to the shared `apiErrorText`.

### 1.4 Findings and decisions
- **No upload endpoint other than `POST /files`**: a reference or own design = upload (`POST /files`, then `fileId`) then `POST /projects/{id}/references` or `attachedDesignFileIds` on add-service. T2 must wait for `scanStatus == CLEAN` (the server scans inline, so the upload answer already says).
- **Drafts have no separate endpoint**: a draft is `POST/PUT /projects` + `submit`. No "save draft" call exists besides `PUT`.
- **Client cancel**: only `linkedAction: "cancel"` is ever sent (`cancelLinkedImplementations`), never `unlink` (admin only). `cancelService` has no way to send `unlink`.
- **Number fields** are `number|string` in openapi: `jsonNum` / `jsonInt` accept both.
- **BR-28**: `ServiceSummary.fromJson` drops `currentFreelancer` while `PENDING_ACCEPTANCE`; `TimelineEvent` has no freelancer fields and `parseList` drops `kind == "assignment"` rows.
- **Assumptions of T1, checked against `src/api` in T2** (see §2.4): both were **wrong about the casing**. `designRequirement` is `None`/`Required`/`Optional` and the catalog `type` is `Design`/`Implementation` (Pascal-case, `CatalogAdminService.Pascal`); `TimelineEventDto.kind` is `STATUS`/`ASSIGNMENT` (upper-case, `TimelineService`). Fixed in T2: comparisons are case-insensitive (`sameCode`), tests use the real casing.
- **Mismatches found**: none between `openapi.json` and the Dart calls (openapi types these fields as plain `string`, so the casing is only visible in the backend code). The app has no ARB files (see note in 1.1).

### 1.5 Tests written (not run)
- Models: JSON incl. string numbers, BR-28, timeline filter, request bodies' key sets.
- `ProjectsApi`: method, path, query, body and header of each call, multipart, cancel never sends `unlink`, 409/422 mapping.
- Error mapper: every §11.5.8 code has AR + EN text; field errors.
- Pending language: signed-out save, push after sign-in, failure keeps it, retry on restore, no pending = server wins.
- Widget: last slide hides Skip, shows Create account + Sign in; accent button; SVG; routes to `/sign-up` and `/sign-in`; Arabic labels.
- Parity: AR/EN keys equal; the 2 new keys and all error keys non-empty.

### 1.6 Open points for T2 / the client
- Run `flutter pub get` (adds `flutter_svg`), `flutter analyze`, `flutter test` on the Mac; fix small API differences (e.g. `DioMediaType` needs dio ≥ 5.8, already pinned).
- Screen strings (wizard, statuses, timeline) are not in T1; add `features/projects` strings in T2 as a new map merged the same way.
- Status labels AR/EN for the 12 service and 4 project statuses: reuse the web `status.*` keys (`src/web/src/locales/*/b2.json`). **Done in T2** (`projects_screen_strings.dart`).

## 2. T2: wizard, projects list, project and service pages, cancel, add service

Still code only: `flutter analyze` / `flutter test` **not run** (no Flutter SDK here). Every call below was read against `docs/api/openapi.json`, contract §11.5.8 and the API code in `src/api`.

### 2.1 Screens → route → endpoints

| Screen (wireframe) | Route | Endpoints used | Notes |
|---|---|---|---|
| Projects list, tab 2 (CM-03) | `/projects` | `GET /projects?status&page&pageSize` | status chips (All, Draft, Active, Completed, Cancelled), pull to refresh, load more, empty / error+retry, drafts marked and opened in the wizard |
| Project wizard (CM-04) | `/projects/new`, `/projects/:id/edit` | `GET /lookups/{type}` ×4, `GET /catalog/services`, `POST /projects`, `PUT /projects/{id}`, `GET /projects/{id}` (resume), `POST/DELETE /projects/{id}/services…`, `POST /files`, `POST/DELETE /projects/{id}/references…`, `POST /projects/{id}/submit` | 7 steps; Next and "Save and exit" save the draft; field errors from 400 `validation_failed` shown under the fields and the wizard jumps to the step of the first one |
| Project page (CM-05) | `/projects/:id` | `GET /projects/{id}`, `GET /projects/{id}/history`, `DELETE /projects/{id}` (draft) | draft: Continue editing / Delete draft; ACTIVE: Add a service |
| Add services (CM-06) | `/projects/:id/add-service` | `GET /projects/{id}`, `GET /catalog/services`, `POST /files` (own design), `POST /projects/{id}/services` | confirmation first (FR-27), designs created before implementations, one `Idempotency-Key` per service |
| Service page (CM-07) | `/projects/:id/services/:serviceId` | `GET /services/{id}`, `GET /services/{id}/history`, `GET /projects/{id}`, `POST /services/{id}/actions/cancel` | freelancer name only from the DTO; Cancel only when `allowedActions` has `cancel` |

The tab bar stays on all of them (children of the `/projects` shell branch; `new` is declared before `:id`).

### 2.2 Files

New (`src/mobile/lib/`): `features/projects/application/{projects_providers,wizard_controller,service_selection,file_upload_service}.dart`; `features/projects/presentation/{projects_list_page,project_wizard_page,project_detail_page,service_detail_page,cancel_service_sheet,add_service_page,services_editor,project_widgets}.dart`; `core/l10n/projects_screen_strings.dart` (≈120 AR + EN strings).
Changed: `core/router/{app_routes,app_router}.dart`, `core/l10n/app_localizations.dart`, `features/projects/data/project_models.dart` (casing fix), `pubspec.yaml` (`file_picker ^8.3.7`), `README.md` (§8c, CM-01 checklist, layout).
Tests (`src/mobile/test/`): `features/projects/{projects_list,project_detail,service_detail,wizard_page,add_service,wizard_controller}_test.dart`, `core/router/b2_routes_test.dart`; extended `project_models_test.dart`, `core/l10n/app_localizations_test.dart`, `support/{test_support,project_fixtures}.dart`; `app_widget_test.dart` now taps Messages for the placeholder (Projects is a real screen).

### 2.3 Rules applied

- **Offered freelancer (BR-28):** the name comes only from `ServiceSummary.currentFreelancer`, which the API leaves null until acceptance; the model also drops it while the status is PENDING_ACCEPTANCE; the timeline model has no freelancer fields and skips ASSIGNMENT rows. The service page explains "waiting for the freelancer to accept" instead.
- **Cancel (T-19):** button shown only if `allowedActions` has `cancel`; reason required (non-empty; the contract gives no minimum length for a cancel reason, unlike a decline); `version` sent; if the project holds waiting implementations linked to this design the sheet warns and sends `linkedAction: "cancel"`; the client never sends `unlink` (admin only per contract §11.5.8, T-22) and the text for that case points to the platform team. A 400 asking for `linkedAction` turns the warning on and the next confirm sends it. 409 (`cancel_not_allowed_after_work_started`, `status_changed`, `service_not_cancellable`), 403 and 404 close the sheet, show the mapped message and reload the page. A network error keeps the sheet open (same `Idempotency-Key`).
- **Submit:** the app checks property type, city, total area and requirements (the API's `requireSubmitFields`) and at least one complete service before calling submit; a server 400 is shown on the fields. A lost answer retries with the same `Idempotency-Key`.
- **Uploads:** the file type is checked on the device against the server list and each file is sent with the content type the server expects for its extension (the server refuses a mismatch); 50 MB limit on the device; the server scan result (422 `file_infected`, 503 `scanner_unavailable`) is shown per file and does not stop the others.
- **Add service on ACTIVE project:** confirmation dialog before the call; BR-05 (`service_already_requested`) is prevented in the UI (already-requested services are disabled, cancelled ones can be requested again) and still mapped if the server refuses.

### 2.4 The two T1 assumptions, checked in `src/api`

| Assumption | Backend code | Result |
|---|---|---|
| `designRequirement` OPTIONAL exists | `CatalogModels.cs` allows `NONE` (design services) and `REQUIRED` / `OPTIONAL` (implementation); the API returns them Pascal-case through `Pascal()` (`None`, `Required`, `Optional`) | exists; **casing was wrong** (T1 compared with `'REQUIRED'`); fixed with `sameCode` |
| `TimelineEventDto.kind` is `status` / `assignment` | `TimelineService.cs` sets `"STATUS"` and `"ASSIGNMENT"` | **casing was wrong**; T1 filter would have kept assignment rows; fixed, test uses the real values |
| (found while checking) catalog `type` is `DESIGN` | `Pascal(ServiceType)` → `Design` / `Implementation` | same fix; `CatalogServiceRefDto.type` too |
| reference `purpose` | `CLIENT_DESIGN` or `GENERAL` (not `PROJECT_REFERENCE`, which is only the file purpose of `POST /files`) | the model only tests for `CLIENT_DESIGN`, so no change |

### 2.5 Contract-match table (screens)

| Screen action | Dart | Request | Response / fields used | Errors mapped (AR + EN) |
|---|---|---|---|---|
| Open list / filter / more | `ProjectsApi.listProjects` | `GET /api/v1/projects` `status`, `page`, `pageSize` | `PagedResultOfProjectSummaryDto`: `items[id, reference, title, status, cityNameAr/En, serviceCount]`, `page`, `pageSize`, `total` | network (retry), 400 |
| Lookups | `lookups` | `GET /api/v1/lookups/{property-types\|cities\|space-types\|styles}` | `PublicLookupDto` | network (retry link) |
| Catalog | `catalogServices` | `GET /api/v1/catalog/services` | `PublicCatalogServiceDto` (`type`, `designRequirement` Pascal-case) | network (retry) |
| Save draft (first) | `createProject` | `POST /api/v1/projects` `ProjectRequest` (17 fields) | 201 `ProjectDetailDto` | 400 `validation_failed` → field messages (`title`, `spaces[i].areaM2`, `budgetToSar` …) |
| Save draft (next) | `updateProject` | `PUT /api/v1/projects/{id}` | 200 `ProjectDetailDto` | 400, 409 `project_edit_locked`, 422 `project_closed` |
| Resume draft | `getProject` | `GET /api/v1/projects/{id}` | `ProjectDetailDto` (all fields, `services`, `references`) | 404, network |
| Delete draft | `deleteProject` | `DELETE /api/v1/projects/{id}` | 204 | 409 `project_not_draft` |
| Create services | `addService` | `POST /api/v1/projects/{id}/services` `AddServiceRequest`; header `Idempotency-Key` | 201 `ServiceSummaryDto` | 422 `service_already_requested`, `design_link_invalid`, `catalog_service_invalid`, `project_closed`, `idempotency_key_reused` |
| Remove saved service | `removeService` | `DELETE /api/v1/projects/{id}/services/{sid}` | 204 | 409 `service_not_draft` |
| Upload | `uploadFilePath` | `POST /api/v1/files` multipart `file`, `purpose` | 201 `FileDto` | 422 `file_type_not_allowed`, `file_too_large`, `file_infected`; 503 `scanner_unavailable`; on-device size/type |
| Attach reference / link | `addReference`, `removeReference` | `POST /api/v1/projects/{id}/references` `AddReferenceRequest`; `DELETE …/{referenceId}` | 201 `ReferenceDto`; 204 | 400 (`https_url` also checked on device), 409, 422 `file_not_ready` |
| Submit | `submitProject` | `POST /api/v1/projects/{id}/submit`, `Idempotency-Key` | 200 `ProjectDetailDto` | 400 field messages, 409, 422 |
| Project page | `getProject`, `projectHistory` | `GET /projects/{id}`, `GET /projects/{id}/history` | `TimelineEventDto[]` (STATUS rows) | 403, 404, network |
| Service page | `getService`, `serviceHistory` | `GET /services/{id}`, `GET /services/{id}/history` | `ServiceSummaryDto` (`status`, `currentFreelancer`, `allowedActions`, `revisionsUsed/Allowed`, `version`, `linkedDesignServiceId`, `isHandoverOffer`) | 403, 404, network |
| Cancel | `cancelService` | `POST /api/v1/services/{id}/actions/cancel` `{version, reason, linkedAction?}` | 200 `ServiceSummaryDto` | 400 (reason / linkedAction), 409 `cancel_not_allowed_after_work_started`, `status_changed`, `service_not_cancellable`, `service_final`, 403, 404 |
| Language on sign-in | `AccountApi.updateProfile` | `PATCH /api/v1/me` `{fullName, preferredLanguage}` | `MeResponse` | failure kept for the next start (T1) |

Not used by a screen: `GET /services` (list; the project page already holds the services), `PUT /projects/{id}/services/{sid}` (the API method exists; the UI removes and re-adds a saved draft service instead), `GET /files/{id}` and `/url` (downloads are for B3 deliveries).

### 2.6 Tests (written, not run)

| File | What it checks |
|---|---|
| `projects_list_test` | rows and status chips, draft marked, empty state, error + retry, filter sends the API status, draft opens `/edit`, project opens its page, New project, Load more, Arabic RTL |
| `project_detail_test` | freelancer name only after acceptance (a name in a PENDING_ACCEPTANCE payload is dropped), timeline hides assignment rows and freelancer, Add a service, draft actions, delete draft (confirm, 409 message), 404 / 403, Arabic RTL |
| `service_detail_test` | BR-28 (pending: no name, explanation; accepted: name), linked design, hand-over badge, Cancel hidden when not allowed / finished, reason required, request body (`version`, no `linkedAction`), design with waiting implementation warns and sends `cancel`, 409 message + refresh, 400 `linkedAction` flow, network keeps the sheet, Keep it |
| `wizard_page_test` | steps and labels, required title, Next saves (create then update), field error from 400, network error and retry, Save and exit, resume draft, not-a-draft, load retry, spaces add/remove, references upload / link (http refused) / remove, too-large file, services step, submit blocked with missing details, full submit opens the project, Arabic RTL |
| `wizard_controller_test` | create vs update, services created designs first and linked, no double create, incomplete service kept locally, removal on sync, own design attached at creation, upload / reject / 422 handling, https links, resume mapping, not-draft, submit order and `Idempotency-Key` reuse after a lost answer, 400 on submit moves to the step |
| `add_service_test` | already-requested disabled, confirmation then call with key, decline sends nothing, design required, link to an existing design, 422 and network errors, closed project, nothing to add, cancelled can be requested again |
| `b2_routes_test` | route helpers, signed-out redirect for every B2 route, each route opens its screen inside the tab bar, `/projects/new` is the wizard |
| `project_models_test`, `app_localizations_test` | real API casing (Pascal-case catalog, upper-case timeline kind), every getter key exists in both language maps, placeholders match in AR and EN |

### 2.7 Open points

1. Run `flutter pub get` (new plugins `flutter_svg`, `file_picker`), `flutter analyze`, `flutter test` and the `README.md` §8c checklist on the Mac; fix small API drift (`DropdownButtonFormField.value` is deprecated from Flutter 3.35 and still works; `file_picker` major version).
2. iOS gallery access: if photos are picked from the library, add `NSPhotoLibraryUsageDescription` to `Info.plist` (text for the client to approve).
3. An implementation that is still incomplete (needs a design) is kept only on the device until it is complete; "Save and exit" does not send it. The wizard shows it again only in the same session.
4. A service already saved on the server is not edited in the wizard (only removed and picked again), because its link and own-design files are fixed at creation; `PUT /projects/{id}/services/{sid}` exists but the UI does not use it.
5. A project cannot be cancelled by the client (no project-level cancel in the contract); only services.
6. Arabic strings are drafts until the client approves the label table; the timeline shows "You" / "Platform" by `actorRole` because the client view carries no names.
7. T1 had the casing wrong for catalog `type`, `designRequirement` and the timeline `kind`; the unit test suite now uses the real casing. The openapi document types these as plain strings, so it is worth adding the allowed values as enums in the API (suggestion for the Backend Developer, not changed here).
8. Not run on a device: uploads from the real picker, the SVG rendering of the khatam art, and the date picker in RTL.
