# B1 test cases, part 3: mobile manual checklist (B1-MOB-xx), for the client

Back to [b1-test-cases.md](../b1-test-cases.md). **Nobody on this server can run these**: there is no Flutter SDK, emulator
or simulator here (decision 2026-12-19; M4 and M5 are code only and have never been compiled). The client (or the QA
Tester over SSH if the MacBook is set up, not set up yet) runs them on **an Android emulator or phone and an iOS simulator or
phone**, and records the result per line. Until a result is reported every case is **not run**, never "pass". The release sign-off
treats this part as an open item, not as covered.

## How to run

1. Set up the app and the API exactly as in [`src/mobile/README.md`](../../../src/mobile/README.md): §1 prerequisites, §2 first-time
   project setup (`flutter create`, dev-only cleartext settings), §3 configuration, §4 `flutter pub get` / `analyze` / `test`,
   §5 start the API and set the test passwords, §6 run the app with `--dart-define-from-file=env/dev.android.json` or
   `env/dev.ios.json`, §7 test builds.
2. Checklists to follow: **§8** (M4 shell: 12 lines) and **§8b "Checklist for the new screens"** (M5 account screens: 11 lines). The
   cases below number those lines, add the requirement they check and the expected result. If a line is unclear, README wins and
   please tell the Tech Lead.
