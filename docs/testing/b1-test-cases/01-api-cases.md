# B1 test cases, part 1: API (B1-API-xx)

Back to [b1-test-cases.md](../b1-test-cases.md) (conventions, QA prefix `qa-p3m6-`, outbox, clean-up). Black-box HTTP
calls with a script (`Invoke-WebRequest`), problem+json errors have a `code`. Env: **D** dev, **S** staging. **IT** = verified by
running the named xUnit test (data or token that no endpoint can produce). Result for every case before execution: not run.
Step shorthand: `ADM` = admin token (after the MFA code), `CLI` / `FRL` = qa-p3m6 client / freelancer token, `ANON` = no token.

## 1. Email sign-up and sign-in (FR-01)

| ID | P | Ref | Case: steps | Expected | Env |
|---|---|---|---|---|---|
| B1-API-01 | P1 | FR-01 | `POST /auth/register/email` {email, password, clientType `web`, preferredLanguage, acceptTerms, acceptPrivacy, termsVersion, privacyVersion} | 201; access token in body; **no** refresh token in body; cookie `rt` HttpOnly, Secure, SameSite=Strict, Path=/api/v1/auth. `GET /me`: roles exactly `["Client"]`, status ACTIVE, emailVerified false | D,S |
| B1-API-02 | P1 | FR-01 | Same with `clientType` `mobile` | 201; refresh token in body, no cookie | D,S |
| B1-API-03 | P1 | FR-01 | Outbox `email-verification` for the new email; `POST /auth/verify-email` {email, code} | 200 emailVerified true; `/me` shows true | D,S |
| B1-API-04 | P2 | FR-01 | Verify with the `token` from the link instead of the code; then reuse the token | first 200; reuse 422 `invalid_or_expired_token` | D |
| B1-API-05 | P2 | FR-01 | Verify with a wrong code (`000000`), then with the right one | 422 `invalid_or_expired_code`, account stays unverified; right code 200 | D,S |
| B1-API-06 | P2 | FR-01 | `POST /auth/verify-email/resend` twice within 60 s, then after 60 s | second call refused with retry info; after 60 s new email; the first code no longer works | D |
| B1-API-07 | P1 | FR-01 | Register with: missing acceptTerms, acceptPrivacy false, invalid email, 3-char password, empty body | each 400 `validation_failed` with field errors; no user created (sign-in 401) | D,S |
| B1-API-08 | P1 | FR-01, FR-04 | Register the same email again, then in another letter case (`QA-P3M6-X@TEST.LOCAL`) | 409 `email_already_registered` both times | D,S |
| B1-API-09 | P1 | FR-01 | `POST /auth/login/email`: right password; wrong password; unknown email; unverified account | 200 with tokens; 401 `unauthenticated` for wrong and unknown (identical body, no user enumeration); unverified can sign in | D,S |
| B1-API-10 | P2 | FR-01, NFR-03 | 14 wrong sign-ins for one email in 60 s (after a 60 s pause) | first 10 are 401, then 429 with `Retry-After: 60`; a different email is not limited | D |
| B1-API-11 | P3 | FR-01 | Sign in with the email in upper case and with surrounding spaces | 200 (normalized) or a clear 400; record which | D |

## 2. Mobile number + OTP (FR-02, NFR-04)

| ID | P | Ref | Case: steps | Expected | Env |
|---|---|---|---|---|---|
| B1-API-12 | P1 | FR-02, FR-70 | `POST /auth/otp/request` {mobile, language} with `05xxxxxxxx`, `+9665xxxxxxxx`; invalid: `+1555...`, `04xxxxxxxx`, letters, empty | valid forms 202 and an `sms` file in the outbox (text in the requested language, "valid for 5 minutes"); invalid 400 | D,S |
| B1-API-13 | P1 | FR-02 | New number: `POST /auth/otp/verify` {mobile, code, fullName, consents} | 200 tokens; `/me` roles `["Client"]`, mobile confirmed, preferredLanguage as requested | D,S |
| B1-API-14 | P1 | FR-02 | New number without fullName or without consent | 400 `validation_failed`; no account created | D |
| B1-API-15 | P1 | FR-02, NFR-04 | Wrong code `000000`; right code used a second time; code older than 5 min (wait) | 422 `invalid_or_expired_code` each time | D,S |
| B1-API-16 | P2 | FR-02, NFR-04 | Five or more wrong attempts for one code; request codes quickly for one number | the code is invalidated or 429 (limits per SRS NFR-04, read at execution); the number can try again after the window | D |
| B1-API-17 | P1 | FR-02, FR-04 | Existing number signs in again (new code, no consent fields) | 200; same user id as in API-13, no second account | D,S |

