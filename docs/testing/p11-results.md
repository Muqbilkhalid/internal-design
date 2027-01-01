# p11 M3 t3 – Browser checks on staging (AR + EN)

Date 2026-12-31. Playwright, Chromium headless, staging web :5301 / API :5300. Spec:
`src/web/e2e/p11/sms-settings-locks.spec.ts` (12 serial cases per language). Run:
`npm run e2e:staging -- e2e/p11 --project en|ar`.

**Result of the final runs: EN 12/12 passed (3.5 min), AR 12/12 passed (3.4 min). No product bug found.**
This covers groups A, B and C together (the spec runs them in one go), so nothing is left for B/C except what is under "Not covered".

## Results per check

| # | Check | EN | AR |
|---|---|---|---|
| 1a | Settings page loads with the saved values, credentials = "Set", balance shown (value 10), no raw keys, no Arabic-Indic digits, live preview follows the code length (EN + AR preview) | pass | pass |
| 1b | Client-side errors with no request sent: template without `{code}`, code length 12 (out of range). Invalid email is caught by the **server** (400 mapped to the field), not in the browser; settings unchanged | pass | pass |
| 1c | Save a harmless change (support email) → success toast → reload shows it → API confirms → restore | pass | pass |
| 1d | 409 conflict with two browser contexts: A saves, B saves → conflict banner, A's value kept, Reload clears the banner and shows A's value | pass | pass |
| 2 | Client: `GET /admin/settings/sms` 403 (anonymous 401); route `/admin/settings/sms` shows no form and redirects to `/client` | pass | pass |
| 3a | Clients list: "Locked until …" badge + Unlock button; Lock filter Locked / Not locked / All; unlocked client has no badge | pass | pass |
| 3b | Client page: lock block (title, reason, locked at, locked until, reason text translated) | pass | pass |
| 3c | Unlock from the list: confirm dialog → toast → badge and button gone → API `isLocked=false` → sign-in works again with no lock text | pass | pass |
| 4a | Password sign-in of a locked client: "account locked" text, "locked until", support email as `mailto:`; a wrong password does NOT reveal the lock | pass | pass |
| 4b | Email-verification screen: a wrong code on a locked account shows `otp_attempts_exceeded` (by design, no lock text); a new code IS sent to a locked account and its right code shows the lock message with `mailto:` | pass | pass |
| 5a | `otp_attempts_exceeded` on email verification in the UI: 3 wrong codes → message, field cleared, Resend available, account not locked after one failed code | pass | pass |
| 5b | `otp_attempts_exceeded` on admin MFA, with a dedicated test admin (never the shared admin) | pass | pass |

Locking path used (through the API): sign-up (unverified), then 3 times a verification code with 3 wrong tries each
(a new code between them). The third failed code locks the account (verified: API `isLocked=true`, sign-in 403 `account_locked`).

## Observations (not bugs)
- Invalid support email is validated by the server only; the field error still shows correctly (AR + EN).
- A wrong email code for a locked account answers "too many wrong attempts", not the lock text; the lock text appears with
  the right code. This matches `EmailAccountService.cs` lines 78 and 105 (a wrong code does not prove the mailbox).
- During my first runs a test-code bug (resend detected the old code) made 2 locking attempts fail; fixed in the spec, not a product issue.

## Not covered / not run
- "Send test SMS" and phone codes: never touched (hard rule).
- Google/Apple sign-in locked message: no browser test (provider scripts), unit-tested by the web team.
- Re-auth dialog and SMS verify lock text: not run in the browser (SMS = real provider).

## Settings before / after
Before (read from the API at the start of every run) and after (read again, compared field by field in `afterAll`):
provider Msegat, sender `auth-mseg`, both templates `Pin Code is: {code}`, code length 4, wrong tries 3, failed codes 3,
lock 1440 min, support email `support@masar-tech.io`. After every run: "already original". Final state = original.
Only the support email was changed (to `qa-p11m3-<lng>@dsr.local`, `qa-p11m3-a/b-<lng>@dsr.local`) and restored. Snapshot (no secrets):
`workspace/p11m3-original-settings.json`. Audit/emails for these changes exist (admin "settings changed" emails in the dev outbox).

## Accounts created (`@dsr.local`, staging)
Per run, three clients `qa-p11m3-plain-<run>-1`, `qa-p11m3-attempts-<run>-2`, `qa-p11m3-locked-<run>-3`, plus one test admin
`qa-p11m3-admin-<run>-N` (deactivated at the end; only in runs that reached 5b).
Runs: `1awkh`, `1ehyq`, `1ju3s`, `1qdcq`, `1wt3f` (EN; earlier ones were partial runs) and `237c6` (AR). Locked users from
partial runs may still be locked (24 h); all `qa-p11m3-*` belong in the go-live cleanup. The admin password of
`admin@dsr.local` on staging was reset by the runner each run (existing `e2e.mjs` behaviour).

## State
No Playwright browser, runner or report server is running (all runs exited; contexts closed in the spec). Staging was not started or stopped.
Delete by hand: `src/web/test-results/` (gitignored) is fine to keep; nothing else created outside `e2e/p11/` and this file.


## t8 – web phone regression (C-4) — 2027-01-01

Staging web :5301 / API :5300 on the **dev SMS sender** (codes from the dev outbox, no real SMS), Chromium, AR (RTL) + EN.
Spec: `src/web/e2e/p11/phone-4digit-lock.spec.ts`. Only throwaway fake phones `05000001xx` with their own phone-only accounts
(no `uat-client-en`, no real number). Each check used a new number; the spec waits 62 s where a second code for the same number is needed.

| Check | EN | AR |
|---|---|---|
| 1 Phone sign-in (sign-up + second sign-in) with the 4-digit code: field maxlength 4, helper "4-digit", 3-digit code refused in the browser with no request, Western digits, no raw keys | pass | pass |
| 2 Re-auth dialog by phone code (delete account): 4-digit code, field maxlength 4, one wrong try shows an error, right code deletes and signs out | pass | pass |
| 3 Three wrong tries on one code -> `otp_attempts_exceeded` text, field + Verify disabled, Resend enabled; after 60 s Resend gives a new code that signs in | pass | pass |
| 4 Three failed codes in a row -> account locked: message with `mailto:support@masar-tech.io` and until-date (Western digits, correct dir), admin view says locked, admin `POST /users/{id}/unlock` -> sign-in works | pass | pass |

Observations (not bugs):
- After the 3rd failed code, Resend still says "a new code was sent" but **no SMS is sent** to a locked account (no user enumeration). The lock message shows when a code is entered and Verify is pressed (any 4 digits), matching "lock message only after the first sign-in step".
- First attempts failed only because of test assumptions (second code inside 60 s; lock expected at Resend; reused fake number). Spec fixed; free numbers are now chosen through admin search.
- Bugs: none.
- Left behind: throwaway phone-only clients `05000001xx` on staging (check 2 accounts were deleted by the test). Two accounts from the failed first attempts of check 4 stay locked for 24 h (fake numbers, harmless). Go-live cleanup should remove them.
- Runner stopped; no browser or dev server left. Staging API + web untouched (TL switches SMS back to Msegat).
