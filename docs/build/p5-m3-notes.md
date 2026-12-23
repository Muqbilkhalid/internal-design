# p5 M3 notes (Web B2)

## T1: web foundation, client projects list, project wizard

Result: `npm run typecheck`, `npm run lint`, `npm run build` green; `npm test` **117 passed, 4 skipped** (11 files; the skipped are the
existing live sign-in tests). New in T1: 3 test files, 33 tests (`projects-shared` 13, `projects-wizard` 10, `projects-list` 5, plus the helper
change). Not run: browser checks against the dev API (AR + EN); that is for the QA milestone.

### API types
`src/api/generated/schema.d.ts` was regenerated from `docs/api/openapi.json` (B2 routes and DTOs are in). No type breaks in B1 code.
Note: the shell here could not copy files, so `src/web/openapi.json` is **still the old copy**; run `Copy-Item docs\api\openapi.json src\web\openapi.json`
then `npm run api:gen` once to bring it in line (the generated file is already current). A stray folder `src/web/src/src/` (one generated
file, from a mis-pathed first run) can be deleted; it is not imported.

### Files (all under `src/web/src`)
- `features/projects/api/projectsApi.ts`: projects, services, references CRUD, `submitProject(id, key)`, `loadWizardChoices()`, `newIdempotencyKey()`, types.
- `features/projects/api/filesApi.ts`: `uploadFile(file, purpose)` (multipart `POST /files`), `checkFile` (type/size pre-check), `ALLOWED_EXTENSIONS`, `MAX_UPLOAD_MB = 50`.
- `features/projects/api/workflowApi.ts`: `listServices`, `getService`, `getServiceHistory`, `getProjectHistory`, `getAdminQueue`, `getCandidates`, `getOffers`,
  `runServiceAction(id, action, body, key)` (assign/reassign/hold/resume/unlink-design/cancel/accept/decline). Written for T2-T4; not yet used by screens.
- `features/projects/components/StatusBadge.tsx`, `Timeline.tsx`, `FileUploader.tsx`.
- `features/projects/ProjectsListPage.tsx` (CW-02).
- `features/projects/wizard/`: `WizardPage.tsx` (stepper, save, submit), `model.ts` (form state, validation, request mapping), `FormSteps.tsx` (steps 1-4),
  `ReferencesStep.tsx`, `ServicesStep.tsx`, `ReviewStep.tsx`.
- `shared/lib/apiProblem.ts`, `shared/ui/Toast.tsx`.
- `locales/{ar,en}/b2.json` (merged into `common` in `shared/lib/i18n.ts`; its `errors`/`fieldErrors` join the existing groups).
- Edited: `app/routes.tsx` (client routes), `app/layouts.tsx` (client nav + `ToastProvider`), `shared/lib/i18n.ts`, `test/helpers.tsx` (`Call.idempotency`).
- Tests: `test/projects-shared.test.tsx`, `projects-wizard.test.tsx`, `projects-list.test.tsx`.

### Routes (client group)
`/client/projects` (list), `/client/projects/new`, `/client/projects/:projectId/wizard/:step` (1-7). After submit the wizard goes to
`/client/projects/:id` (project page, **T2**; until then it falls back to `/`).

### Shared pieces for T2-T4
- `describeProblem(e, t)` -> `{ kind: validation|forbidden|conflict|unprocessable|unavailable|network|other, message, code, fields }`; `isStatusChanged(e)`.
  Text comes from `errors.<code>` (all M1 codes in AR/EN). Use `fields` inline, `message` in a toast or banner. On `status_changed`, reload the record.
- `useToast().show(text, 'error'|'success'|'info'|'warning')`; `ToastProvider` is in `AppLayout`, so every role area has it.
- `<StatusBadge kind="service"|"project" status handover?>` (+ `ServiceStatusBadge`, `ProjectStatusBadge`); `SERVICE_STATUSES`, `PROJECT_STATUSES`.
- `<Timeline events showService?>` (newest first; who, when, from -> to, reason, assignment lines).
- `<FileUploader purpose onUploaded onBusyChange>`: type/size check, scanner rejection text, busy flag.
- `newIdempotencyKey()`: make one per user action and reuse it only when the same call is retried after a network failure; new key after any API answer.
- From B1 (reused, in `features/admin/ui.tsx`): `useLoad`, `LoadState`, `PageHeader`, `Pager`, `Table`, `Select`, `formatDate`.

