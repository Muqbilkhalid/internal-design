# Review: p2 M4 Flutter client shell (2026-12-19)

Reviewer: Tech Lead. Scope: `src/mobile/` (tasks t1–t3 by the mobile developer).
**Static review only.** There is no Flutter SDK, emulator or simulator on this server (client decision
2026-12-19), so nothing was compiled, analyzed or tested. The client runs `src/mobile/README.md` later.

## What I checked

| Area | Result |
|---|---|
| API contract (`src/web/openapi.json`) | OK. Login sends `clientType: "mobile"`, so the refresh token comes in the body. Refresh and logout send `{refreshToken}`; logout is anonymous in `AuthController.cs`. `/me` is mapped to `MeResponse`. |
| Role gate | OK. The app checks the `Client` role (from `Roles.Client`, case-insensitive). Any other role goes to `/wrong-role` with a sign-out button. The server still enforces roles. |
| Token handling | OK. Tokens live only in `flutter_secure_storage` behind `TokenStorage`. They aren't logged, and `ApiException.toString` holds no personal data. |
| Refresh | OK. One refresh is shared by concurrent 401s, each request retries once (`extra` flag), and a rejected refresh (400/401/403) signs out. When offline, the app keeps the session. |
| Errors | OK. Problem Details `code`/`traceId`/`errors` are parsed into `ApiException`. The UI maps 401, network, 429 and generic errors to localized messages. |
| Router | OK. Redirect by sealed `AuthState` through `refreshListenable`; `StatefulShellRoute` with 5 tabs. |
| AR/EN, RTL, digits | OK. Arabic is the default and the choice is saved in `shared_preferences`. Strings are hand-written AR/EN maps. Digits are Western. |
| Config | OK. `API_BASE_URL` comes from `--dart-define-from-file`. `env/*.json` is ignored and only the examples are committed. No secrets. |
| Code generation | None needed: no freezed, json_serializable, riverpod_generator or gen-l10n. |
| Import cycle | Fixed in t3: `sessionExpiredProvider` is a signal, so `core/api` no longer imports the auth controller. |
| `.gitignore` | No change needed. It already covers `env/*.json`, platform build output and signing files. |
| Run guide | `DbTool set-password --email` with `DSR_NEW_PASSWORD` matches `Platform.DbTool/Program.cs`. |

## Findings

| # | Severity | Finding | Decision |
|---|---|---|---|
| M4-1 | Medium | The code hasn't been compiled. Package versions are unchecked against pub.dev and `pubspec.lock` doesn't exist. | Accepted (client decision). The client runs pub get, analyze and test first and reports errors as fix tasks. Commit `pubspec.lock` after the first successful `pub get`. |
| M4-2 | Low | `tech-stack.md` says to use a dio client generated from OpenAPI, but the shell has a hand-written `AuthApi`. | Accepted for the shell (no generator can run here). Bring in `openapi-generator` dart-dio in B1, when the Flutter SDK is available. |
| M4-3 | Low | Fonts (IBM Plex Sans Arabic / Noto) aren't bundled, so the platform font is used. | Open: add the TTFs in B1 or with the design QA. |
| M4-4 | Low | The AR/EN switch doesn't update the server-side `preferredLanguage`. | Open: B1 (profile endpoint). |
| M4-5 | Low | The app id `sa.masar.masar_client` (org `sa.masar`) is an assumption. | Open: the client confirms it before the first store build. Changing it later means re-running `flutter create` with the new org. |
| M4-6 | Info | `launchSettings.json` uses port 5253, but the guide and env files use 5189 (`--urls`). | Accepted. It matches M3. |
| M4-7 | Info | I couldn't confirm that test accounts `m3-verify-client@dsr.local` and `admin@dsr.local` still exist in `dsr_dev`: the admin role can't read the app schema. | The README gives a fallback (`npm run verify:signin` recreates the client). |
| M4-8 | Info | The widget tests check the draft Arabic labels. | Update those tests when the client approves the label table. |

No blocking findings. M4 can be submitted. The done-when (sign in → Home in AR and EN on Android and iOS) is
checked later by the client with the checklist in `src/mobile/README.md` and `docs/build/m4-verification.md`.
