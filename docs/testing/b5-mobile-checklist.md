# B5 mobile checklist (B1–B4 combined) – for the client's Mac

p8 M4. One run sheet for the Flutter client app on **Android and iOS**, in **Arabic (RTL) and English**. It combines
the 99 checks of `b1-test-cases/03-mobile-checklist.md` (B1-MOB-01..24), `b2-…` (B2-MOB-01..32), `b3-…`
(B3-MOB-01..22) and `b4-…` (B4-MOB-01..21); the source files keep the full trace columns (priority, FR) and run notes.
Run guide: `src/mobile/README.md` §1–§8c. None of these has been run yet (no Flutter SDK on the server).

## 0. Before you start

- API: staging `http://<server>:5300` (or dev :5189), reachable from the phone/simulator. Codes for e-mail/SMS are in
  `%LOCALAPPDATA%\Platform\dev-outbox` on the server. Ask the team for the test account passwords (never write them here).
- A "web helper" (second person on the web app, :5301) plays the admin and freelancer.
- New test data uses the prefix `qa-p8m4-mob-`. Result per row: **P** pass, **F** fail (add a note), **N** not run.
- Not possible yet (record **N**): Google/Apple sign-in and unlink (needs the client's Firebase/Apple projects),
  push (needs Firebase, `PUSH_ENABLED=true`), IBM Plex fonts (not bundled; record only).

## 1. Build and start

| ID | Step | Expected | And | iOS |
|---|---|---|---|---|
| B1-MOB-01 / B2-MOB-01 / B3-MOB-01 / B4-MOB-01 | `flutter pub get`, `flutter analyze`, `flutter test`, debug build, install, start | no errors, all tests pass (send the output if not), app opens | | |

## 2. Onboarding, language, sign-in (B1, B2)

| ID | Step | Expected | And | iOS |
|---|---|---|---|---|
| B2-MOB-02 | Fresh install: swipe the 3 slides in Arabic, use the language switch | khatam illustrations, RTL, Skip on slides 1–2 | | |
| B2-MOB-03 | Last slide (variant A) | Skip hidden without a jump; accent **Create account** + text **Sign in** | | |
| B2-MOB-04 | Create account / (reinstall) Sign in / (reinstall) Skip on slide 1 | sign-up / sign-in / sign-in; onboarding never shows again | | |
| B2-MOB-05 | Pick English on onboarding, sign in with an Arabic account | app stays English; `GET /me` = EN (last pick wins) | | |
| B2-MOB-06 | Pick Arabic in airplane mode, sign in later online | language saved after sign-in, sign-in never blocked | | |
| B1-MOB-02 | First launch after onboarding | loading, then sign-in in Arabic RTL | | |
| B1-MOB-03 | Switch English/العربية on sign-in, restart | direction flips; choice survives restart | | |
| B1-MOB-04 | Empty form; `abc` as email | field messages; nothing sent | | |
| B1-MOB-05 | Wrong password | "email or password is incorrect" (AR too); fields kept | | |
| B1-MOB-06 | Correct client password | Home with greeting and empty state | | |
| B1-MOB-07 | AR/EN on Home, 5 tabs, digits | texts and layout mirror; Western digits | | |
| B1-MOB-08 | Swipe the app away, reopen | straight to Home | | |
| B1-MOB-09 | Sign out, reopen | sign-in, stays there (**M2 grant condition: sign-out**) | | |
| B1-MOB-10 | Sign in as admin and as a freelancer | "This app is for clients…", no client data | | |
| B1-MOB-11 | API stopped, sign in | "Can't reach the server", no crash | | |
| B1-MOB-12 | Sign-in screen | email form, mobile, Google, Apple (iOS), forgot, create; providers disabled with note if not set up | | |
| B1-MOB-13 | Sign-up: empty, mismatch, valid, admin/freelancer email | field errors + consent; valid → Verify email; staff emails refused without naming the role | | |
| B1-MOB-14 | Google / Apple sign-in (needs provider projects) | works as described, else **N** | | |
| B1-MOB-15 | Verify email: right, wrong code, Resend, Later | Home / message / 60 s wait / reminder card | | |
| B1-MOB-16 | Mobile OTP: known and new number, wrong code | signs in; new number creates a client; Western digits | | |
| B1-MOB-17 | Forgot password: token, new password, old session, expired token | new password works; old session ends; expiry message | | |
| B1-MOB-18 | Account tab: name, language; language on sign-in screen | saved; `GET /me` AR/EN; sign-in screen changes device only | | |
| B1-MOB-19 | Linked logins: link, second same-provider, unlink, last method | "already linked"; re-auth asked; last method refused (**M2: unlink**) | | |
| B1-MOB-20 | Delete account: tick + re-auth, wrong password, success, sign in again, client with active service | back to sign-in, sign-in fails; "can't be deleted now" when active (**M2: deletion**) | | |
| B1-MOB-21 | Airplane mode on each account screen | network message, input kept | | |
| B1-MOB-22 | Admin deactivates the client (web); sign in; pull to refresh while signed in | "account deactivated" text; signed-in app returns to sign-in (**M2: deactivation**); reactivate → sign-in works | | |
| B1-MOB-23 | Fonts (record only) | platform font, no tofu or cut text | | |
| B1-MOB-24 | 360 dp phone, large phone, tablet, font 130% | no overflow; keyboard doesn't hide submit | | |

## 3. Projects and services (B2)

| ID | Step | Expected | And | iOS |
|---|---|---|---|---|
| B2-MOB-07 | Projects tab, new client | empty state + New project; pull to refresh | | |
| B2-MOB-08 | Wizard step 1, Next with empty title | title error; draft appears after first valid Next | | |
| B2-MOB-09 | Steps 2–4; budget from > to | spaces add/remove; budget error; each Next saves | | |
| B2-MOB-10 | Save and exit at step 3, reopen | "Draft, tap to continue"; resumes with values | | |
| B2-MOB-11 | Airplane mode on Next, then off | message, data kept, no duplicate draft | | |
| B2-MOB-12 | Step 5: PDF + photo | both listed; visible on the web | | |
| B2-MOB-13 | `.exe`; file > 50 MB | refused, never uploaded | | |
| B2-MOB-14 | `qa-eicar.txt` | refused as infected | | |
| B2-MOB-15 | `https://example.com/x`; `http://example.com` | https added; http refused | | |
| B2-MOB-16 | Implementation needing a design, no link/own design | Submit points back to the step | | |
| B2-MOB-17 | No service; same service twice | can't continue; second tap un-selects | | |
| B2-MOB-18 | Submit with a required field missing | back to that step, field marked | | |
| B2-MOB-19 | Submit design + linked implementation | Submitted / Waiting for design; project Active | | |
| B2-MOB-20 | Project page | details, services, references, timeline; no assignment rows | | |
| B2-MOB-21 | Helper assigns the design; refresh | "Waiting for the freelancer"; **no freelancer name anywhere** | | |
| B2-MOB-22 | Helper: freelancer accepts; refresh | name appears; In progress; revisions 0 of 3 | | |
| B2-MOB-23 | Helper: freelancer declines another offer | back to Submitted, no hint of the decline | | |
| B2-MOB-24 | Cancel with 9 then 10 characters | 9 refused, 10 accepted, Cancelled | | |
| B2-MOB-25 | Cancel a design with a waiting implementation | warning + "Cancel all"; no unlink; both Cancelled | | |
| B2-MOB-26 | In progress: cancel button; stale screen | no button; 409 message and refresh | | |
| B2-MOB-27 | Add a service to an active project | confirm; Submitted at once; existing one disabled | | |
| B2-MOB-28 | Add implementation linked / with own design | both accepted; Waiting for design when linked | | |
| B2-MOB-29 | Delete a draft: No, then Yes | asks; No keeps; Yes deletes; no delete on Active | | |
| B2-MOB-30 | Status chips, load more with 25+ projects | filters; more rows; no duplicates | | |
| B2-MOB-31 | Airplane mode on list, wizard, project, service, add service | message with Retry; data returns | | |
| B2-MOB-32 | B2 screens in AR and EN | mirrored, Western digits, all statuses translated, no cut text at 360 dp | | |

## 4. Delivery and hand-over (B3)

| ID | Step | Expected | And | iOS |
|---|---|---|---|---|
| B3-MOB-02 | Service in AWAITING_CLIENT | question card + answer form | | |
| B3-MOB-03 | Empty answer, then real one | empty refused; sent; back to IN_PROGRESS | | |
| B3-MOB-04 | Reply in airplane mode, retry | message, text kept, one answer only | | |
| B3-MOB-05 | DELIVERED service | rounds newest first with files and links | | |
| B3-MOB-06 | Tap a link deliverable | browser opens; return keeps the page | | |
| B3-MOB-07 | Tap a file deliverable | opens or downloads, no crash | | |
| B3-MOB-08 | Link offline | friendly error | | |
| B3-MOB-09 | Accept delivery | COMPLETED; rating card appears | | |
| B3-MOB-10 | Ask for changes, 5 characters | refused (10–1000) | | |
| B3-MOB-11 | Ask for changes, valid reason | REVISION; revisions left −1 | | |
| B3-MOB-12 | 0 revisions left | no ask-for-changes; accept works | | |
| B3-MOB-13 | Rate 5 stars + comment | "rated" note; can't rate again | | |
| B3-MOB-14 | Rate without comment, reopen | accepted; note persists | | |
| B3-MOB-15 | Hand-over: Approve | IN_PROGRESS; list updates | | |
| B3-MOB-16 | Decline with 5 chars, then valid | short refused; valid accepted; leaves the list | | |
| B3-MOB-17 | 3 hand-overs: Approve all | one batch; all IN_PROGRESS | | |
| B3-MOB-18 | Batch with one already approved on the web | that card shows its own error, others approved | | |
| B3-MOB-19 | Approve two, decline one | each per service; reason for the decline only | | |
| B3-MOB-20 | Freelancer name on a hand-over before acceptance | hidden while PENDING_ACCEPTANCE | | |
| B3-MOB-21 | Sign in as a freelancer | refused; no rating UI for freelancers | | |
| B3-MOB-22 | B3 screens in Arabic | mirrored, complete texts, Western digits, no overflow | | |

## 5. Chat, notifications, dashboard, push (B4)

| ID | Step | Expected | And | iOS |
|---|---|---|---|---|
| B4-MOB-02 | Messages tab, open a chat | history, newest at bottom, "Live" | | |
| B4-MOB-03 | Helper sends while open | appears within seconds, once | | |
| B4-MOB-04 | Airplane mode 20 s while helper sends | missed message appears after reconnect | | |
| B4-MOB-05 | Text; empty; 4001 characters | sent; empty and too long refused | | |
| B4-MOB-06 | 2 files; 12 files | sent; max 10 with a message | | |
| B4-MOB-07 | Tap a received attachment | opens through signed link | | |
| B4-MOB-08 | Admin hides a message | "hidden by the platform team" | | |
| B4-MOB-09 | Completed/cancelled project chat | still open and writable | | |
| B4-MOB-10 | Unread badges | tab and row badges; cleared on open | | |
| B4-MOB-11 | Workflow event | Notifications badge rises live | | |
| B4-MOB-12 | Tap a notification | read, badge −1, opens service (N-19 opens chat) | | |
| B4-MOB-13 | Mark all read; Unread filter | badge 0; filter empty | | |
| B4-MOB-14 | Preferences: chat and reminders off, reload | kept; workflow locked on | | |
| B4-MOB-15 | Home tiles | match the web; tiles navigate | | |
| B4-MOB-16 | Projects search and chips | filters; filtered empty message | | |
| B4-MOB-17 | Project with unread messages | badge + last message preview | | |
| B4-MOB-18 | Push on (Firebase needed): sign in, allow | device row in `/me/devices` | | |
| B4-MOB-19 | Tap a push: foreground, background, closed | counters refresh / right screen opens | | |
| B4-MOB-20 | Sign out, send a push | token deleted; no push arrives | | |
| B4-MOB-21 | B4 screens in Arabic | RTL, Western digits, no overflow at 360 dp | | |

## 5a. Automation map, part 1 (sections 2 and 3) – p8 M6 t20

Suites in `src/mobile/integration_test/` (staging, run by `scripts/mobile-e2e.ps1 -Suite auth,profile,projects`; results
`docs/testing/runs/mobile-<date>.md`). **T** = covered by the test named, **M** = manual only (reason).

| Checklist id | Mapping |
|---|---|
| B2-MOB-02, -03 | T `auth_test` onboarding (slides, RTL, art, Skip hidden on last slide, Create account + Sign in) |
| B2-MOB-04 | T `auth_test` (Sign in on the last slide, Skip on slide 1, never shows again); "Create account" button = M |
| B2-MOB-05, -06 | M (needs an Arabic account / airplane mode; `GET /me` language is checked through the web) |
| B1-MOB-02, -03, -12 | T `auth_test` (sign-in in Arabic RTL, language switch, options; Google/Apple rows = M) |
| B1-MOB-04, -05, -06, -07, -08, -09 | T `auth_test` (validation, wrong password, Home, reopen, sign-out + reopen) |
| B1-MOB-10 | M (needs the uat freelancer/admin passwords on the device run) |
| B1-MOB-11, -21, B2-MOB-06, -11 | M (airplane mode / API stopped cannot be set from a test) |
| B1-MOB-13, -15 | T `auth_test` (sign-up validation, sign-up → Verify email, wrong/right code via test-support, Later card); staff e-mails refused = M |
| B1-MOB-14, -19 | M (Google/Apple, Firebase not fully set up) |
| B1-MOB-16 | T `auth_test` (test phone, wrong then right code); new number = M (only one allowed test phone) |
| B1-MOB-17, -22 | M (reset token from e-mail; admin deactivation needs the web helper) |
| B1-MOB-18 | T `profile_test` (name, AR/EN, restart, sign-in screen language) |
| B1-MOB-20 | T `profile_test` (tick, wrong password, delete, old login fails); client with active service = M |
| B1-MOB-23, -24 | T partly: the suites run on iPhone SE, iPad and text scale 1.5 (overflow shows as a test failure); 360 dp Android and keyboard-over-submit = M |
| B2-MOB-07, -08, -09, -10 | T `projects_test` (empty state, title error, steps, budget from > to, Save and exit, resume, edit) |
| B2-MOB-12, -13, -15 | T `projects_test` (PDF + photo upload through a fake picker, .exe refused, https added, http refused); > 50 MB = M |
| B2-MOB-14 | M (EICAR file needs the real scanner path; staging scanner is DevStub) |
| B2-MOB-16 … -27 | M (need services, the web helper as admin/freelancer; part 2) |

**Results 2026-12-25 (`runs/mobile-2026-12-25.md`), superseded:** UAT-11 was still open then. The final results are
below.

## 5b. Automation map, part 2 (t21, 2026-12-27): every remaining check decided

Final device results (`runs/mobile-2026-12-26.md`, `runs/mobile-2026-12-27.md`): auth, profile, projects and
google_button **pass on Android `Pixel_Test`** and on iOS 27.3 **iPhone 17 Pro, iPhone SE, iPad portrait and large
text 1.5×**. iPad landscape projects pass (2026-12-26). The real Google sign-in (Pixel_Test) and the real Apple sign-in
(iPhone 17 Pro) pass against staging. `flutter analyze` is clean and `flutter test` passes 395/0.

**Decision key:**
- **C** = covered (automated: device suite, widget/unit test in `flutter test`, or API integration for the server rule)
- **A** = automate now (none this step, see below)
- **M** = manual-only, with the reason
- **→** = moved to a later milestone

| Checklist id | Decision |
|---|---|
| B1-MOB-01 / B2/B3/B4-MOB-01 | **C**: `flutter analyze` + `flutter test` 395/0 + debug builds installed on 6 setups |
| B1-MOB-14 | **C**: `google_signin_test` (real account, Android) + `apple_signin_test` (real Apple ID, iOS 27.3, one person taps Continue) |
| B1-MOB-19 (link / unlink / last method) | **M**: needs a second real provider account on the device. The server rules are **C** (API integration: already linked, re-auth, last method refused) |
| B1-MOB-10, -17, -22, B1-MOB-13 staff emails, B1-MOB-16 new number | **M** (as part 1). The server rules are **C** in API integration (role refusal, reset-token expiry, deactivation, staff email refusal) |
| B1-MOB-11, -21, B2-MOB-06, -11, -31, B3-MOB-04, -08, B4-MOB-04 (airplane mode / API stopped) | **M**: network loss can't be set from a Flutter test. The "network message" mapping is **C** in widget tests (`error_text_test`, `project_error_text_test`) |
| B1-MOB-23 (fonts) | **M**, record only (IBM Plex not bundled) |
| B1-MOB-24, B2-MOB-32, B3-MOB-22, B4-MOB-21 (360 dp, AR/EN, no overflow) | **C** partly: suites pass on iPhone SE, iPad and 1.5× text in AR + EN steps. Android 360 dp and the keyboard over submit stay **M** |
| B2-MOB-05 | **M**: needs an Arabic-language account (the server's "last pick wins" is **C** in API integration) |
| B2-MOB-13 > 50 MB, B2-MOB-14 EICAR | **M** / **→ go-live**: the size limit is **C** in API integration; EICAR needs ClamAV on the cloud server |
| B2-MOB-16, -17, -18, -19 (wizard rules, submit) | **C**: `wizard_page_test`, `wizard_controller_test` + `projects_test` (submit path) |
| B2-MOB-20, -21, -22, -23 (project page, freelancer name hidden until accept, decline invisible) | **C**: `project_detail_test`, `service_detail_test` (UI) + API integration (BR-27, hidden name). On a device it is **M** (needs the web helper) |
| B2-MOB-24 … -30 (cancel 9/10 chars, linked cancel, 409, add service, delete draft, chips, load more) | **C**: `service_detail_test`, `add_service_test`, `projects_list_test` + API integration |
| B3-MOB-02 … -19 (answer, rounds, accept, revisions, rating, hand-over single/batch) | **C**: `service_delivery_test`, `handover_page_test`, `delivery_api_test` + API integration (B3 rules, batch per service). B3-MOB-06/-07 (open a link or file in the browser/viewer) are **M**, because they leave the app |
| B3-MOB-20, -21 | **C**: hidden name (API + widget); freelancer refused in the app (`auth_test` role check + API) |
| B4-MOB-02 … -17 (chat, live, badges, notifications, preferences, tiles, search) | **C**: `b4_pages_test`, `b4_logic_test`, `pending_link_test` + API integration and the web browser suite (same API, SignalR). Live delivery between two people on a device is **M** |
| B4-MOB-18 (device row with push on) | **C** on Android (p9 M1: real push from staging, AR + EN). iOS **→ p9 M3** on a real iPhone (a simulator gets no APNs token) |
| B4-MOB-19, -20 (tap a push in 3 states; no push after sign-out) | Android **C** partly in p9 M1. The tap from closed/background and iOS **→ p9 M3** (real iPhone) |

**Automate now: none in this step.** Every candidate needs a service put into a state (offered, delivered, revision,
hand-over) through the admin and freelancer API before the app screen can be tested. That is a new test helper
(seeding through the API with the uat admin/freelancer accounts), about half a day. Its logic is already covered by
widget and API tests. Listed for later:
- **A-1:** a staging seed helper for B3/B4 states (admin assign → freelancer accept/deliver).
- **A-2:** a device suite for delivery: accept, ask for changes, rating.
- **A-3:** a device suite for hand-over approve/decline and the chat send/receive.

None of them blocks acceptance.

**Manual-only, for the client's optional walk-through (about 15 min, one phone):**
- airplane mode on one screen
- open a link deliverable
- live chat with the web helper
- B1-MOB-19 link/unlink

**Moved to p9 M3 (real iPhone):**
- iOS push device row
- tap a push in 3 states
- no push after sign-out

## 6. Result record

| Device / OS | App build | Tester | Date | P | F | N | Notes |
|---|---|---|---|---|---|---|---|
| | | | | | | | |

Send failures to the PM with ID, device, language, steps and a screenshot. Update the source checklists only if a check changes.