### Decisions
- No TanStack Query: B1 uses plain functions + `useLoad`; T1 follows it (no new dependency).
- The draft is created on the first Next (title, property type, city), then every step saves the whole form with `PUT /projects/{id}`. Services and references
  are saved at once through their own endpoints. There is no timer autosave: the "Saved HH:mm" indicator shows the last save (Next, Save and exit).
- A draft needs only the title; the required fields (property type, city, area, requirements, >= 1 service, design for services that require it) are
  checked on Next per step and on Submit, which jumps to the first step with an error. Server 400 field keys (`spaces[0].count`) are mapped to the form.
- Design link: `PUT .../services/{sid}` with `linkedDesignServiceId` (null to clear); the client's own design = files uploaded with purpose `CLIENT_DESIGN`
  and added as a reference with `serviceId`. Switching away from "link" sends `linkedDesignServiceId: null` (assumption: null clears it; to confirm in the browser pass).
- Unsaved changes: a router blocker (DLG-06) when leaving the wizard with edits.
- Submit key: one per attempt, kept on network failure, renewed after any API answer.
- The Review step shows a warning (not a block) for an unverified email: the API does not refuse submit for it.

### Left / open
- Not built in T1: map pin (optional in the wireframe), cards view toggle, date-range/service/city filters on the list, inline OTP verification on Review,
  drag-and-drop on the upload zone (button only), the client home dashboard.
- List search uses the API's `q`; the PM's note on the leading-`%` search fix applies to the backend.
- `wizard.loadError` string is unused; remove it with the next locale pass.
- `.gitignore`: no change needed.

## T2: client project page, service page, cancel, add a service

Result: `npm run typecheck`, `npm run lint`, `npm run build` green. New file `projects-detail.test.tsx`: **16 tests, all pass**. Whole suite: 137 tests
(4 skipped live sign-in). In one full parallel run, 2-3 older tests (`account`, `admin` freelancer form, `projects-wizard` step 1) failed on timing (5 s
timeout or label not found while the machine was busy); the same three files pass alone (46/46). This looks like load flakiness, not T2; the QA
milestone could raise `testTimeout` or limit workers. Not run: browser checks against the dev API (AR + EN).

### Routes (client group)
`/client/projects/:projectId` (CW-04; a DRAFT redirects to the wizard step 1) and `/client/projects/:projectId/services/:serviceId` (CW-09, a page, as in the wireframe).

### Files (under `src/web/src`)
- `features/projects/detail/ProjectDetailPage.tsx`: header and status, service cards (StatusBadge, name only when allowed, "Open" link), read-only project details (names from the public lookups), references, project timeline (`GET /projects/{id}/history`), "Add service" (ACTIVE only).
- `features/projects/detail/ServiceDetailPage.tsx`: status, type, freelancer card, revisions used, note, linked design and waiting implementations, service timeline, Cancel button.
- `features/projects/detail/CancelServiceDialog.tsx`, `AddServiceDialog.tsx`, `rules.ts` (`canCancel`, `visibleFreelancerName`, `waitingImplementations`, `linkableDesigns`, `reasonProblem`), `TextArea.tsx`.
- `features/projects/api/catalogApi.ts` (`listCatalog`).
- `locales/{ar,en}/detail.json` (new `detail` group, merged in `shared/lib/i18n.ts`); `fieldErrors.length_10_1000` added to both `b2.json`.
- Edited: `app/routes.tsx`. Test: `test/projects-detail.test.tsx`.

### Decisions
- **Hidden name (BR-28):** the UI shows `currentFreelancer.displayName` only when the status is not PENDING_ACCEPTANCE. In that status it shows "you will see their name once they accept", even if a name came in the payload. Tests cover the project page and the service page.
- **Cancel:** the button shows only when `allowedActions` contains `cancel` (the API lists it only for T-19 statuses). The reason is required, 10-1000 characters, checked on the client and mapped from a 400 `reason` field. Body: `version`, `reason`, and `linkedAction: 'cancel'` only when the project has implementations in WAITING_FOR_DESIGN linked to this design. The dialog lists them and says they are cancelled too; there is no unlink choice (admin only, T-22).
- 409 (`status_changed`, `transition_not_allowed`, `cancel_not_allowed_after_work_started`, ...) and 403: the dialog closes, a toast shows the API text plus "the page was refreshed", and the page reloads.
- **Idempotency-Key:** one per dialog attempt (cancel and add service); renewed after any API answer, kept after a network failure.
- **Add service (FR-27):** the catalog list minus services already in the project. The design-link select shows the project's non-cancelled design services; it is required when the catalog entry has `designRequirement = Required`. The API submits the service at once; the page reloads.