## 3. Google and Apple (FR-03)

| ID | P | Ref | Case: steps | Expected | Env |
|---|---|---|---|---|---|
| B1-API-18 | P1 | FR-03 | `POST /auth/external/google` with a garbage, an expired and a wrong-audience `idToken` | 401 problem+json; no user created | D,S |
| B1-API-19 | P1 | FR-03 | `POST /auth/external/apple` with a garbage token, and a valid-format token with a wrong nonce | 401; no user created | D,S |
| B1-API-20 | P1 | FR-03 | **IT** `SignInMethodsApiTests` (Google first sign-in needs consent; iOS client id; bad signature; Apple nonce, audience, "hide my email" is its own identity) and `ExternalTokenVerifierTests` | all pass | D |
| B1-API-21 | P2 | FR-03, FR-04 | **IT** same class: verified email links to the existing account; an unverified provider email never links | pass | D |
| B1-API-22 | P1 | FR-03 | Real Google and Apple sign-in on web and mobile | **not run**: needs the client's Firebase/Apple project (`auth-providers-setup.md`); see B1-MOB-14, B1-WEB-12 | none |

## 4. One person, one account, linking (FR-04)

| ID | P | Ref | Case: steps | Expected | Env |
|---|---|---|---|---|---|
| B1-API-23 | P1 | FR-04 | `GET /me/logins`, then `DELETE /me/logins/google` without `X-Reauth-Token`, then with it on an account whose only method is Google/password | list shows methods; without token 403 `reauth_required`; removing the last method 422 `last_sign_in_method` | D,S |
| B1-API-24 | P2 | FR-04 | **IT** `External_logins_have_a_unique_index_on_user_and_provider`; psql on `dsr_dev`: index `uq_external_logins__user_provider` is UNIQUE (user_id, login_provider) | pass; one login per provider per user (P3M1-4) | D |
| B1-API-25 | P2 | FR-04 | Client A (OTP, no email) completes the profile with an email that belongs to client B (`PATCH /me/complete-profile`) | refused 409 `email_already_registered`; A and B unchanged (**assumption**: behaviour for this call is not in the contract, record actual) | D |

## 5. Self sign-up is always Client; BR-01 (FR-05, FR-06)

| ID | P | Ref | Case: steps | Expected | Env |
|---|---|---|---|---|---|
| B1-API-26 | P1 | FR-05, BR-01 | = SMK-17: register with `admin@dsr.local` | 409; admin still only `Admin`, no new user | D,S |
| B1-API-27 | P1 | FR-05, BR-01 | Register with the email of `qa-p3m6-freelancer` | 409; the freelancer still has only role Freelancer | D,S |
| B1-API-28 | P1 | FR-05, BR-01 | OTP sign-in with the freelancer's registered mobile (FR-06) | signs in the **freelancer** (`/me` roles `["Freelancer"]`, same user id); psql: no Client row with that mobile | D |
| B1-API-29 | P1 | FR-05 | Register with extra fields `"roles":["Admin"]`, `"role":"Freelancer"`, `"isAdmin":true` | extra fields ignored or 400; `/me` roles exactly `["Client"]` | D,S |
| B1-API-30 | P1 | BR-01 | Admin creates a freelancer with the email, then with the mobile, of the existing client | 409 `email_already_registered`; 409 `mobile_already_registered`; client unchanged | D,S |
| B1-API-31 | P2 | BR-01 | Admin invites an admin with the client's email; client registers with an invited-but-not-accepted freelancer email | 409 both | D |
| B1-API-32 | P1 | FR-06 | `POST /admin/freelancers` (valid body per `docs/api/openapi.json`, language AR) | 201 status `INVITED`, no password in the response; outbox invitation email in Arabic with link `{WebBaseUrl}/auth/invitation?token=` | D,S |
| B1-API-33 | P1 | FR-06 | `POST /auth/invitations/accept` {token, password}; again with the same token; weak password | 200 + tokens, status ACTIVE; reuse 422 `invalid_or_expired_token`; weak 400 | D,S |
| B1-API-34 | P1 | FR-06, FR-09 | = **SMK-11** freelancer sign-in: before accept; after accept | before 401; after 200, `/me` roles exactly `["Freelancer"]` | D,S |
| B1-API-35 | P2 | FR-06 | Freelancer signs in with OTP using the registered mobile | 200, same user id, role Freelancer | D |
| B1-API-36 | P2 | FR-06 | Invitation older than 7 days. **IT** `AdminUsersApiTests` (expiry); resent invitation invalidates the older link | pass; expired link 422 | D |
| B1-API-37 | P2 | FR-06, FR-14 | `POST /admin/admins` (invite), accept, then sign in | INVITED then ACTIVE; sign-in returns `mfaRequired` (see API-42) | D,S |

