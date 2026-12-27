# UAT 11 – Client on the mobile app (UAT-CM-01..81) (p8 M6 t3)

For the client, on the Flutter app (**Android and iOS**), in **English and Arabic**. The app has never been run on a device
yet, so this is also its first real check. Web steps: `10-client-web.md`. The long technical sheet with all 99 checks is
`docs/testing/b5-mobile-checklist.md`; this file is the shorter UAT version of it.

## 1. Before you start

1. Build and install the app on the Mac with `src/mobile/README.md` §1–§8c (ask the team if a step fails; send the error text).
   First step **UAT-CM-01** records the build.
2. The app talks to staging, `http://<server>:5300`. The phone/simulator must reach the server. Codes (email/SMS) are files
   in `%LOCALAPPDATA%\Platform\dev-outbox` on the **server** (`email`, `sms`). Open the newest file and read the `code`.
3. Accounts: `uat-client-en@dsr.local` (English), `uat-client-ar@dsr.local` (Arabic, 3 demo projects), and a **new** account
   `uat-mnew-<today>@dsr.local` for sign-up and **account deletion** (never delete a uat- account). Passwords: only in
   `%LOCALAPPDATA%\dsr\uat\uat-accounts.md`; never copy them. Mobile OTP: make up a new Saudi number `05` + 8 digits.
4. A **helper** (web, `uat-admin@dsr.local` and `uat-designer@dsr.local`) plays admin and freelancer. Steps marked **[Helper]**.
5. Columns: **Lang** EN / AR / EN+AR (twice) and **Device** (do on Android **and** iOS unless stated). Mark **P/F** for each
   device, or write **N** (not run). Not possible yet, mark **N**: Google/Apple sign-in, push messages (need Firebase/Apple setup),
   IBM Plex fonts.
6. Failure report: step id, device and OS, language, what you did, what you saw, screenshot. Send it to the PM.

## 2. Install, onboarding, sign-up, sign-in

| ID | Lang | Do this | Expected | And. | iOS | Note |
|---|---|---|---|---|---|---|
| UAT-CM-01 | – | Build, install, open the app. Write device, OS and app build in the sheet at the end. | App opens with no error. | | | |
| UAT-CM-02 | AR | Fresh install. Swipe the 3 onboarding slides. Use the language switch on a slide. | Arabic, right to left, khatam pictures, **Skip** on slides 1–2. | | | |
| UAT-CM-03 | EN+AR | Look at the last slide. | **Skip** is hidden. Main button **Create account**, and a text link **Sign in**. | | | |
| UAT-CM-04 | EN | Pick English on onboarding, then sign in with an Arabic account. | The app stays English (last choice wins). | | | |
| UAT-CM-05 | AR | Reopen the app after onboarding. | Onboarding does not show again; sign-in screen, Arabic. | | | |
| UAT-CM-06 | EN+AR | Switch English / العربية on the sign-in screen, close the app fully, reopen. | Direction flips; the choice is kept. | | | |
| UAT-CM-07 | EN | Sign in: leave empty; then `abc` as email. | Messages under the fields. Nothing sent. | | | |
| UAT-CM-08 | EN | Wrong password. | "Email or password is incorrect". Fields are kept. | | | |
| UAT-CM-09 | EN+AR | Right password for `uat-client-en` (or `-ar`). | **Home** with a greeting; 5 tabs; digits 0-9. | | | |
| UAT-CM-10 | EN | Swipe the app away and reopen. | Opens straight on Home (still signed in). | | | |
| UAT-CM-11 | EN | **Account → Sign out**, then reopen the app. | Sign-in screen; it stays there. | | | |
| UAT-CM-12 | EN | Sign in with the **admin** or **freelancer** email (ask the helper for it). | "This app is for clients…". No data shown. | | | |
| UAT-CM-13 | EN | Stop the server connection (ask helper to stop the API **or** use a wrong Wi-Fi), try to sign in. | "Can't reach the server". The app does not crash. | | | |
| UAT-CM-14 | EN | Sign up: empty form, different passwords, a staff email, then valid data with the new email and consent. | Field messages; staff email refused without naming the role; valid goes to **Verify email**. | | | |
| UAT-CM-15 | EN | Verify email: wrong code, **Resend** (wait 60 s), right code from the newest `email` file; also try **Later**. | Wrong: message; Resend: waiting time; right: Home; Later: Home with a reminder card. | | | |
| UAT-CM-16 | EN | Sign in with **Mobile**: new number, wrong code, then the right code from the `sms` file. | New number creates a client. Wrong code refused. Digits 0-9. Sign in again with the same number opens the same account. | | | |
| UAT-CM-17 | EN | **Forgot password**: send the link, use the token from the `email` file, set a new password. | New password works. An old signed-in session ends. An old link says expired. | | | |
| UAT-CM-18 | EN | Google and Apple buttons. | Disabled with a note (providers not set up). Write **N**. | | | |

