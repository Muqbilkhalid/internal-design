# B3 test cases, part 3: mobile manual checklist (B3-MOB-01..22), for the client's Mac

Back to [b3-test-cases.md](../b3-test-cases.md). **Nobody on this server can run these**: no Flutter SDK, emulator or simulator here. The B3 mobile code (p6 M4) has **never been compiled**; the first run may show build or analyze errors: report them as the result of B3-MOB-01. Until the client reports a result a case is **not run**, never "pass"; the release sign-off treats this file as an open item.

## How to run

1. Follow [`src/mobile/README.md`](../../../../src/mobile/README.md) §1-§7 (setup, `flutter pub get`, `analyze`, `test`, run with `--dart-define-from-file=env/dev.android.json` or `env/dev.ios.json`) and the B3 lines of **§8** (new dependency `url_launcher`: `flutter pub get`; Android needs an https `<queries>` entry once the platform folders exist, p6 M4 R2).
2. The API runs with dev data. The QA Tester prepares, on the web and the API, a client `qa-p6m5-mobile-<stamp>` with services in these states: AWAITING_CLIENT (question open), DELIVERED with a link and a file (revisions left 3), DELIVERED with 0 revisions left, COMPLETED and not rated, COMPLETED and rated, three PENDING_CLIENT_APPROVAL hand-overs (same project) and one more in another project. Passwords are chosen by the tester and never written in the repository.
3. Run each case in **Arabic (RTL)** and **English (LTR)**; small phone (about 360 dp), large phone, tablet if available; Android and iOS (write exact device and OS). Environment: dev only.
4. The "web helper" steps (a freelancer delivers, asks, or sees the service) are done by the QA Tester in a browser.

## Cases

| ID | P | Ref | Case: steps | Expected | Platform |
|---|---|---|---|---|---|
| B3-MOB-01 | P1 | NFR-09 | `flutter pub get`, `analyze`, `test`, run, sign in | no errors; the B3 tests (`delivery_api`, `service_delivery`, `handover_page`, `b3_routes`, `app_localizations`) pass; app opens | Android, iOS |
| B3-MOB-02 | P1 | T-11, T-12 | Open a service in AWAITING_CLIENT | the question card shows the question and time; an answer form is visible | Android, iOS |
| B3-MOB-03 | P1 | T-12 | Send an empty answer, then a real one | empty refused under the field; real one sent; service returns to IN_PROGRESS; the question shows as answered | Android, iOS |
| B3-MOB-04 | P2 | NFR-06 | Reply with airplane mode on, then off, tap again | network message, text kept; one answer only after retry | Android, iOS |
| B3-MOB-05 | P1 | FR-37 | Open a DELIVERED service | rounds list newest first; each round shows files and links; no draft round | Android, iOS |
| B3-MOB-06 | P1 | FR-37 | Tap a link deliverable | the phone browser opens the link (url_launcher); coming back keeps the page | Android, iOS |
| B3-MOB-07 | P1 | FR-37 | Tap a file deliverable | the file opens or downloads through the download link; no crash | Android, iOS |
| B3-MOB-08 | P2 | FR-37 | Link whose app/browser is missing (airplane mode) | a friendly error, no crash | Android, iOS |
| B3-MOB-09 | P1 | T-16 | Tap **Accept delivery**, confirm | status COMPLETED; actions disappear; rating card appears | Android, iOS |
| B3-MOB-10 | P1 | T-14 | Tap **Ask for changes**, send a 5-char reason | refused (10-1000) | Android, iOS |
| B3-MOB-11 | P1 | T-14 | Ask for changes with a valid reason | status REVISION; revisions left decreases by 1; web helper sees the reason | Android, iOS |
| B3-MOB-12 | P1 | BR-14 | Open the service with 0 revisions left | the ask-for-changes button is not offered (or shows the limit message); accept still works | Android, iOS |
| B3-MOB-13 | P1 | FR-40 | On a COMPLETED service, rate 5 stars with a comment | a "rated" note shows; the rating card is gone; rating again is not possible | Android, iOS |
| B3-MOB-14 | P2 | FR-40 | Rate with no comment, then reopen the app | accepted; "rated" note persists | Android, iOS |
| B3-MOB-15 | P1 | T-09 | Open the hand-over page with one pending hand-over; **Approve** | one call; service IN_PROGRESS; list updates | Android, iOS |
| B3-MOB-16 | P1 | T-10 | **Decline** with a 5-char reason, then a valid one | short refused before sending; valid one accepted; the service leaves the list (back to the queue) | Android, iOS |
| B3-MOB-17 | P1 | T-09 | Project with 3 pending hand-overs: select all, **Approve all** | one batch call; each card shows its result; all three IN_PROGRESS | Android, iOS |
| B3-MOB-18 | P1 | T-09 | Batch where one item was already approved by the web helper | that card shows its own error, the others approved (not all-or-nothing) | Android, iOS |
| B3-MOB-19 | P2 | T-09 | Mix: approve two, decline one in the same visit | each handled per service; reasons required for the decline only | Android, iOS |
| B3-MOB-20 | P1 | BR | Check every B3 screen as the **client** and search for the freelancer's name on a hand-over before they accept | name hidden while PENDING_ACCEPTANCE; visible from PENDING_CLIENT_APPROVAL | Android, iOS |
| B3-MOB-21 | P1 | decision | The mobile app is for clients only; sign in with a freelancer account | refused or no freelancer screens; **no rating UI for the freelancer** anywhere | Android, iOS |
| B3-MOB-22 | P1 | NFR | Arabic (RTL) pass of all screens above | layouts mirrored, Arabic texts complete (no key names), Western digits, no overflow on 360 dp | Android, iOS |

## Result record (the client fills in)

| Case | Device and OS | Language | Result (pass / fail / not run) | Notes or screenshot |
|---|---|---|---|---|
| B3-MOB-01 | | | not run | |
| B3-MOB-02..22 | | AR / EN | not run | |

Report fails with the case id, device, OS and a screenshot or the analyze output; the QA Tester files them as bugs with severity.