## 6. Password reset (FR-07)

| ID | P | Ref | Case: steps | Expected | Env |
|---|---|---|---|---|---|
| B1-API-38 | P1 | FR-07 | `POST /auth/password/forgot` for a known and an unknown email | both 202 with the same body; outbox `password-reset` file only for the known one | D,S |
| B1-API-39 | P1 | FR-07 | `POST /auth/password/reset` {token, newPassword} | 204; old password 401; new password 200; a refresh token issued before the reset gives 401 | D,S |
| B1-API-40 | P2 | FR-07 | Reuse the token; garbage token; weak new password | 422 `invalid_or_expired_token`; weak 400 | D |
| B1-API-41 | P2 | FR-07 | Forgot-password for an OTP-only account (no password) | 202 without error; no password-reset email or a clear rule; OTP sign-in still works | D |

## 7. Admin second factor (FR-08)

| ID | P | Ref | Case: steps | Expected | Env |
|---|---|---|---|---|---|
| B1-API-42 | P1 | FR-08 | Admin `POST /auth/login/email` (password) | 200 `{mfaRequired:true, mfaToken, channel, maskedTarget, expiresInSeconds, resendAfterSeconds}`; **no** accessToken | D,S |
| B1-API-43 | P1 | FR-08 | `POST /auth/mfa/verify` {mfaToken, code from outbox `admin-mfa`}; then `GET /admin/clients` | 200 tokens; JWT `amr` contains `mfa`; admin endpoint 200 | D,S |
| B1-API-44 | P1 | FR-08 | Wrong code `000000`; a used code or mfaToken again; garbage mfaToken | 422 `invalid_or_expired_code` or 401; no token | D,S |
| B1-API-45 | P2 | FR-08 | `POST /auth/mfa/send` twice quickly, then after `resendAfterSeconds` | early call refused; later call sends a new code, the previous code stops working | D |
| B1-API-46 | P1 | FR-08 | Admin with a confirmed mobile signs in by OTP; **IT** `An_admin_signing_in_with_otp_or_google_still_needs_the_second_factor` | OTP path returns `mfaRequired`; no admin token without MFA | D |
| B1-API-47 | P1 | FR-08, FR-09 | **IT** `Every_admin_endpoint_rejects_client_freelancer_anonymous_and_admin_without_mfa` (32 endpoints; token without `amr=mfa` is 403) | pass | D |
| B1-API-48 | P2 | FR-08 | Web admin: refresh by cookie (empty body), then an admin endpoint | 200 with the MFA level kept | D,S |

## 8. Roles on every call (FR-09)

| ID | P | Ref | Case: steps | Expected | Env |
|---|---|---|---|---|---|
| B1-API-49 | P1 | FR-09 | `GET /me` as CLI, FRL, ADM | roles exactly `["Client"]`, `["Freelancer"]`, `["Admin"]` | D,S |
| B1-API-50 | P1 | FR-09 | = SMK-13 and **SMK-15**: CLI, FRL on `GET /admin/clients`; ANON | 403 `forbidden`; 403; ANON 401 `unauthenticated` | D,S |
| B1-API-51 | P1 | FR-09 | CLI and FRL call 10 sampled admin endpoints (catalog, lookups, audit-log, freelancers, admins, clients: GET and one POST each) | all 403; ANON all 401 | D,S |
| B1-API-52 | P1 | FR-09, NFR-03 | Edit the payload of a valid access token (role claim to `Admin`) without re-signing; expired token; garbage token | 401 each time | D,S |
| B1-API-53 | P2 | FR-09 | After the admin deactivates the user or the roles change, the old access token | 401 (user state checked per call, see API-79) | D |