## 3. Account, language, deletion

| ID | Lang | Do this | Expected | And. | iOS | Note |
|---|---|---|---|---|---|---|
| UAT-CM-19 | EN+AR | **Account** tab: change name and language, restart the app. | Saved. The language of the account follows your last pick. | | | |
| UAT-CM-20 | EN | Turn on airplane mode on each Account screen and press save. | A network message; what you typed stays. | | | |
| UAT-CM-21 | EN | **Delete account** with the **new** account: tick the box, wrong password, then right password. | Wrong refused. Right: back to sign-in; sign-in afterwards **fails**. | | | |
| UAT-CM-22 | EN | Try **Delete account** with `uat-client-ar` (it has an active service). Stop at the message. | "Can't be deleted now" while a service is active. Account stays. | | | |
| UAT-CM-23 | EN | **[Helper]** (admin) deactivates the new test account on the web, you pull to refresh while signed in, then try to sign in. | App returns to sign-in; the sign-in text says the account is deactivated. After reactivation sign-in works. | | | |

## 4. Projects and services

Use `uat-client-en` for EN, `uat-client-ar` for AR. Name test projects `UAT-`.

| ID | Lang | Do this | Expected | And. | iOS | Note |
|---|---|---|---|---|---|---|
| UAT-CM-24 | EN | **Projects** tab with no project. Pull down to refresh. | Empty message and **New project**. | | | |
| UAT-CM-25 | EN+AR | Wizard step 1: **Next** with empty title; then a title. | Title message; with a title a **Draft** exists. | | | |
| UAT-CM-26 | EN+AR | Steps 2–4: add/remove spaces; budget from **50000** to **20000**. | Budget message; **Next** saves each step. | | | |
| UAT-CM-27 | EN | **Save and exit** on step 3; reopen from the list. | "Draft – tap to continue", values kept. | | | |
| UAT-CM-28 | EN | Airplane mode, **Next**, then back on. | Message, data kept, no second draft. | | | |
| UAT-CM-29 | EN | Step 5: add a PDF and a photo. Then an `.exe`, a file over 50 MB, `qa-eicar.txt`. | PDF and photo listed (also on the web). The others refused. | | | |
| UAT-CM-30 | EN | Add `https://example.com/x`, then `http://example.com`. | https added; http refused. | | | |
| UAT-CM-31 | EN | Step 6: no service; the same service twice; an implementation with no design or link; then submit. | Cannot continue with none; a second tap un-selects; **Submit** sends you back to the step that needs a design. | | | |
| UAT-CM-32 | EN+AR | Submit a design (D-01) and a linked implementation (I-01). | Project **Active**; **Submitted** and **Waiting for design**. | | | |
| UAT-CM-33 | EN | Project page. | Details, services, references, timeline. **No freelancer name** and no assignment rows. | | | |
| UAT-CM-34 | EN | **[Helper]** assigns the design to `uat-designer`; refresh. Then the designer accepts; refresh. | First "Waiting for the freelancer" with no name; after acceptance the name shows, **In progress**, revisions 0 of 3. | | | |
| UAT-CM-35 | EN | **[Helper]** another freelancer declines a different offer; refresh. | Your service is back to **Submitted**, no hint of the decline. | | | |
| UAT-CM-36 | EN | Cancel a Submitted service: 9 characters, then 10. | 9 refused; 10 accepted; **Cancelled**. | | | |
| UAT-CM-37 | EN | Cancel a design with a waiting implementation. | Warning; "Cancel all"; no "unlink"; both **Cancelled**. | | | |
| UAT-CM-38 | EN | Open an **In progress** service. | No cancel button. | | | |
| UAT-CM-39 | EN | **Add service** to an Active project. | Asks to confirm; **Submitted** at once; one already chosen is disabled. | | | |
| UAT-CM-40 | EN | Delete a draft: **No**, then **Yes**. | No keeps it; Yes deletes it. Active projects have no delete. | | | |
| UAT-CM-41 | AR | Do the project list, wizard, project page and statuses in Arabic. | Mirrored, digits 0-9, all statuses in Arabic, no cut text on a small phone. | | | |