### Left / open
- The add-service dialog has the design link only, not "my own design" file upload (`attachedDesignFileIds`); the wizard has it.
- The project page has no tabs (Details / References / Messages): everything is on one page. Messages and deliveries come with later milestones.
- The "next action" banner and delivery review are B3.
- Wizard after submit still goes to the list (`WizardPage.tsx:128`); pointing it to `/client/projects/:id` is a one-line change.
- Browser pass in AR and EN against the dev API is for the QA milestone.

## T3: admin queue, service detail with candidates, assignment actions

Result: `npm run typecheck`, `npm run lint`, `npm run build` green; `npm test` **154 passed, 4 skipped** (13 files; the skipped are the live sign-in tests).
New file `test/admin-queue.test.tsx`: **21 tests** (queue 5, service detail and candidates 3, actions 7, errors 6). Not run: browser checks against the dev API (AR + EN).

### Routes and nav
`/admin/queue` (first entry in the admin nav and on the admin home) and `/admin/services/:serviceId`.

### Files (under `src/web/src`)
- `features/admin/queue/QueuePage.tsx`: filters (status SUBMITTED / PENDING_ACCEPTANCE / ON_HOLD, "waiting over 48 h" checkbox, search `q`), paging (20), loading/empty/error states, `ReminderBadge`, `useAge`.
- `features/admin/queue/AdminServicePage.tsx`: service data, offered/current freelancer, linked services, note, revisions, timeline, candidates, action buttons.
- `features/admin/queue/CandidatesTable.tsx`, `AdminActionDialog.tsx` (one dialog for all six actions), `queueRules.ts` (48 h flag, per-action reason/freelancer rules, `adminActionsOf`).
- `locales/{ar,en}/queue.json` (groups `queue` and `adminSvc`, merged in `shared/lib/i18n.ts`); `admin.nav.queue` and `admin.navHint.queue` added to both `common.json`.
- Edited: `app/routes.tsx`, `features/admin/adminNav.ts`, `shared/lib/i18n.ts`. Test: `test/admin-queue.test.tsx`.

### Decisions
- **Reason rules** (from the transition table in `WorkflowDomain.cs`): mandatory 10-1000 for reassign, hold, cancel, unlink-design; optional (max 1000) for assign and resume. Same codes as the server (`required`, `length_10_1000`).
- **Buttons** appear only when `allowedActions` contains the action. Candidates are loaded only when assign or reassign is allowed. In reassign the current freelancer is not offered.
- **Cancel of a design** with implementations in WAITING_FOR_DESIGN (found from `GET /projects/{id}`) shows a radio: cancel them too (default) or unlink them; sends `linkedAction`.
- **Key**: one `Idempotency-Key` per dialog attempt; renewed after any API answer, kept after a network failure. `version` is sent.
- **Errors**: 409 and 403 close the dialog, show a toast with the API text plus "the page was refreshed", and reload. 400 on `reason` / `freelancerId` and 422 `freelancer_not_eligible` stay in the dialog.
- **Flag**: PENDING_ACCEPTANCE and (`reminderDue` from the API or offer age > 48 h). Age counts from `offerSentAt`, else `updatedAt`. Offers never expire.
- Admins always see the freelancer's name ("Offered to X" in PENDING_ACCEPTANCE).

### Left / open
- The queue table has no **client** column: `ServiceSummaryDto` has no client name (only project title and reference). Needs an API field if the PM wants it.
- Candidates show work roles, workload, pending offers, rating, city coverage and past declines. The API does not return their cities or services, so those are not listed.
- No service/city filters on the queue (the API supports them; the UI has status, reminder and search).
- There is no admin project page yet, so the project card on the service page is text only.

## T4: freelancer offers, accept/decline, assigned projects and work

Result: `npm run typecheck`, `npm run lint`, `npm run build` green; `npm test` **171 passed, 4 skipped** (13 files + 1 skipped; skipped = live sign-in).
New file `test/freelancer.test.tsx`: **17 tests** (offers list 3, detail/accept 6, decline 5, projects and work 3). Not run: browser checks against the dev API (AR + EN).

