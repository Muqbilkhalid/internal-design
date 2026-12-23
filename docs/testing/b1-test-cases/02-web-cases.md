# B1 test cases, part 2: web (B1-WEB-xx, Arabic and English)

Back to [b1-test-cases.md](../b1-test-cases.md). Routes are those of `src/web/src/app/routes.tsx`: `/auth/sign-in`,
`sign-up`, `sign-up/email`, `otp`, `otp/verify`, `forgot-password`, `complete-profile`, `verify-email`, `mfa`,
`reset-password`, `invitation`; areas `/client`, `/freelancer`, `/admin` (`freelancers`, `freelancers/new`, `freelancers/:id`,
`clients`, `clients/:id`, `admins`, `catalog`, `lookups`, `audit-log`); account page of the signed-in area.
Env: **D** dev `:5180`, **S** staging `:5301`.

**Mode** (what is needed to run it):
- **B** = needs a **real browser** (visual, RTL mirroring, focus, typing, dialogs). Run in Chrome on this server; Edge, Firefox
  and Safari are in `manual-checklist.md` for the client (cannot be run here: mark "not run").
- **H** = can be checked at **HTTP level** (fetch the HTML or call the API through the web origin / Vite proxy, `verify:signin`
  style script or Vitest live test). No visual judgement needed.

Run every B case **twice, in Arabic (RTL) and English (LTR)**, unless it says "one language". Pass means: correct text, no
untranslated key shown (e.g. `auth.signIn.title`), `<html lang dir>` follows the language, Western digits (0-9), nothing cut
or overlapping at **360 px** (small phone), **768 px** (tablet) and **1366 px** (desktop). Codes and links: outbox, see
the contents page. Accounts `qa-p3m6-*`. Result before execution: not run.

## 1. Sign-up, sign-in, verification (FR-01, FR-02, FR-03, FR-05)

| ID | P | Ref | Mode | Case: steps | Expected | Env |
|---|---|---|---|---|---|---|
| B1-WEB-01 | P1 | FR-01, FR-11 | B | `/auth/sign-up` then `sign-up/email`: submit empty; invalid email; short password; password mismatch; without the terms and privacy tick; valid data | field messages in the page language, nothing sent for invalid input, consent message shown; valid sign-up lands on the verify-email prompt, signed in as client | D,S |
| B1-WEB-02 | P1 | FR-06, FR-09 | B | = **SMK-34**: freelancer (created by admin, invitation accepted) signs in at `/auth/sign-in` | lands on `/freelancer`; no admin or client menus | D,S |
| B1-WEB-03 | P1 | FR-01 | B | Open the link of the verification email (`/auth/verify-email?token=`); then an invalid and an already used link | success page and `/me` verified; invalid or used link: clear message and a way to request a new one | D |
| B1-WEB-04 | P1 | FR-01 | B | Verify by typing the 6-digit code; wrong code; "Resend" | wrong code message, field kept; Resend disabled with a 60 s countdown; "Later" keeps the user signed in with a reminder | D,S |
| B1-WEB-05 | P1 | FR-01 | B | Sign-in form: empty; invalid email; wrong password; right password | field messages; "email or password is incorrect" (AR/EN) without saying which; fields keep their values; right password goes to the role's area | D,S |
| B1-WEB-06 | P1 | FR-01, FR-09 | B | Signed in: reload the page; open a new tab; sign out; press Back; reload | session survives reload (cookie refresh, no sign-in screen); after sign-out Back and reload show sign-in, not protected content | D,S |
| B1-WEB-07 | P1 | FR-02 | B | `/auth/otp`: mobile `05xxxxxxxx` and `+9665xxxxxxxx`; then `/auth/otp/verify` with the SMS code; new number: "I'm new here" with name and consent | code screen shows the masked number and a countdown; existing number lands in its area; new number needs name and consent | D,S |
| B1-WEB-08 | P1 | FR-02, NFR-04 | B | OTP errors: invalid mobile; wrong code; expired code (wait 5 min); Resend before 60 s | clear message for each; no crash; Resend waits; field keeps focus | D |
| B1-WEB-09 | P3 | FR-02, FR-70 | B | Type the mobile and code with Arabic-Indic digits (٠-٩) | accepted as Western digits or a clear message; record which | D |
| B1-WEB-10 | P1 | FR-05, BR-01 | B | Sign up by email with `admin@dsr.local` and with the freelancer's email | "already registered" message; **does not reveal the role**; no account created | D,S |
| B1-WEB-11 | P2 | FR-03 | B | Sign-in and sign-up pages: Google and Apple buttons | present; with no provider IDs configured they are disabled or hidden with a "not set up" note, no console error, no crash | D,S |
| B1-WEB-12 | P1 | FR-03 | B | Real Google and Apple sign-in on the web, new and existing accounts, consent on `complete-profile` | **not run**: needs the client's Firebase and Apple projects (`auth-providers-setup.md`). Result "not run" is reported, not "pass" | none |
| B1-WEB-13 | P2 | FR-03 | H | Open `/auth/complete-profile` anonymous | redirected to sign-in (no form without a provider session) | D,S |

