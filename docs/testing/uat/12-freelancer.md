# UAT 12 – Freelancer on the web (UAT-FW-01..60) (p8 M6 t4)

For the client, running alone on local staging. Same rules as `10-client-web.md` §1–§2 (read them first): do the action,
compare with "Expected", write **Pass** or **Fail** and a note or bug id. Admin steps: `13-admin.md`. Client steps: `10-client-web*.md`.

## 1. Before you start

1. Staging up: http://localhost:5301 (health: http://localhost:5300/health/live). If it is down, ask the team
   (`pwsh scripts/deploy-web.ps1 -Environment staging -StartOnly`). Use Chrome or Edge.
2. Accounts (emails only; **passwords are only in `%LOCALAPPDATA%\dsr\uat\uat-accounts.md`**, never copy them):

| Account | Use it for |
|---|---|
| `uat-designer@dsr.local` (Arabic; Designer + Implementer, all 16 services, Riyadh + Jeddah) | main run, hand-over, AR run |
| `uat-implementer@dsr.local` (English; Implementer only, I-01..I-08) | offers, EN run, "no hand-over" check |
| a **new** freelancer invited by the admin in UAT-FW-01 (`uat-newfl-<today>@dsr.local`) | invitation and first password |

3. **Helper**: a team member (or you, in a second private window) plays the **admin** (`uat-admin@dsr.local`, needs the email code,
   see `13-admin.md` §1) and the **client** (`uat-client-en@dsr.local`). Steps marked **[Admin]** / **[Client]**.
4. Codes and invitation links are files in `%LOCALAPPDATA%\Platform\dev-outbox\email` (newest file with the address; fields
   `code`, `token`; invitation link `…/auth/invitation?token=…`). See `01-setup.md` §3.
5. Prepare data first (a **[Client]** and **[Admin]** step list): the client `uat-client-en` creates a project `UAT-FL-1` with design
   **D-01** and implementation **I-01** linked to it, and a second project `UAT-FL-2` with design **D-02** only; the admin sends
   both. Ask the helper to say "ready".
6. Lang column: **EN** do in English, **AR** do in Arabic (right to left), **EN+AR** twice. Failures: step id, language, browser,
   what you did, what you saw, screenshot; send to the PM. No passwords in notes.

## 2. Invitation and sign-in

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-FW-01 | EN | **[Admin]** invites `uat-newfl-<today>@dsr.local` as Designer with 2 cities and 2 services (see `13-admin.md` AW-20). | An invitation file appears in dev-outbox `email`. | | |
| UAT-FW-02 | EN | Open the link from the file (`…/auth/invitation?token=…`). | A page "Set your password" with two password fields and the two consent boxes (it does not show your name or email). | | |
| UAT-FW-03 | EN+AR | Enter a short password, then different confirmation, then a good one (8+ characters). | Messages for short and different; the good one works and signs you in or sends you to sign-in. | | |
| UAT-FW-04 | EN | Open the same link again, tick both boxes, enter a password and press **Activate account**. | The form opens again (the API checks the link only after you press Activate). After Activate the page says **"Invitation already used – This invitation has already been used – please sign in"** (AR: «تم استخدام هذه الدعوة من قبل – يرجى تسجيل الدخول») with a **Sign in** button that opens the sign-in page. No password form is shown after that, and the word "expired" never appears. A made-up or old (re-sent) link still says "This invitation has expired". The old link never works twice. | | |
| UAT-FW-05 | EN | Sign in as the new freelancer. | You reach the **freelancer** Home ("Freelancer home" with the offer and work tiles; not a client page). The page does not show your name; the account page does. | | |
| UAT-FW-06 | EN | Sign in with a wrong password. | "Email or password is incorrect". | | |
| UAT-FW-07 | AR | Sign in as `uat-designer@dsr.local`. | Arabic, right to left; digits 0-9. | | |
| UAT-FW-08 | EN+AR | Switch language with the button. Reload. | Choice kept. Nothing left in the other language. | | |
| UAT-FW-09 | EN | Type a client page, e.g. `/projects/new` or `/admin`, in the address. | Sent away or "not allowed". | | |
| UAT-FW-10 | EN | Forgot password for `uat-implementer`: use the newest `email` file. | New password works. (Do it once; ask the helper to reset if you are locked out.) | | |