## 9. Account deletion, language, export (FR-10, FR-11)

| ID | P | Ref | Case: steps | Expected | Env |
|---|---|---|---|---|---|
| B1-API-54 | P1 | FR-10 | `DELETE /me` without `X-Reauth-Token` | 403 `reauth_required`; account unchanged | D,S |
| B1-API-55 | P1 | FR-10 | `POST /me/reauth` wrong password; then right password; `DELETE /me` + `X-Reauth-Token` | wrong refused; 204; old access token 401; refresh 401; sign-in 401; web cookie cleared | D,S |
| B1-API-56 | P1 | FR-10, NFR-22 | After API-55, register the same email again; psql on `dsr_dev` for the old row | 201; old row status DELETED, full_name `Deleted user`, no email, mobile, password; no external logins; consent rows kept, `ip` cleared | D |
| B1-API-57 | P2 | FR-10 | Account without a password: `POST /me/reauth/otp`, then `/me/reauth` {otpCode}, delete. Account without a confirmed mobile | success 204; no confirmed mobile gives 422 `no_confirmed_mobile` | D |
| B1-API-58 | P1 | FR-10 | FRL and ADM call `DELETE /me` (with a reauth token) | 403 `forbidden`; accounts stay | D,S |
| B1-API-59 | P1 | FR-10 | Deletion refused with 409 `account_has_active_services` in IN_PROGRESS, AWAITING_CLIENT, DELIVERED, REVISION. **IT** `Delete_is_refused_with_409_while_a_service_is_active`; **carry-over to B2** (no project endpoints yet): repeat over HTTP for all four states | IT passes; HTTP **deferred to B2** (record as such, not as pass) | D |
| B1-API-60 | P2 | FR-10, NFR-13 | `GET /me/export` as CLI; as ANON; as another user | 200, `Cache-Control: no-store`, keys `generatedAt, profile, signIn, consents, securityEvents, projects`, no hashes or tokens, only own data; ANON 401; `DATA_EXPORTED` event recorded | D,S |
| B1-API-61 | P1 | FR-11 | Register without `preferredLanguage`; read `/me` and the verification email | `AR`; email in Arabic | D,S |
| B1-API-62 | P1 | FR-11 | `PATCH /me` {preferredLanguage `en`}, trigger a password-reset email, then `ar`, then `fr` | 200 `EN`, email in English; `AR`; `fr` 400 `validation_failed` | D,S |
| B1-API-63 | P2 | FR-11 | `PATCH /me` with empty fullName, 500-char fullName, unknown fields, an `email` field | empty and too long 400; unknown fields ignored; email unchanged | D |

## 10. Freelancers and admins (FR-12, FR-13, FR-14, FR-15, FR-16, FR-17, BR-22)