3. Codes (email verification, SMS OTP, password reset) come from the dev outbox on the machine that runs the API:
   `%LOCALAPPDATA%\Platform\dev-outbox` (`email\`, `sms\`). If the API runs on the client's machine, that is the folder on that machine.
4. Test accounts: prefix `qa-p3m6-` (email `qa-p3m6-client-<stamp>@test.local`, any made-up `+9665` mobile). Passwords are your own choice and are
   not written into any file in the repository.
5. Run each case in **Arabic (RTL)** and **English (LTR)**; devices: a small phone (about 360 dp wide), a large phone, a tablet if
   available; Android 2 versions and iOS 2 versions if possible (write the exact device and OS in the record). Environment:
   **dev only** (local staging has no mobile build).

## Cases

| ID | P | Ref | README line | Case: steps | Expected | Platform |
|---|---|---|---|---|---|---|
| B1-MOB-01 | P1 | NFR-09 | §1-§7 | Create the platform folders, `flutter pub get`, `flutter analyze`, `flutter test`, build a debug APK / iOS simulator build | no errors; analyze and tests pass (send the output if not); app installs and starts | Android, iOS |
| B1-MOB-02 | P1 | FR-11, FR-69 | §8 Start | First launch | short loading screen, then sign-in in **Arabic, right to left** (labels start at the right) | Android, iOS |
| B1-MOB-03 | P1 | FR-11 | §8 Language | "English" then "العربية" on sign-in; fully close and reopen | switches direction each time; the choice survives a restart | Android, iOS |
| B1-MOB-04 | P1 | FR-01 | §8 Validation | Empty form; `abc` as email | both field messages; "valid email" message; nothing sent | Android, iOS |
| B1-MOB-05 | P1 | FR-01 | §8 Bad password | Wrong password | "The email or password is incorrect." (Arabic text too); fields stay filled | Android, iOS |
| B1-MOB-06 | P1 | FR-01, FR-09 | §8 Sign in | Correct password of `qa-p3m6` client | Home with a greeting by name and "No projects yet" | Android, iOS |
| B1-MOB-07 | P2 | FR-69, FR-70 | §8 Home, Western digits, Tabs | Switch AR/EN on Home; look at the 5 tabs (Home, Projects, Messages, Notifications, Account); any number | greeting, empty state and tab names change and the layout mirrors; 0-9 digits also in Arabic; 4 tabs show "Coming soon" | Android, iOS |
| B1-MOB-08 | P1 | FR-01 | §8 Session restore | Swipe the app away and reopen | goes straight to Home | Android, iOS |
| B1-MOB-09 | P1 | FR-01 | §8 Sign-out | Logout icon on Home, then reopen | returns to sign-in and stays there | Android, iOS |
| B1-MOB-10 | P1 | FR-09, BR-01 | §8 Wrong role, §8b Sign in by email | Sign in with `admin@dsr.local` and with a `qa-p3m6` freelancer | "This app is for clients; please use the web app." (Arabic too), sign-out button, no tabs; no client data is shown | Android, iOS |
| B1-MOB-11 | P2 | NFR-06 | §8 Offline | Stop the API, try to sign in | "Can't reach the server..." message, no crash | Android, iOS |
| B1-MOB-12 | P1 | FR-01, FR-02, FR-03 | §8b Sign-in screen | Open sign-in | email form, "Sign in with mobile", Google, Apple (iOS only), "Forgot password?", "Create a new account"; with empty provider IDs the Google and Apple buttons are disabled with the "Not set up in this build yet" note | Android, iOS |
| B1-MOB-13 | P1 | FR-01, FR-05 | §8b Sign-up | Empty submit; password mismatch; valid data; then sign up with the admin's and a freelancer's email | field errors and the consent message; valid lands on **Verify email**; admin and freelancer emails are refused without telling the role (BR-01) | Android, iOS |
| B1-MOB-14 | P1 | FR-03 | §8b Google and Apple | **Needs the client's Firebase and Apple projects** (`auth-providers-setup.md`, README §8b Google and Apple steps): existing account signs in; new account asks name and consent; cancel does nothing; unlink and second account refusal | works as described; until the IDs exist the result is **not run** | Android (Google), iOS (Google, Apple) |
| B1-MOB-15 | P1 | FR-01 | §8b Verify email | Code from the email outbox; wrong code; "Resend"; "Later" | right code to Home; wrong code message; Resend waits 60 s; "Later" shows a reminder card on Home that reopens the screen | Android, iOS |
| B1-MOB-16 | P1 | FR-02, NFR-04 | §8b Mobile OTP | `05xxxxxxxx` accepted; code from the SMS outbox; new number: "I'm new here" with name and consent; wrong code | signs in; new number creates a client; wrong code message; digits stay Western | Android, iOS |
| B1-MOB-17 | P1 | FR-07 | §8b Forgot password | Request, paste the token from the email outbox, set a new password, sign in with it; old session; an expired token | new password works; the old session ends; expired token shows the message | Android, iOS |
| B1-MOB-18 | P2 | FR-11 | §8b Account tab | Save the name; switch the language on the Account tab; then switch it on the sign-in screen | name saves; direction flips at once and `GET /api/v1/me` shows `AR`/`EN`; on the sign-in screen only the device changes | Android, iOS |
| B1-MOB-19 | P2 | FR-04 | §8b Linked logins | Link Google/Apple (when IDs exist); second account of the same provider; unlink (password or SMS code asked); unlink the last method | "already linked" refusal for a second account; unlink asks to re-authenticate; the last method is refused | Android, iOS |
| B1-MOB-20 | P1 | FR-10 | §8b Delete account | Needs the tick and re-authentication; wrong password; success; sign in again; a client with a service in progress | success returns to sign-in, tokens gone, sign-in fails; "can't be deleted now" for an active service (**carry-over to B2**: no projects yet) | Android, iOS |
| B1-MOB-21 | P2 | NFR-06 | §8b Airplane mode | Airplane mode on each screen of §8b | network message, no crash, forms keep their input | Android, iOS |
| B1-MOB-22 | P2 | FR-16 | (new) | The admin deactivates the `qa-p3m6` client (web), then the app is used: sign in and, while signed in, pull to refresh | sign-in refused with a clear "account deactivated" text, not "wrong password"; the signed-in app returns to sign-in | Android, iOS |
| B1-MOB-23 | P3 | FR-69 | README §8b Fonts | Look at Arabic and Latin text | IBM Plex TTF files are **not bundled yet** (`assets/fonts/README.md`): the platform font is used; no tofu squares, no cut text. Record only; not a defect until the fonts are added | Android, iOS |
| B1-MOB-24 | P2 | FR-69, NFR-10 | (new) | Layout on a small phone (360 dp), a large phone, a tablet; system font size at 130% | no overflow or clipped text in sign-in, sign-up, verify, OTP, account screens in Arabic; the keyboard does not hide the submit button | Android, iOS |

## Result record (the client fills it, or sends it to the Tech Lead)

| Device and OS | Case id | Language | Pass / fail / not run | Note, screenshot name |
|---|---|---|---|---|
| | | | | |

Failures become bugs `BUG-n` with the case id, device, OS, app build and steps (severity per `test-plan/03-entry-exit-severity.md`).