## 3. Profile

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-FW-11 | EN | Open **Account** (header link). | Name, email, mobile, language and linked sign-in accounts. Cities, services and work roles are **not** shown to the freelancer (the admin sees them). | | |
| UAT-FW-12 | EN | Change your name and save; leave it empty and save. | Saved; empty refused. | | |
| UAT-FW-13 | EN | Look for **Delete account**. | A freelancer has **no** self-delete. Only an admin deactivates (see `13-admin.md`). | | |
| UAT-FW-14 | EN | **[Admin]** deactivates `uat-newfl`. You press any link or refresh. | You are sent to sign-in; signing in says the account is deactivated. After reactivation sign-in works. | | |

## 4. Offers: accept and decline

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-FW-15 | EN | **[Admin]** assigns `UAT-FL-1` D-01 to `uat-designer`; and `UAT-FL-2` D-02 to `uat-implementer`... (the implementer cannot hold a design: the assign list must **not** offer them D-02). | The admin's list for D-02 shows only designers. `uat-implementer` is not offered. | | |
| UAT-FW-16 | AR | `uat-designer`: **Offers**. | The offer shows: title, services, client's city and details, budget; **the client's name is not needed**. Status "Pending acceptance". Bell +1. | | |
| UAT-FW-17 | EN+AR | Open the offer, press **Decline**; enter 5 characters, then an empty reason, press **Decline** in the box. | The box stays open; rule shown: write between 10 and 1,000 characters. | | |
| UAT-FW-18 | AR | **Accept offer** for D-01. | Status **In progress**. It moves from **Offers** to **My work**. | | |
| UAT-FW-19 | EN | **[Admin]** assigns D-02 to `uat-designer` (second offer). Decline with a reason of 10+ characters. | Offer gone from your list. **[Client]** sees the service back at **Submitted** with no hint of the decline. | | |
| UAT-FW-20 | EN | **[Client]** looks at the service while the offer is still pending. | Your **name is hidden** from the client until you accept; after you accept it shows. | | |
| UAT-FW-21 | EN | Try to accept the same offer twice (two tabs). | The second try says it is not available any more. No error page. | | |

## 5. Working a service: questions, delivery, revisions

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-FW-22 | EN | **My work** → D-01 → **Ask a question** (empty, then real text). | Empty refused. Sent; status **Awaiting client**. **[Client]** sees the question. | | |
| UAT-FW-23 | EN | **[Client]** replies. | You get a notification; status back to **In progress**; the answer is shown. | | |
| UAT-FW-24 | EN+AR | **Add link** (fields "Link (https://)" and "Title") `https://example.com/x`; then `http://example.com`; then add a PDF; then a `.exe`. | https and PDF added; http and exe refused. | | |
| UAT-FW-25 | EN | Add a **PDF** bigger than 50 MB; then the test file `qa-eicar.pdf` (a `.txt` is refused anyway, because the type is not allowed). | Both refused ("the file is larger than 50 MB" / "This file type is not allowed" or the scanner message). | | |
| UAT-FW-26 | EN+AR | **Deliver** (round 1) with a note. Confirm. | Status **Delivered**. Round 1 is listed. **[Client]** is told "waiting for your review". | | |
| UAT-FW-27 | EN | Try to deliver with nothing added. | Refused: add a file or link first. | | |
| UAT-FW-28 | EN | **[Client]** requests a revision with a reason. | Status **Revision**. The client's comment is shown. The bell count goes up (by 1 or more: other notifications may arrive too). | | |
| UAT-FW-29 | EN | Add a new link, **Deliver** round 2. | The list shows **round 2 first**. | | |
| UAT-FW-30 | EN | **[Client]** requests revisions until the limit (3). | After 3 the client can only accept. If you deliver again, it still works (round 4 after an admin gave extra). | | |
| UAT-FW-31 | EN | **[Client]** accepts the delivery. | Design **Completed**. | | |
| UAT-FW-32 | EN | Look for any rating, stars or average on every page (My work, service, Home, Account). | **No rating is visible anywhere** for a freelancer. | | |