| ID | P | Ref | Case: steps | Expected | Env |
|---|---|---|---|---|---|
| B1-API-64 | P1 | FR-12 | Create freelancer with every field (name, email, mobile, 2 cities, bio, roles Designer+Implementer, enabled services of both types); `GET /admin/freelancers/{id}` | 201; detail returns all values; `v_freelancer_overview` row has openWorkload 0 | D,S |
| B1-API-65 | P1 | FR-12 | Create with each mandatory field missing in turn; invalid email; invalid mobile; unknown cityId or serviceId; no work role | 400 `validation_failed` with the field named; no role 400 (BR-03); unknown id 400 or 404, no user created | D,S |
| B1-API-66 | P1 | FR-12 | Designer role with an implementation service (I-xx), Implementer with D-xx | 422 `service_role_mismatch` | D |
| B1-API-67 | P2 | FR-12 | Duplicate email (also other letter case); duplicate mobile | 409 `email_already_registered`; 409 `mobile_already_registered` | D |
| B1-API-68 | P2 | FR-12, FR-71 | Arabic full name and bio with harakat, Arabic-Indic digits, an emoji | stored and returned as typed | D |
| B1-API-69 | P1 | FR-13 | `PUT /admin/freelancers/{id}` change roles, services, cities, then PUT again omitting `bio` | 200, GET reflects; omitted bio is cleared (full replace, documented in `p3-m2-verification.md` §6 point 6) | D,S |
| B1-API-70 | P1 | FR-13 | Deactivate a freelancer with no assignments (with and without `{reason}`), then reactivate | 200 both; status DEACTIVATED then ACTIVE; reason in audit | D,S |
| B1-API-71 | P1 | BR-22, FR-13 | **IT** `BR22_a_freelancer_with_active_assignments_cannot_be_deactivated_until_they_end`: blocked states OFFERED, AWAITING_CLIENT_APPROVAL, ACTIVE | 409 `freelancer_has_active_assignments`; allowed after the assignment ends; `openWorkload` per view | D |
| B1-API-72 | P1 | BR-22 | Same rule over HTTP: assign, try to deactivate, reassign or cancel, deactivate. **Carry-over to B2** (assignment endpoints do not exist yet); open point 4 of `p3-m2-verification.md` (which states block) to be confirmed by the Tech Lead | **deferred to B2** | D,S |
| B1-API-73 | P1 | FR-14 | `POST /admin/admins` invite; list `GET /admin/admins`; resend; duplicate email; email of a client or freelancer | INVITED; listed; 204; 409; 409 | D,S |
| B1-API-74 | P1 | FR-14 | Admin A deactivates admin B, reactivates; admin A deactivates self | 200 and 200; self gives 409 `cannot_deactivate_self` (updated in p5 M1 to the built behaviour, decision 2026-12-21) | D,S |
| B1-API-75 | P2 | FR-14 | Deactivate the last active admin → 409 `last_active_admin`. No test exists and dev has several admins: run on a scratch database restored from a backup (`restore-db.ps1`) with one admin, or report **gap** | 409, or gap reported | D |
| B1-API-76 | P2 | FR-14, FR-16 | The deactivated admin signs in (password step) and calls an admin endpoint with an old token | 403 `account_deactivated`; old token 401 | D |
| B1-API-77 | P1 | FR-15 | `GET /admin/clients` (q, status, paging), `GET /admin/clients/{id}` | qa-p3m6 client found by email fragment and by status; detail without password hash or token fields | D,S |
| B1-API-78 | P1 | FR-15, FR-16 | Deactivate the client, then reactivate | old token 401; sign-in 403 `account_deactivated`; after reactivation sign-in 200; profile and history unchanged | D,S |
| B1-API-79 | P1 | FR-16 | For client, freelancer and admin while deactivated: email sign-in, refresh with an old cookie or token, OTP request and verify, invitation accept, MFA verify | 403 `account_deactivated` on every path; a wrong password for a deactivated user is still 401 (no leak); Google/Apple path by **IT** `Deactivated_user_is_refused_by_...` | D,S |
| B1-API-80 | P2 | FR-16 | After reactivation: data and history intact | GET detail equals the state before; audit rows for both actions exist | D |
| B1-API-81 | P1 | FR-17 | `GET /admin/freelancers` no filter | items with workRoles, services, cities, openWorkload, averageRating (null before ratings), status; `page`, `total` | D,S |
| B1-API-82 | P1 | FR-17 | Filters `role`, `serviceId`, `cityId`, `status` (ACTIVE / INVITED / DEACTIVATED), `q` (name, email, Arabic name), `workloadMin/Max`, `ratingMin`, `sort`, paging | each filter returns only matching rows; combined filters are AND; q is case and diacritic tolerant for Arabic | D,S |
| B1-API-83 | P2 | FR-17 | Bad filters: `status=FOO`, `workloadMin=-1`, `page=0`, `size=1000`, bad GUID | 400 `validation_failed` (or size capped; record) | D |
| B1-API-84 | P1 | FR-17 | Resend invitation: pending; old link; accepted; deactivated | 204 and the old link 422; accepted 422 `invitation_already_accepted`; deactivated 403 `account_deactivated` | D,S |
| B1-API-85 | P2 | FR-17, DA-06 | FRL `GET /me` and FRL on `/admin/freelancers` | no rating field on `/me`; admin list 403 | D |

## 11. Catalog (FR-18, FR-19, FR-20, FR-71)

