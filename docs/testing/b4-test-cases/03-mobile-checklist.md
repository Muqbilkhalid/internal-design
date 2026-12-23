# B4 test cases, part 3: mobile manual checklist (B4-MOB-01..20), for the client's Mac

Same rules as [the B3 checklist](../b3-test-cases/03-mobile-checklist.md): nobody on the server can run these; the B4 mobile code (p7 M5) has **never been compiled**. A case is **not run** until the client reports a result. Run each in **Arabic (RTL)** and **English**, Android and iOS. Use `README.md` §8d. Chat and push cases need a web helper (a freelancer or admin in a browser) and a client with a submitted project.

| ID | P | Ref | Case: steps | Expected | Platform |
|---|---|---|---|---|---|
| B4-MOB-01 | P1 | NFR-09 | `flutter pub get`, `analyze`, `test`, run | no errors; tests in `test/features/b4/`, `projects_list_test`, `app_localizations_test` pass | Android, iOS |
| B4-MOB-02 | P1 | FR-53 | Messages tab, open a project chat | history shown, newest at the bottom; "Live" shows in the bar | Android, iOS |
| B4-MOB-03 | P1 | FR-56 | Web helper sends a message while the chat is open | it appears within seconds, once; no refresh needed | Android, iOS |
| B4-MOB-04 | P1 | FR-56 | Airplane mode on 20 s, off; helper sends meanwhile | after reconnect the missed message appears | Android, iOS |
| B4-MOB-05 | P1 | FR-53 | Send text; send an empty message; send 4001 characters | text sent; empty and too long refused with a message | Android, iOS |
| B4-MOB-06 | P1 | FR-54 | Attach 2 files and send; attach 12 files | sent with files; at most 10 kept with a message; the helper can open the files | Android, iOS |
| B4-MOB-07 | P2 | FR-54 | Tap an attachment received from the helper | file opens through the signed link; failure shows a message | Android, iOS |
| B4-MOB-08 | P1 | M1 rule | Admin hides a message | it becomes "hidden by the platform team" on the open chat | Android, iOS |
| B4-MOB-09 | P1 | M1 rule | Complete or cancel the project, open the chat | chat still open and writable for the client | Android, iOS |
| B4-MOB-10 | P1 | FR-57 | Helper sends a message; look at the tab bar | Messages badge and project row badge show the count; opening the chat clears it | Android, iOS |
| B4-MOB-11 | P1 | FR-58 | Trigger a workflow event (e.g. a delivery) | Notifications badge increases live; list shows it unread | Android, iOS |
| B4-MOB-12 | P1 | FR-58 | Tap a notification | marked read, badge decreases, opens the service (N-19 opens the chat) | Android, iOS |
| B4-MOB-13 | P2 | FR-58 | Mark all as read; Unread filter | badge 0; Unread filter empty | Android, iOS |
| B4-MOB-14 | P1 | FR-60 | Preferences: switch chat and reminders off, reload | kept; workflow row is locked on; failure restores the switch | Android, iOS |
| B4-MOB-15 | P1 | FR-68 | Home tab | counts, "Waiting for you", drafts, to rate and unread tiles match the web; tiles open projects or messages | Android, iOS |
| B4-MOB-16 | P1 | FR-65 | Projects: search a title, Past chip, Unread chip, status chips | list filters as chosen; empty result shows the filtered message | Android, iOS |
| B4-MOB-17 | P2 | G2 | A project with unread messages | badge and last message preview shown on the card | Android, iOS |
| B4-MOB-18 | P1 | push | With `PUSH_ENABLED=true` and Firebase set up: sign in, accept permission | device row exists on the server (`/me/devices`) | Android, iOS |
| B4-MOB-19 | P1 | push | Send a push; tap it with the app in foreground, background and closed | foreground refreshes counters; background and closed open the right screen | Android, iOS |
| B4-MOB-20 | P1 | decision 2026-12-22 | Sign out, then send a push to that account | token deleted on sign-out; no push arrives on the device | Android, iOS |
| B4-MOB-21 | P2 | RTL | All new screens in Arabic | RTL layout, Western digits, no overflow at 360 dp | Android, iOS |