## 2. Account, language, linking, export, delete (FR-04, FR-10, FR-11)

| ID | P | Ref | Mode | Case: steps | Expected | Env |
|---|---|---|---|---|---|---|
| B1-WEB-14 | P1 | FR-11, FR-69 | H | Fresh browser (no stored language): fetch `$WEB/` and open `/auth/sign-in` | `<html lang="ar" dir="rtl">`, Arabic labels (= SMK-30) | D,S |
| B1-WEB-15 | P1 | FR-11 | B | Signed in: language switch AR to EN to AR on the account page; reload; sign out and in; `GET /me` | direction flips at once; choice survives reload; server value `AR`/`EN` changes; on the sign-in screen the switch only changes the browser | D,S |
| B1-WEB-16 | P2 | FR-04 | B | Account page "Linked logins": list, link Google/Apple, unlink, unlink the last method | list matches `/me/logins`; unlink asks to re-authenticate; the last method is refused with a message (`last_sign_in_method`); link steps **not run** without provider IDs | D |
| B1-WEB-17 | P2 | FR-10 | B | Account page: profile name save (valid, empty, too long) | saved or field message, in both languages | D,S |
| B1-WEB-18 | P2 | FR-10 | B | "Download my data" | JSON file downloaded with the 6 keys; no tokens or hashes | D,S |
| B1-WEB-19 | P1 | FR-10 | B | Delete account: needs the confirmation tick and password dialog; wrong password; right password | wrong password message, nothing deleted; success returns to sign-in, tokens and cookie gone, sign-in with that account fails | D,S |
| B1-WEB-20 | P2 | FR-10 | B | Delete for an OTP-only account (SMS code re-authentication); no confirmed mobile | success with the code; no mobile shows `no_confirmed_mobile` text | D |
| B1-WEB-21 | P1 | FR-10 | B | Freelancer and admin account pages | no "Delete account" action (admin deactivates them) | D,S |
| B1-WEB-22 | P1 | FR-10 | B | Client with a service in IN_PROGRESS / AWAITING_CLIENT / DELIVERED / REVISION tries to delete | "cannot be deleted now" text. **Carry-over to B2** (needs projects); today only check the text exists in both locale files | D |

## 3. Invitation, password reset, admin MFA (FR-06, FR-07, FR-08, FR-09)

| ID | P | Ref | Mode | Case: steps | Expected | Env |
|---|---|---|---|---|---|---|
| B1-WEB-23 | P1 | FR-06 | B | Open `/auth/invitation?token=` from the Arabic invitation email: password and confirmation (mismatch, weak, valid); open the same link again; open with no token | valid sets the password and signs in to `/freelancer`; reused or missing token: clear message and "ask the admin to resend"; no stack trace | D,S |
| B1-WEB-24 | P2 | FR-06, FR-08 | B | Admin invited by an admin accepts the invitation, signs in | after the password step the MFA screen appears; lands on `/admin` after the code | D |
| B1-WEB-25 | P1 | FR-07 | B | `/auth/forgot-password` with a known and an unknown email; open the emailed reset link (`/auth/reset-password?token=`); new password; old link again | same neutral confirmation for both emails; reset then sign-in with the new password; old and expired links show the message and a way to request a new one | D,S |
| B1-WEB-26 | P1 | FR-08 | B | Admin sign-in: password, `/auth/mfa` screen, wrong code, Resend, right code | masked target shown; wrong code message, field kept; Resend waits; right code lands on `/admin` | D,S |
| B1-WEB-27 | P1 | FR-08 | B | After the MFA sign-in reload any `/admin` page; open a second tab | stays signed in (refresh keeps MFA); no second code asked | D,S |
| B1-WEB-28 | P1 | FR-09 | B | = **SMK-35/36** role guards: client opens `/admin` and `/freelancer`; freelancer opens `/admin` and `/client`; admin opens `/client` and `/freelancer`; anonymous opens each | never shows the other role's screen: redirect to own area or an access-denied page; anonymous goes to sign-in | D,S |
| B1-WEB-29 | P2 | FR-09 | B | Anonymous deep link `/admin/catalog`, sign in as admin | lands on `/admin/catalog` (return-to) or the admin home; record which | D |
| B1-WEB-30 | P1 | FR-16 | B | Deactivated client, freelancer and admin sign in on the web | message "account deactivated, contact the admin" (AR/EN), not "wrong password"; no session | D,S |

## 4. Admin screens (FR-12..FR-21, BR-01, BR-22)