### Routes and nav (freelancer group; new nav bar in `app/layouts.tsx`: Home, Offers, My work, Projects)
`/freelancer/offers` (FW-02), `/freelancer/offers/:serviceId` (FW-03), `/freelancer/work` (FW-04, tabs Active / On hold / Completed),
`/freelancer/work/:serviceId` (FW-05, read-only), `/freelancer/projects` (assigned projects), `/freelancer/projects/:projectId` (FW-06 brief + my services + project history).
`/freelancer` is still the placeholder home.

### Files (under `src/web/src`)
- `features/freelancer/api.ts` (`getFileLink` = `GET /files/{id}/url`, `loadOffer` = service + project + lookups, `null` on 404), `rules.ts` (48 h hint, `canAccept/canDecline`, work tabs, `useAge`).
- `OffersPage.tsx`, `OfferDetailPage.tsx`, `OfferDialogs.tsx` (`AcceptDialog`, `DeclineDialog`), `ProjectBrief.tsx` (brief + references with signed download),
  `WorkPages.tsx` (`WorkPage`, `WorkServicePage`), `ProjectPages.tsx` (`MyProjectsPage`, `FreelancerProjectPage`).
- `locales/{ar,en}/freelancer.json` (groups `freelancer`, `freelancerNav`; merged in `shared/lib/i18n.ts`). Edited: `app/routes.tsx`, `app/layouts.tsx`.
- Test: `test/freelancer.test.tsx`. Reused: `runServiceAction`, `getOffers`, `listServices`, `listProjects`, `StatusBadge`, `Timeline`, `describeProblem`, `TextArea`, `Modal`, `useLoad`, `reasonProblem`.

### Decisions
- **Decline:** reason required, 10-1000 after trim (`reasonProblem`, same codes as the server); the textarea has no `maxLength`, so an over-long text shows the error instead of being cut. Server 400 on `reason` stays inline. Body `{ version, reason }`.
  On success: success toast, `navigate('/freelancer/offers', { replace })`, **no** refetch of the service or project (BR-18). 409/403: dialog closes, toast plus "page was refreshed", offer reloaded (a 404 then shows "no longer available").
- **Accept:** confirm dialog (different text for hand-over), body `{ version }`. Normal offer: toast and go to `/freelancer/work/:id`. If the API ever returns `PENDING_CLIENT_APPROVAL` (B3 hand-over), the page stays, toast and reload.
- **Hand-over 409:** for a hand-over offer, 409 `transition_not_allowed` stays **inside the dialog** as a warning: "Hand-over offers cannot be accepted yet ... The offer stays with you" (AR + EN). It is not hidden and does not reload. The same code on a normal offer is a generic conflict (toast + reload). Remove this branch in B3.
- **Idempotency-Key:** one per dialog attempt, renewed after any API answer, kept after a network failure (as T2/T3).
- **Buttons** follow `allowedActions` (`accept`, `decline`). Offers not in PENDING_ACCEPTANCE show "already answered" with a link to the work page.
- **Downloads:** reference files use `GET /files/{id}/url` and open the signed link in a new tab (`noopener`); link references open only `http(s)`. A failure shows a toast.
- **Address:** the brief shows the address only when the API sends it; otherwise "Shown after you accept". The client's name is never shown (the API does not send it).
- **City column** on the offers list comes from the public `cities` lookup (the service DTO has only `cityId`).
- **48 h hint:** `reminderDue` from the API or offer age over 48 h, counted from `offerSentAt` (else `updatedAt`); offers never expire.
- No ratings anywhere on the freelancer pages (OQ-5).

### Left / open
- Not built (B3 or later): deliveries, chat, ask-client, home dashboard tiles, the "Past" (reassigned) tab of My work, filters on My work (type, city, dates), card layout below md, "previous rounds".
- My work uses the status groups of `WORK_TABS` in `rules.ts`; if the API does not return services of a freelancer that was reassigned away, "Past" needs an API field.
- Whether `GET /projects/{id}` for an *offered* (not yet accepted) freelancer returns 200 with the address hidden is assumed from the wireframe and architecture §3; the unit tests mock it. The QA browser pass must confirm it (if the API answers 403/404 the offer page shows the error or "no longer available").
- `HomePlaceholder` is still the freelancer home.
