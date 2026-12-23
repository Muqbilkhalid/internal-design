# B2 test cases, part 3: mobile manual checklist (B2-MOB-01..32), for the client's Mac

Back to [b2-test-cases.md](../b2-test-cases.md). **Nobody on this server can run these**: no Flutter SDK, emulator or simulator here (decision 2026-12-19). The B2
mobile code (p5 M4) and the earlier B1 code have **never been compiled**, so the first run may also show build or analyze errors: report them as results of
B2-MOB-01. Until the client reports a result a case is **not run**, never "pass"; the release sign-off treats this file as an open item.

## How to run

1. Follow [`src/mobile/README.md`](../../../../src/mobile/README.md): §1 prerequisites, §2 first-time project setup (app id `sa.masar.masar_client` still to confirm), §3 configuration,
   §4 `flutter pub get` / `analyze` / `test`, §5 API and test client, §6 run with `--dart-define-from-file=env/dev.android.json` or `env/dev.ios.json`, §7 test builds.
   The new plugin `file_picker` needs `flutter pub get` (README §8c); on iOS add `NSPhotoLibraryUsageDescription` if photos are picked (text for the client to approve).
2. The lines to follow are **§8c "B2 screens"** (10 lines) plus **§8b "CM-01 Onboarding"** (the variant A lines). The cases below number them and add the expected result.
   If a line is unclear, the README wins; tell the Tech Lead.
3. The API must run with the dev data and the **DevStub scanner** (so the EICAR string is refused). If the API runs on the server and the app on the Mac, the Mac needs the API
   URL in `env/dev.*.json` and network access to it. Codes (e-mail verification, SMS OTP) come from the dev outbox `%LOCALAPPDATA%\Platform\dev-outbox` of the machine that runs the API.
4. Test accounts use the prefix `qa-p5m5-` (e-mail `qa-p5m5-client-<stamp>@test.local`, made-up `+9665` number). Choose the passwords yourself; never write them in the repository.
   The freelancer and admin steps are done on the **web** (a second browser): cases marked "web helper" need one person on the web app (the QA Tester prepares the data).
5. Run each case in **Arabic (RTL)** and **English (LTR)**; devices: small phone (about 360 dp), large phone, tablet if available; Android and iOS (write exact device and OS).
   Environment: **dev only**.
6. Test files to keep on the device: a PDF, a photo, an `.exe` (or any `.exe` renamed is not needed), a text file named `qa-eicar.txt` that contains the standard EICAR
   test string (harmless; antivirus on the Mac may remove it, then mark "not run"), a file over 50 MB.

## Cases