## 5. Delivery, revisions, hand-over, rating

| ID | Lang | Do this | Expected | And. | iOS | Note |
|---|---|---|---|---|---|---|
| UAT-CM-42 | EN | **[Helper]** (designer) asks a question. Open the service. | Question card and answer box. | | | |
| UAT-CM-43 | EN | Reply empty, then with text; try in airplane mode once. | Empty refused; sent once; back to **In progress**; offline keeps the text and sends one answer only. | | | |
| UAT-CM-44 | EN | **[Helper]** delivers round 1 (link + file). | **Delivered**; rounds newest first with files and links. | | | |
| UAT-CM-45 | EN | Tap a link; tap a file; try the link offline. | The browser opens and back keeps the page; the file opens or downloads; offline shows a friendly error. | | | |
| UAT-CM-46 | EN | **Request changes** with 5 characters, then with a clear reason. | 5 refused (10–1000); valid: **Revision**, revisions left minus one. | | | |
| UAT-CM-47 | EN | Do 3 revisions in total (helper delivers each time). | At 0 left there is no "ask for changes"; **Accept** still works. | | | |
| UAT-CM-48 | EN+AR | **Accept delivery** (AR: demo UAT 3). | **Completed**. | | | |
| UAT-CM-49 | EN | Look for rating. | One rating (1–5 stars, optional comment) can be left, then only a "rated" note; **no** stars or averages are shown back. Freelancers see no rating. | | | |
| UAT-CM-50 | EN | **[Helper]** designer accepts the hand-over offer. Open the waiting implementation. | **Approve** → **In progress**. The freelancer name was hidden before they accepted. | | | |
| UAT-CM-51 | EN | Decline a hand-over with 5 characters, then a clear reason. | Short refused; valid accepted; leaves the list. | | | |
| UAT-CM-52 | EN | Three hand-overs waiting: **Approve all**. One of them was already approved on the web. | One batch; that card shows its own error, the others are approved. | | | |
| UAT-CM-53 | EN | Approve two, decline one. | Each service on its own; only the decline needs a reason. | | | |
| UAT-CM-54 | EN | **[Helper]** delivers the implementation; **Accept delivery**. | **Completed**; project **Completed** when all services are done. | | | |
| UAT-CM-55 | AR | Do the delivery and hand-over screens in Arabic. | Mirrored, complete texts, digits 0-9, no overflow. | | | |

## 6. Chat, notifications, dashboard, search

