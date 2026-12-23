# B1 browser checks (Playwright): results

Date: 2026-12-21. p3 M7 t8, run by the Tech Lead with `npm run e2e:all:dev` / `npm run e2e:all:staging`
(`src\web\scripts\e2e-all.mjs`: every group × language, one at a time, fresh admin password per group, summary in
`src\web\test-results\e2e-<env>\summary.md`). Replaces the partial QA version of the same day.

Before the run:
- Admin MFA cap and auth rate limits raised for Development and Staging only (`appsettings.Development.json`,
  `appsettings.Staging.json`: `Auth:OtpPerDay` 200, `RateLimiting` 1000 per IP / 200 per identifier). Production keeps
  the defaults. This removed F-2/F-4 of the partial run (429 "too many attempts").
- P3M7-1 fixed in the web (see Bugs). Web redeployed to staging, API on staging redeployed with the same build.
- A QA catalog service left by an aborted run (`D-52 QA P3M7 77177`) was deactivated on dev.

## Status: PASS. All 32 checks pass in ar and en on dev and on local staging (128/128, 2026-12-21, after t11 + t12)

Staging re-run by the Tech Lead after redeploying the API (t11) and the web (t12): `npm run e2e:all:staging -- --groups 1,5,6,7`
→ 44/44 (groups 1 8/8, 5 7/7, 6 5/5, 7 2/2 per language). Groups 2, 3, 4 unchanged from the first run (all pass).

Legend: P = pass, F = fail.

| Check | Group | dev-ar | dev-en | staging-ar | staging-en |
|---|---|---|---|---|---|
| WEB-03 | 1 | P | P | P | P |
| WEB-04 | 1 | P | P | P | P |
| WEB-07 | 1 | P | P | P | P |
| WEB-08 | 1 | P | P | P | P |
| WEB-11 | 1 | P | P | P | P |
| WEB-23 | 1 | P | P | P | P |
| WEB-24 | 1 | P | P | P | P |
| WEB-25 | 1 | P | P | P | P |
| WEB-26 (MFA resend) | 2 | P | P | P | P |
| WEB-27 (session, P3M7-1) | 3 | P | P | P | P |
| WEB-29 | 3 | P | P | P | P |
| WEB-16 … WEB-22 (7 checks) | 4 | P | P | P | P |
| WEB-30, 31, 33, 34, 35, 37 (6 checks) | 5 | P | P | P | P |
| WEB-32 | 5 | P | P | P | P |
| WEB-38 | 6 | P | P | P | P |
| WEB-39, WEB-40 | 6 | P | P | P | P |
| WEB-41 | 6 | P | P | P | P |
| WEB-42 | 6 | P | P | P | P |
| WEB-43 | 7 | P | P | P | P |
| WEB-44 | 7 | P | P | P | P |

Totals (32 checks per column): **dev-ar 32 P / 0 F; dev-en 32 P / 0 F** (t12 re-run on dev, ar + en: groups 1 8/8, 5 7/7, 6 5/5, 7 2/2 per language; groups 2, 3, 4 not affected, unchanged); **staging-ar 32 P / 0 F; staging-en 32 P / 0 F** (Tech Lead re-run of groups 1, 5, 6, 7 after redeploy).

## Failures (triaged and fixed in p3 M7 t12)

Evidence: `src\web\test-results\e2e-<env>\g<N>-<lang>\` (screenshot, trace, error-context.md) and the JSON per run.

| # | Check | Cause | Fix | Sev | Dev re-run |
|---|---|---|---|---|---|
| F-1 | WEB-32 | **Test bug.** `getByText(fieldErrors.at_least_one)` also matched the roles message "Choose at least one work role" (substring), so the count was off; WEB-31 used names and text that earlier runs' leftovers also matched | `exact: true`; unique run suffix in the names; check the status cell, not any text (`admin-freelancers.spec.ts`) | S4 | pass ar, en |
| F-2 | WEB-38 | **Web bug.** Deactivate was shown on the signed-in admin's own row: the session user had no id to compare with. The API now also refuses it (409 `cannot_deactivate_self`, t11) | `SessionUser.id` from `GET /me` (`authService.ts`, `roles.ts`); `UserActions.tsx` hides Deactivate/Reactivate on the own row; AR/EN message `errors.cannot_deactivate_self`; unit test in `admin.test.tsx`; the spec now finds the own row by the exact email cell (QA admins `qa-…admin@dsr.local` matched the old text filter) | S3 | pass ar, en |
| F-3 | WEB-41 | **Test bug.** No caching (confirmed by backend): the API stores city codes in upper case, the spec compared with the lower-case code it typed | compare with `code.toUpperCase()` | S4 | pass ar, en |
| F-4 | WEB-42 | **Test bug.** The "Changes" toggle is a `<details><summary>`, which has no `button` role, so nothing was opened | locate `summary` by text | S4 | pass ar, en |
| F-5 | WEB-07 | **Test bug** (race). The spec went on right after clicking sign-out, before the logout call had revoked the cookie, so the session came back and the form was missing (15 s `fill` timeout; the slower dev server shows it more). The used-link pages (WEB-08, 11) show their message only after the form is submitted | wait for the `/auth/` URL after sign-out; submit the form before checking the used-link message (`auth-links.spec.ts`) | S4 | pass ar, en |
| F-6 | WEB-44 | **Test bug.** `page.route('**/api/**')` also blocked the Vite dev server's source files under `/src/api/` (dev only; staging serves a built bundle), so the app did not load | route only `**/api/v1/**` | S4 | pass ar, en |

Also seen in the re-run: WEB-43 failed once on dev (ar and en), "focus moves on /auth/sign-in @360": Tab pressed before the lazy page had loaded. **Test bug, S4**; fixed with a 5 s `expect.poll` around the Tab. Passes ar, en.
Other spec changes kept from the earlier attempt: `@groupN` tags (group filter), fixture marks the language as the device pick and sets the admin account language (P3M7-1), verify-link error `invalid_or_expired_code`.

**No open S1/S2.** All six failures pass on dev and staging after the fixes.

## Bugs (product)

| ID | Sev | Description | Status |
|---|---|---|---|
| P3M7-1 | S3 | After the session was restored, the account's language replaced the language picked on the device. PM rule: the language the user picks last wins and is saved to the account. Fixed in `src\web\src\features\auth\AuthContext.tsx` (reconcile on sign-in/restore, PATCH /me), `shared\lib\i18n.ts` (`pickLanguage`, unsaved pick), `shared\ui\LanguageSwitch.tsx` (saves when signed in); unit tests in `src\test\session.test.tsx`; e2e fixture marks the project language as the device pick. WEB-27 passes in all 4 | Fixed |

## How to re-run

`npm --prefix "C:\Users\khaled\Desktop\internal design\src\web" run e2e:all:dev` (or `e2e:all:staging`), optional
`'--' --groups 5,6 --langs ar`. In PowerShell quote the `--`. A full environment takes about 12 minutes, so run it in
the background or by groups. Details: `docs\testing\playwright-howto.md`.