## 6. Hand-over and implementation (use `uat-designer`)

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-FW-33 | AR | After FW-31, open **Offers**. | The linked implementation I-01 is offered **automatically** (no admin action). Status "Pending acceptance". | | |
| UAT-FW-34 | AR | **Accept**. | Status **Pending client approval**. Not in progress yet. | | |
| UAT-FW-35 | EN | **[Client]** declines the hand-over with a reason. | The service leaves your list and its page says "Not found"; the admin must assign it again (status Submitted). The reason is **not** shown to you on the service page (read it in your notification, if any). | | |
| UAT-FW-36 | EN | Repeat the hand-over (**[Client]** approves this time). | **In progress** in **My work**. | | |
| UAT-FW-37 | EN | Add a link or a site picture, **Deliver**. **[Client]** accepts. | Implementation **Completed**. | | |
| UAT-FW-38 | EN | Do the same flow with `uat-implementer` (an Implementer only). **[Admin]** assigns an implementation (own-design project) to them. | Offer, accept, deliver work. **No** automatic hand-over appears for an implementer-only freelancer. | | |
| UAT-FW-39 | EN | **[Admin]** presses **Put on hold** on a service with a reason; then **Resume**. | You see "On hold" with the reason; you cannot deliver while on hold; after resume you can. | | |
| UAT-FW-40 | EN | **[Admin]** **Reassigns** the service to another freelancer. | You keep **read-only** access to **your own** rounds; the buttons (deliver, ask) are gone; chat opens but the box says "you can read but not write". **Known: UAT-07 (S2)**: the service page says "Not found" instead of showing your rounds; write what you see, do not log it again. | | |
| UAT-FW-41 | EN | **[Admin]** cancels a service with a reason. | Status **Cancelled**; the reason is shown to you. | | |
| UAT-FW-42 | EN | Open a service you **declined** earlier. | You cannot open it, nor its chat. | | |

## 7. Chat, notifications, dashboard

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-FW-43 | EN | Project **Chat**: send text; empty; 4001 characters. | Text sent; empty refused; the box stops at 4,000 characters (a longer text is cut, not sent whole). | | |
| UAT-FW-44 | EN | Attach 2 files; then 12. | 2 sent; max 10. A file from a link of **another** project cannot be opened. | | |
| UAT-FW-45 | EN | **[Client]** sends a message while your chat is open. | Arrives in seconds, once, with the client's name; unread badge on the list while it is closed. | | |
| UAT-FW-46 | EN | **[Admin]** hides one of your messages with a reason. | Chat shows "message hidden by the platform team". | | |
| UAT-FW-47 | AR | Chat in Arabic. | Right to left, digits 0-9, nothing cut. | | |
| UAT-FW-48 | EN+AR | Bell ("Notifications, N unread") and **Notifications**: open one, **Mark all as read**. | Opens the right page; count down; all read → 0. | | |
| UAT-FW-49 | EN | **Account → Notifications**: turn chat email off, save, reload; try to turn workflow off. | Chat choice kept; workflow cannot be turned off. | | |
| UAT-FW-50 | EN+AR | **Home**: offers to answer, active work, waiting on the client, completed, unread messages. Click a tile. | Counts match; the tile opens a filtered list. | | |

## 8. Keyboard, 200% zoom, NVDA (see also `10d-client-web-accessibility.md`)

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-FW-51 | EN+AR | Sign in with the keyboard; first **Tab** is a "skip to content" link; a clear outline on every stop. | Works; order follows reading order (right to left in AR). | | |
| UAT-FW-52 | EN | **Offers** → decline box by keyboard; Tab inside; **Esc**. | Focus goes in, stays in, and returns to the button on close. | | |
| UAT-FW-53 | EN | Add a file to a delivery with the keyboard only; **Deliver** with Enter. | Works; no trap; the confirm box has the same focus rules. | | |
| UAT-FW-54 | EN+AR | Zoom the browser to **200%** (Ctrl +): sign-in, Home, Offers, a service, Chat. | No cut text, no overlap; buttons reachable. Reset with Ctrl+0. | | |
| UAT-FW-55 | EN | NVDA (Ctrl+Alt+N): sign-in page. | Title, heading, each field with its label are read. Errors are announced. | | |
| UAT-FW-56 | EN | NVDA: **Offers** and a service. | Status read as text; buttons named ("Accept offer", "Deliver"); rounds readable in order. | | |
| UAT-FW-57 | EN | NVDA: open the decline and deliver dialogs. | Read as dialog with title; Esc closes. | | |
| UAT-FW-58 | EN | NVDA: **Chat** with a new message and the bell. | New message and unread count announced calmly, no repeated noise. | | |
| UAT-FW-59 | AR | NVDA with an Arabic voice on Offers. | Right to left reading order; labels read. Write **Not run** if no voice. | | |
| UAT-FW-60 | EN | Sign out. | Back to sign-in; the back button does not show your pages. | | |

## 9. Result sheet

| Part | Pass | Fail | Not run | Date | Browser |
|---|---|---|---|---|---|
| UAT-FW-01..60 | | | | | |

Sign-off is in the UAT sign-off document (M6).