| ID | P | Ref | Mode | Case: steps | Expected | Env |
|---|---|---|---|---|---|---|
| B1-WEB-31 | P1 | FR-17 | B | `/admin/freelancers`: columns (name, roles, services, cities, open workload, rating, status), each filter, search (Arabic and English), paging, empty result, clear filters | list matches the API; filters combine; empty state text; rating shows "-" before any rating; INVITED / ACTIVE / DEACTIVATED chips translated | D,S |
| B1-WEB-32 | P1 | FR-12 | B | `/admin/freelancers/new`: submit empty; each field invalid; Designer role with implementation services; valid | field messages; the service picker follows the role (`service_role_mismatch` shown if forced); valid creates the freelancer as INVITED and shows a success message | D,S |
| B1-WEB-33 | P1 | FR-12, BR-01 | B | Create with an existing client's email, then mobile; duplicates of a freelancer | the message appears at the email or mobile field (409 `email_already_registered`, `mobile_already_registered`), not a generic error; form data kept | D,S |
| B1-WEB-34 | P1 | FR-13 | B | `/admin/freelancers/:id`: change roles, services, cities and save; reload; edit only the name and save | changes persist; **the bio is kept** when other fields are edited (PUT is a full replace, the UI must send everything); a failed save keeps the form | D,S |
| B1-WEB-35 | P1 | FR-13, FR-16 | B | Deactivate with and without a reason (confirmation dialog), then reactivate | status chip and available actions change; the user cannot sign in while deactivated | D,S |
| B1-WEB-36 | P1 | BR-22 | H | The BR-22 message (`freelancer_has_active_assignments`) exists in the AR and EN locale files and is mapped on the deactivate dialog (grep + Vitest). **Carry-over to B2** for the live case (no assignments can be created yet) | key present in both languages and mapped; live check deferred | D |
| B1-WEB-37 | P1 | FR-17 | B | "Resend invitation": on an INVITED freelancer; on an ACTIVE one; click twice quickly | action only for INVITED; success message once (button disabled while sending); old link stops working | D,S |
| B1-WEB-38 | P1 | FR-14 | B | `/admin/admins`: invite, resend, deactivate, reactivate; own row; duplicate email | own row has no Deactivate button (hidden; the API answers 409 `cannot_deactivate_self` if called); duplicate shows 409 message | D,S |
| B1-WEB-39 | P1 | FR-15, FR-16 | B | `/admin/clients`: search, status filter, `clients/:id`, deactivate and reactivate with confirmation | list and detail match the API; no password or token fields; the deactivated client cannot sign in (WEB-30) | D,S |
| B1-WEB-40 | P1 | FR-18, FR-19, FR-20, FR-71 | B | `/admin/catalog`: 16 services, filters type and active; create (design, implementation with Required and Optional); edit; the code field after creation; duplicate code and Arabic name; stop and reactivate with confirmation | 16 rows with AR and EN names in the page language; "needs a design first" only for implementation; code read-only after creation; duplicate messages at the field; stopped rows marked and filterable | D,S |
| B1-WEB-41 | P1 | FR-21 | B | `/admin/lookups`: 4 lists (property types, styles, space types, cities): create, edit, deactivate, reactivate, duplicate | each list shows AR and EN names, deactivated items marked; duplicate and locked-code messages; changes visible in `GET /lookups/{type}` | D,S |
| B1-WEB-42 | P2 | AUD-06, AUD-08 | B | `/admin/audit-log`: filters, paging, open a row with before/after; personal fields | newest first; before/after readable in both languages; email, mobile, name, bio shown `***`; only admin can open it (WEB-28) | D,S |

## 5. Cross-cutting: layout, network, storage (FR-69, FR-70, NFR-03, NFR-10)

| ID | P | Ref | Mode | Case: steps | Expected | Env |
|---|---|---|---|---|---|---|
| B1-WEB-43 | P2 | FR-69, FR-70 | B | RTL and layout sweep of every B1 screen above in Arabic at 360, 768, 1366 px: alignment, back/close side, icon direction, table horizontal scroll, dialogs, focus order with Tab, visible focus, Western digits, long Arabic names | mirrored correctly, no overlap or cut text, dialogs closable with Esc, tables usable on a phone; other browsers (Edge, Firefox, Safari) go to `manual-checklist.md` | D,S |
| B1-WEB-44 | P2 | NFR-03, NFR-06 | B | (a) API stopped while signing in, creating a freelancer and opening a list; (b) throttle "Slow 3G" and submit forms twice quickly; (c) DevTools storage: local and session storage, cookie `rt` flags; (d) wait for the 15-minute access token to expire while on a page | (a) "cannot reach the server" message and a retry, no blank page; (b) the submit button is disabled while sending, one record only; (c) no access or refresh token in local/session storage, `rt` HttpOnly + Secure + SameSite=Strict (the Secure flag may block the cookie on plain http dev: record); (d) silent refresh, or a clear sign-in message | D,S |
