# M3 verification: web app shell (p2 / M3)

Date: 2026-12-19. Run by: Tech Lead (task t4). Machine: the local dev server (Node 22.14, npm 10.9, .NET SDK 10.0.102,
PostgreSQL 17 `dsr_dev`). All commands were run from `src/web` unless stated otherwise. Nothing is committed.

## 1. What M3 delivers (`src/web`)

| Item | Where |
|---|---|
| React 19.3 + TS 6 (strict) + Vite 8 + React Router 7.18; route groups `/auth/*`, `/client/*`, `/freelancer/*`, `/admin/*` with `RoleGuard` | `src/app/routes.tsx`, `src/features/auth/RoleGuard.tsx` |
| i18next AR (default) + EN, `<html lang dir>`, Western digits (`ar-SA-u-nu-latn`), choice saved in `localStorage` `masar.lang` | `src/shared/lib/i18n.ts`, `src/locales/{ar,en}/common.json` |
| Tailwind 4 theme from `docs/design/tokens.json` (logical properties only) + base components (Button, Input, Label, Field, Alert, Spinner, Card, LanguageSwitch) | `src/styles/theme.css`, `src/shared/ui/` |
| API client generated from the API's live OpenAPI document (openapi-typescript + openapi-fetch) | `openapi.json`, `src/api/generated/schema.d.ts`, `src/api/client.ts` |
| Email sign-in (React Hook Form + Zod, Problem Details errors) → `GET /me` → role home | `src/features/auth/SignInPage.tsx`, `authService.ts` |
| Live sign-in check (admin + client × AR + EN) | `scripts/verify-signin.mjs`, `src/test/live-signin.test.tsx` |

## 2. API used for the check

The API was built and started from the Release output on `dsr_dev`, then the OpenAPI document was fetched from it:

```
dotnet build src/api/src/Platform.Api/Platform.Api.csproj -c Release   (repo root)
  Build succeeded. 0 Warning(s) 0 Error(s)
dotnet src/api/src/Platform.Api/bin/Release/net10.0/Platform.Api.dll --urls http://localhost:5189 --environment Development --contentRoot src/api/src/Platform.Api
```

## 3. Generated client from the live API

```
> npm run api:fetch
openapi.json updated from http://localhost:5189

> npm run api:gen
✨ openapi-typescript 7.13.0
🚀 openapi.json → src/api/generated/schema.d.ts [127ms]
```

The first `typecheck` after regenerating failed (3 errors): the API's OpenAPI `ProblemDetails` schema does not list
the `code`, `traceId` and `errors` extensions that the API returns at runtime. Fixed in the web app by extending the
generated type in `src/api/client.ts` (see §6, open point 1).

## 4. Typecheck, lint, unit tests, build

```
> npm run typecheck      tsc --noEmit                       (no errors)
> npm run lint           eslint .                           (no errors)
> npm test               vitest --run
 Test Files  3 passed | 1 skipped (4)
      Tests  13 passed | 4 skipped (17)
> npm run build          tsc && vite build
✓ 2386 modules transformed.
dist/index.html                       0.40 kB │ gzip:   0.26 kB
dist/assets/index-Bte6erfi.css       11.25 kB │ gzip:   3.34 kB
dist/assets/SignInPage-5qNJYS09.js  120.76 kB │ gzip:  37.14 kB
dist/assets/index-S-qlTa3D.js       394.58 kB │ gzip: 126.34 kB
✓ built in 1.18s
```

The 4 skipped tests are the live sign-in tests: they run only when `VERIFY_API_URL` is set (by `verify:signin`).

## 5. Live sign-in: admin and client, Arabic and English

`npm run verify:signin` sets fresh random passwords for `admin@dsr.local` (through `Platform.DbTool set-password`) and
for the test client `m3-verify-client@dsr.local` (registered through the API, or `set-password` if it exists), and
passes them to the test as environment variables only. No password is printed or written to a file. The test renders
the real routes and sign-in page, types the credentials, submits, and waits for the role's home route. It also checks
`<html lang dir>` and that the labels are the AR or EN strings.

First run (client created):

```
GET http://localhost:5189/health/live -> 200
set-password admin@dsr.local: exit 0 (Password updated.)
POST /api/v1/auth/register/email m3-verify-client@dsr.local -> 201
 Test Files  1 passed (1)
      Tests  4 passed (4)
```

Second run (client already exists, verbose reporter):

```
GET http://localhost:5189/health/live -> 200
set-password admin@dsr.local: exit 0 (Password updated.)
POST /api/v1/auth/register/email m3-verify-client@dsr.local -> 422
set-password m3-verify-client@dsr.local: exit 0 (Password updated.)
LIVE admin ar dir=rtl -> /admin
 ✓ live sign-in against the API > admin signs in (ar) and lands on /admin 2073ms
LIVE client ar dir=rtl -> /client
 ✓ live sign-in against the API > client signs in (ar) and lands on /client 854ms
LIVE admin en dir=ltr -> /admin
 ✓ live sign-in against the API > admin signs in (en) and lands on /admin 754ms
LIVE client en dir=ltr -> /client
 ✓ live sign-in against the API > client signs in (en) and lands on /client 901ms
 Test Files  1 passed (1)
      Tests  4 passed (4)
```

Result: **M3 done-when met.** A seeded admin and a client sign in and land on their role's home page in both languages.

## 6. Open points (not blocking M3)

1. **OpenAPI is missing the Problem Details extensions** (`code`, `traceId`, `errors`). The web app declares them by
   hand. The API should publish them (backend, B1) so that generated clients on web and Flutter get them.
2. **Refresh token is in the response body**, not an HttpOnly cookie as coding-standards §3 asks for the web. The web
   keeps it in memory only, so a page reload signs the user out. Decision for B1: the API sets the cookie for
   `clientType=web`.
3. A duplicate email on register returns **422**, not 409. Check against the contract in B1.
4. Admin MFA (AU-08) isn't in the API yet, so the sign-in page has no MFA step (B1 scope).
5. `theme.css` is mapped from `tokens.json` by hand. A generator script can come later.
6. The IBM Plex fonts are not bundled yet; the browser uses system fonts.
7. The Arabic strings are team drafts; the client approves the Arabic labels (decision 2026-12-18).
8. Vitest prints a harmless React Router warning ("No `HydrateFallback` element") in the live test.
9. `dotnet run --project src/api/src/Platform.Api` failed here with "is not a valid project file"; starting the built
   DLL works. To look at in M5 (dev scripts).
10. The test user `m3-verify-client@dsr.local` stays in `dsr_dev` (each run resets its password).
