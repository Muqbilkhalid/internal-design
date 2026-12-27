# UAT 10a – Client web: account (UAT-CW-01..24)

**Wording check (QA dry run t11):** sign-up has no "confirm password" field (CW-03: only email invalid and the password rule show) and needs
both the terms and the privacy tick; the staff-email message is "This email is already registered. Sign in instead"; after the email code an
**Email verified** page shows, click **Continue** to reach Home (CW-07); mobile entry is **Continue with mobile number**; asking for a second
code for the same number within about a minute answers "Too many attempts" (wait a minute in CW-15); the delete dialog has a password field only
(no "I understand" tick; CW-24); the language buttons are **العربية** / **English**.

Read `10-client-web.md` §1–§2 first. Result columns: **P/F** = Pass or Fail; **Note** = comment or bug id.

## A. Sign-up with email (new account)

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-CW-01 | EN | Open http://localhost:5301 (private window). | Sign-in page in the chosen language, with email, password, mobile, "Create account" and "Forgot password". | | |
| UAT-CW-02 | EN | Click **Create account**. Press the submit button with everything empty. | Messages under each empty field. Nothing is sent. | | |
| UAT-CW-03 | EN | Enter `abc` as email, a short password, different text in "confirm password". | Messages: email not valid, password rule, passwords do not match. | | |
| UAT-CW-04 | EN | Enter the email of a staff account (`uat-admin@dsr.local`) with a good password and consent. | Refused with a general message. It does **not** say the email belongs to the admin. | | |
| UAT-CW-05 | EN | Enter a new email `uat-new-<today>@dsr.local`, name, a good password (8+ characters), tick the consent, submit. | Account created. Page asks you to **verify your email**. | | |
| UAT-CW-06 | EN | Open the newest `email` file for your address in dev-outbox. Type a **wrong** code first. | Message "code is wrong". You stay on the page. | | |
| UAT-CW-07 | EN | Click **Resend**, wait for the 60-second wait to finish, then type the new code from the newest file. | Wait time shown on the button. Right code: email verified, you reach the client Home page. | | |
| UAT-CW-08 | EN | Sign out (menu), then sign in again with the new email and password. | You reach Home. The page shows your name. | | |
| UAT-CW-09 | EN | Sign in with a **wrong password**. | "Email or password is incorrect". The email stays in the field. | | |
| UAT-CW-10 | EN | Click **Forgot password**, enter your email, then read the newest `email` file (password reset). Use the link or code to set a new password. | New password works. The old password no longer works. | | |
| UAT-CW-11 | EN | Use an old or already-used reset link a second time. | Message that the link is expired or not valid. | | |

## B. Sign-up and sign-in with mobile (code by SMS)

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-CW-12 | EN | On the sign-in page choose **Mobile**. Enter a new Saudi number you make up (`05` + 8 digits, write it down). Click **Send code**. | Message that a code was sent. A 6-digit box appears. | | |
| UAT-CW-13 | EN | Type a **wrong** code. | Message "wrong code". You can try again. | | |
| UAT-CW-14 | EN | Open the newest file in dev-outbox `sms` for that number. Type the `code`. | A **new client account** is created and you reach Home. Digits show as 0-9. | | |
| UAT-CW-15 | EN | Sign out. Sign in again with the same number and a new code. | You reach the same account (no second account). | | |
| UAT-CW-16 | EN | Google and Apple buttons. | Not available yet (providers not set up): the buttons are disabled or show a note. Write **Not run**. | | |

## C. Language and profile

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-CW-17 | EN+AR | On the sign-in page click the language button. Reload the page. | Page switches English ↔ العربية; Arabic is right to left; the choice is kept after reload. | | |
| UAT-CW-18 | AR | Sign in as `uat-client-ar@dsr.local`. Look at Home, the menu and the buttons. | Everything is Arabic and mirrored. Digits are 0-9. No English text left over, no cut-off words. | | |
| UAT-CW-19 | EN | Sign in as `uat-client-en@dsr.local`. Open **Account** (profile). Change your **name** and **language** to Arabic, save. Sign out and in again. | Saved. The page opens in Arabic (the language you picked last wins). Change it back to English. | | |
| UAT-CW-20 | EN+AR | Account: leave the name empty, save. | Field message. Nothing saved. | | |
| UAT-CW-21 | EN | Account: **Linked logins** (Google/Apple). | Listed. Linking is not available yet. Write **Not run** if disabled. | | |
| UAT-CW-22 | EN | Sign in as `uat-admin@dsr.local` or `uat-designer@dsr.local` on the **client** web sign-in. (Ask the helper; this is a wrong-role check.) | The person lands in their own area (admin/freelancer screens). A client typing an admin address (e.g. `/admin`) is sent away or sees "not allowed". | | |

## D. Account deletion (only the **new** account from CW-05)

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-CW-23 | EN | Sign in as the new account. **Account → Delete account**. Click the button, then **Cancel**. | A box opens with a warning. Cancel closes it and nothing changes. | | |
| UAT-CW-24 | EN | Open it again, tick "I understand", type the **wrong** password, confirm. Then type the right password, confirm. | Wrong password refused. Right password: you are signed out. Signing in again **fails**. Your name and email no longer show anywhere. | | |

Also check once (any language): a client who has an **active** service cannot delete the account. Sign in as
`uat-client-ar@dsr.local`, open **Delete account** and confirm → message "cannot be deleted now" (do **not** delete a uat- account;
stop at the message and cancel).

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-CW-24b | AR | As above with `uat-client-ar` (Arabic). | Message that the account cannot be deleted while a service is active. The account stays. | | |

> Wording check (t14, 2026-12-23): CW-07: after "Email verified" press the **Continue link**. CW-08: the name is on the Account page, not Home. CW-17: a clean browser starts in Arabic; the switch is kept after reload. Ran Pass in AR and EN.