| ID | P | Ref | Case: steps | Expected | Env |
|---|---|---|---|---|---|
| B1-API-86 | P1 | FR-18, FR-71 | ANON `GET /catalog/services` | 16 active services D-01..D-08, I-01..I-08; AR and EN names and descriptions non-empty; `designRequirement` Required for I-01 and I-06, Optional for other I-xx, None for D-xx; display order; matches SRS §6.1 | D,S |
| B1-API-87 | P1 | FR-19 | `POST /admin/catalog/services` a design (`D-9xx`) and an implementation (`I-9xx`, Required, then Optional) | 201 each; in the admin list with `inUse` false; a design with Required, or `D-` prefix with type Implementation: 400 | D,S |
| B1-API-88 | P1 | FR-19 | `PUT` names, descriptions, order; change the code; duplicate code; duplicate Arabic name; empty name | update 200; code change 409 `catalog_service_locked`; 409 `code_already_exists`; 409 `name_already_exists`; 400 | D,S |
| B1-API-89 | P1 | FR-19 | Type and code lock once used: **IT** `Catalog_code_never_changes_and_type_is_locked_once_a_project_service_uses_it` (service check and the DB trigger). Repeat over HTTP in B2 | IT passes; HTTP **deferred to B2** | D |
| B1-API-90 | P1 | FR-20 | `POST .../{id}/stop` then public list, admin list, `reactivate` | stopped service leaves the public list, stays in the admin list (active false); back after reactivate; audit STOPPED / REACTIVATED | D,S |
| B1-API-91 | P2 | FR-20 | Stopped service cannot be chosen for a new project; services already requested continue. **Carry-over to B2** (no project endpoint) | **deferred to B2** | D |

## 12. Lookups, audit (FR-21, AUD-06, AUD-08)

| ID | P | Ref | Case: steps | Expected | Env |
|---|---|---|---|---|---|
| B1-API-92 | P1 | FR-21, FR-71 | ANON `GET /lookups/{type}` for `property-types`, `styles`, `space-types`, `cities`; unknown type | seeded values equal SRS §6.3 with AR and EN names, active only; unknown type 404 | D,S |
| B1-API-93 | P1 | FR-21 | For each of the 4 types: create (`qa-p3m6-*`), `PUT`, deactivate, reactivate, duplicate code, change code, invalid body | 201; 200; public list drops it while deactivated and the admin list keeps it; 409 `code_already_exists`; 409 `lookup_code_locked`; 400 | D,S |
| B1-API-94 | P1 | AUD-06, AUD-08 | `GET /admin/audit-log` after the cases above; filters `entityType, entityId, actorId, action, from, to`; `size=500`; bad filter; CLI and FRL | rows for catalog, lookup, freelancer, client, admin actions with actor, time, action, before/after; email, mobile, fullName, bio shown as `***`; newest first; max 100 per page; bad filter 400; non-admin 403 | D,S |
| B1-API-95 | P1 | NFR-21, AUD-04 | psql on `dsr_dev` as the app role: UPDATE and DELETE on the audit log; UPDATE of a consent row (any column except `ip`) | refused, SQLSTATE 42501; only `ip` may be cleared | D |
| B1-API-96 | P2 | NFR-22 | `DbTool verify`; psql: retention policies seeded | 15 policies, 49+ app tables, nothing owned by a wrong role, `VERIFY OK` | D,S |

## 13. B0 regression to re-run in B1 (cases in `b0-smoke-cases.md`)

Run `pwsh scripts/smoke.ps1` on dev and staging (all automated steps), then these by hand. **Closed gaps:** SMK-11 (= API-34),
SMK-15 (= API-50), SMK-34 (= B1-WEB-02). Everything else keeps its B0 id and priority.

| SMK ids | What | How |
|---|---|---|
| SMK-01..03, 08, 12, 16, 19 | health, anonymous 401, wrong password, refresh and logout, versioning | `smoke.ps1` |
| SMK-04..07 | seed 16 services, names, retention, append-only | `smoke.ps1` (`DbTool verify`); note: the "16 active services" test fails while qa-p3m6 catalog rows exist, so delete them before running it |
| SMK-09, 10, 13, 14, 17, 18 | admin sign-in (now with the MFA step: the script must read the code from the outbox, expect a script change), client sign-up and sign-in, 403/200 on admin, validation | `smoke.ps1` |
| SMK-30..33, 35..41 | web: language and RTL, sign-in AR/EN, role guards, validation, digits, API down | manual or `verify:signin`; admin sign-in now needs the MFA code |
| SMK-11, 15, 34 | freelancer sign-in (API, 403 on admin, web `/freelancer`) | API-34, API-50, WEB-02 |