| ID | P | Ref | README line | Case: steps | Expected | Platform |
|---|---|---|---|---|---|---|
| B2-MOB-01 | P1 | NFR-09 | §1-§7, §8c | `flutter pub get`, `flutter analyze`, `flutter test`, debug build, install and start | no errors; analyze and tests pass (send the output if not); the app opens | Android, iOS |
| B2-MOB-02 | P1 | FR-11, CM-01 | §8b Onboarding | Fresh install, first launch: swipe 3 slides in Arabic; use the language switch | 3 slides with the khatam illustrations; RTL in Arabic; Skip visible on slides 1-2 | Android, iOS |
| B2-MOB-03 | P1 | CM-01 | §8b Onboarding | Reach the last slide (variant A) | Skip hidden (the layout does not jump); an accent button **Create account** and a text button **Sign in**; no "Start" button | Android, iOS |
| B2-MOB-04 | P1 | CM-01 | §8b Onboarding | Tap **Create account**, then (reinstall) tap **Sign in**, then (reinstall) **Skip** on slide 1 | `/sign-up`, `/sign-in`, sign-in screen; onboarding does not show again after any of the three | Android, iOS |
| B2-MOB-05 | P1 | P3M7-1, FR-70 | §8b Onboarding | Fresh install, pick **English** on onboarding, sign in with an existing account whose language is Arabic; check Account and the web app | app stays English; `GET /me` shows `preferredLanguage` EN (the language picked last wins and is saved to the account) | Android, iOS |
| B2-MOB-06 | P2 | P3M7-1 | §8b Onboarding | Pick Arabic on onboarding with airplane mode, sign in later with the network on | the language is saved after sign-in (retry on the next start if the first save failed); sign-in is never blocked | Android, iOS |
| B2-MOB-07 | P1 | FR-22 | §8c List | Sign in as the new client; open the Projects tab | empty state with "New project"; tab bar stays visible; pull to refresh works | Android, iOS |
| B2-MOB-08 | P1 | FR-22 | §8c Wizard | Tap New project: fill step 1 (property type, city, area), Next with the title empty | empty title refused with a message under the field; the draft appears in the list after the first valid Next (check on the web) | Android, iOS |
| B2-MOB-09 | P1 | FR-22 | §8c Wizard | Walk steps 2-4 (spaces, needs, budget); budget from larger than to | spaces added/removed; budget error under the field; every Next saves the draft | Android, iOS |
| B2-MOB-10 | P1 | FR-22 | §8c Wizard | "Save and exit" at step 3; reopen from the list | list marks it "Draft, tap to continue"; the wizard resumes with the saved values | Android, iOS |
| B2-MOB-11 | P1 | NFR-06 | §8c Wizard | Airplane mode on, tap Next, then off, Next again | network message, entered data kept; Next works after; no duplicate draft | Android, iOS |
| B2-MOB-12 | P1 | FR-26 | §8c Uploads | Step 5: pick a PDF and a photo | both appear as references with name and size; they show on the web project page | Android, iOS |
| B2-MOB-13 | P1 | FR-26 | §8c Uploads | Pick the `.exe`; pick the file over 50 MB | each refused with a message; never uploaded; nothing added to the list | Android, iOS |
| B2-MOB-14 | P1 | FR-26 | §8c Uploads | Pick `qa-eicar.txt` | refused as infected (DevStub); wizard keeps working | Android, iOS |
| B2-MOB-15 | P1 | FR-26 | §8c Uploads | Add `https://example.com/x`; add `http://example.com` | https added; http refused with a message | Android, iOS |
| B2-MOB-16 | P1 | FR-22, BR-08 | §8c Services | Step 6: pick a design and an implementation that needs a design; try to continue without a link or own design | needs "Link to a design" or an own-design file; with neither, Submit points back to the step | Android, iOS |
| B2-MOB-17 | P1 | BR-05 | §8c Services | Step 6: pick no service; pick the same service twice (tap again) | cannot continue with none; a second tap un-selects, no duplicate | Android, iOS |
| B2-MOB-18 | P1 | FR-23 | §8c Submit | Submit with property type, city, area or requirements missing | returns to that step with the field marked | Android, iOS |
| B2-MOB-19 | P1 | T-01, T-02 | §8c Submit | Submit a complete project (design + linked implementation) | project page opens; design "Submitted", linked implementation "Waiting for design"; project Active; the tab bar stays | Android, iOS |
| B2-MOB-20 | P1 | FR-32, FR-35 | §8c Project page | Open the project page | details, services with status, references, timeline with "Submitted" first; no assignment rows | Android, iOS |
| B2-MOB-21 | P1 | BR-28 | §8c Project page, Service page | Web helper assigns the design to a freelancer; pull to refresh on the phone | status "Waiting for the freelancer to accept"; **no freelancer name anywhere** (project page, service page, timeline) | Android, iOS |
| B2-MOB-22 | P1 | BR-28 | §8c Project page | Web helper: the freelancer accepts; refresh | the freelancer name appears; status In progress; revisions "0 of 3" | Android, iOS |
| B2-MOB-23 | P1 | BR-28 | §8c Service page | Web helper: the freelancer declines another offer; refresh the phone | status back to Submitted; no hint of the decline in the app | Android, iOS |
| B2-MOB-24 | P1 | T-19 | §8c Cancel | Cancel a Submitted service with a reason of 9, then 10 characters | 9 refused; 10 accepted; status Cancelled; project page refreshed | Android, iOS |
| B2-MOB-25 | P1 | BR-19 | §8c Cancel | Cancel a design that has a waiting implementation | warning and "Cancel all"; **no "unlink" choice**; both services Cancelled | Android, iOS |
| B2-MOB-26 | P1 | OQ-10 | §8c Cancel | After the freelancer accepted (In progress): look for the cancel button; use a stale screen to try | no button once work started; stale screen shows the 409 message and refreshes | Android, iOS |
| B2-MOB-27 | P1 | FR-27 | §8c Add service | Active project: Add a service, pick one, Send, confirm | confirmation first; the service shows "Submitted" at once; a service already in the project is disabled; a cancelled one can be requested again | Android, iOS |
| B2-MOB-28 | P2 | FR-27 | §8c Add service | Add an implementation that needs a design: link to the project's design, then try once with an own-design file | accepted both ways; status "Waiting for design" when linked | Android, iOS |
| B2-MOB-29 | P1 | FR-22 | §8c Project page | Delete a draft from its page; choose No, then Yes | asks first; No keeps it; Yes removes it; an Active project has no delete | Android, iOS |
| B2-MOB-30 | P2 | FR-22 | §8c List | Status chips (All, Draft, Active, Completed, Cancelled) and "load more" with 25+ projects (web helper creates them) | chips filter; more rows load; no duplicates | Android, iOS |
| B2-MOB-31 | P1 | NFR-06 | §8c last line | Airplane mode on each screen (list, wizard, project page, service page, add service) | network message with Retry, no crash, data returns after Retry | Android, iOS |
| B2-MOB-32 | P1 | FR-69, FR-71 | §8c all | Run B2-MOB-07..29 screens in Arabic and English; look at RTL, digits, status labels, dates | mirrored layout, Western digits (0-9) in Arabic, all labels translated (the 12 service and 4 project statuses), no cut-off text on a 360 dp phone | Android, iOS |

## Result record (the client fills one row per case and platform)

| Case | Platform + device + OS | Language | Result (pass / fail / not run) | Bug or note (screenshot name) | Date |
|---|---|---|---|---|---|
| B2-MOB-01 | | | not run | | |
| (one row per case, same IDs as above; copy this file into `docs/testing/b2-runs/mobile-<date>.md` and fill it) | | | | | |

Not available in the B2 mobile app (do not report as bugs): freelancer and admin screens (web only), messages, deliveries, revisions, rating, push notifications (B3/B4),
a hand-over offer (B3), map pin and "my own design" upload in the web add-service dialog.