| ID | Lang | Do this | Expected | And. | iOS | Note |
|---|---|---|---|---|---|---|
| UAT-CM-56 | EN | **Messages** tab, open a chat. | History, newest at the bottom, "Live". | | | |
| UAT-CM-57 | EN | **[Helper]** sends a message while the chat is open. | Arrives in seconds, once. | | | |
| UAT-CM-58 | EN | Airplane mode 20 s while the helper sends, then back on. | The missed message appears after reconnect. | | | |
| UAT-CM-59 | EN | Send text; empty; 4001 characters. | Text sent; the other two refused. | | | |
| UAT-CM-60 | EN | Attach 2 files and send; try 12. | 2 sent; at most 10. | | | |
| UAT-CM-61 | EN | Tap an attachment you received. | It opens. | | | |
| UAT-CM-62 | EN | **[Helper]** (admin) hides a message. | "Hidden by the platform team". | | | |
| UAT-CM-63 | EN | Open the chat of a Completed or Cancelled project. | Still open and writable. | | | |
| UAT-CM-64 | EN | Unread badges on the tab and rows. | Shown; cleared after you open the chat. | | | |
| UAT-CM-65 | EN | A workflow event (helper delivers). | The **Notifications** badge goes up live. Tap it: read, badge minus one, right service opens (a chat notification opens the chat). | | | |
| UAT-CM-66 | EN | **Mark all read**; **Unread** filter. | Badge 0; filter empty. | | | |
| UAT-CM-67 | EN | Preferences: chat and reminders off, leave and return. | Kept; workflow notification is locked on. | | | |
| UAT-CM-68 | EN+AR | **Home** tiles and **Projects** search/chips. | Numbers match the web; tiles open a filtered list; a search with no result shows a message. | | | |
| UAT-CM-69 | AR | Chat, notifications and Home in Arabic on a small phone. | Right to left, digits 0-9, nothing cut. | | | |
| UAT-CM-70 | EN | Push messages (sign in, allow, tap one; sign out). | Needs Firebase: write **N**. | | | |

(The column "And." means **Android**; "iOS" is the iPhone/iPad. Put P, F or N in each.)

## 7. Screen reader on the phone and big text

**VoiceOver (iPhone)**: Settings → Accessibility → VoiceOver (or triple-press the side button). Swipe right/left to move, double-tap to act.
**TalkBack (Android)**: Settings → Accessibility → TalkBack. Swipe right/left to move, double-tap to act. Turn each off at the end.

| ID | Lang | Do this | Expected | And. | iOS | Note |
|---|---|---|---|---|---|---|
| UAT-CM-71 | EN | Screen reader on, open the sign-in screen and swipe through it. | Every field says its name ("Email, text field"), buttons say what they do, the title is read. | | | |
| UAT-CM-72 | EN+AR | Submit an empty form. | The error message is spoken and the wrong field is marked. | | | |
| UAT-CM-73 | EN | **Home** and **Projects**. | Tabs say their name and "selected"; project cards read title, status and number of unread messages. | | | |
| UAT-CM-74 | EN | Wizard: move through the fields, chips and **Next**. | Every control has a name; no unnamed "button"; no trap. | | | |
| UAT-CM-75 | EN | A service page. | Status is read as text; **Request changes**, **Accept**, **Approve** have clear names. | | | |
| UAT-CM-76 | EN | Open a confirm box (cancel, delete account). | Spoken as a dialog; focus stays inside until closed. | | | |
| UAT-CM-77 | EN | **Chat**: receive a message. | It is announced or readable in order, with sender and time. | | | |
| UAT-CM-78 | EN | The **Notifications** badge. | Read with its number ("3 unread"). | | | |
| UAT-CM-79 | AR | Repeat 71 and 73 with the screen reader in Arabic. | Right-to-left reading order; labels read. Write **N** if no Arabic voice. | | | |
| UAT-CM-80 | EN+AR | Phone font size to **130% / largest**, open Home, wizard step 1, a service, chat. | No cut text or overlapping; the **Submit/Send** buttons stay reachable with the keyboard open. | | | |
| UAT-CM-81 | EN | A small phone (about 360 dp wide), a large phone, a tablet. | No overflow; layouts sensible. | | | |

## 8. Result record

| Device / OS | App build | Tester | Date | P | F | N | Notes |
|---|---|---|---|---|---|---|---|
| | | | | | | | |
| | | | | | | | |

Known limits: Google/Apple sign-in, push and fonts (**N** for now). Sign-off is done in the UAT sign-off document (M6).
