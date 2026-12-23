# P3 M7 – CM-01 Onboarding (Flutter client app)

Client request 2026-12-21. **Code only**: nothing was compiled or run (no Flutter SDK here). The client runs
`src/mobile/README.md` §8b "Checklist: CM-01 Onboarding".

## Does the web need an equivalent? No.
- `docs/design/handoff/01-screen-map.md` line 30: `CM-01 Onboarding | web route — | Flutter page OnboardingPage | endpoints: none (local flag)`. The "Web route" column is empty.
- `docs/design/flows/01-change-log.md` line 89: "Onboarding | CM-01 | 3 intro slides + language choice (first launch only) [ASSUMPTION-UX]", with no web screen.
- `docs/design/wireframes-mobile-client.md` §CM-01 belongs to the mobile wireframes only.

The web has its own language switch and a sign-in page as the entry point, so no web onboarding is needed. Nothing was added to `src/web`.

## What was built
- 3 slides (placeholder icons, no binary assets), dot indicator, **Skip** (any slide), **Next**, **Start** on slide 3.
- AR / EN segmented switch at the top end. It uses `LanguageSync.change` → `LocaleController.setLocale`: applies at once (RTL for Arabic) and is saved as the device language (`app_locale`). The user is signed out here, so nothing goes to the server. The language picked last still wins and is synced to the account on the next sign-in/account change (P3M7-1).
- Flag `onboarding_done` in shared preferences (already a dependency; **no new dependency**). Skip/Start set it, then go to sign-in.
- Router: `redirectForAuth(..., onboardingDone:)`. Signed out + flag unset → `/onboarding`; flag set → `/onboarding` redirects to sign-in. Signed-in users never see it (an app updated over an existing session goes straight to Home). The router refreshes when the flag changes.

## Deviation to confirm
The wireframe line shows [Create account] (primary) and [Sign in] (text) on the slides. The task asked for Skip / Next / Start, so I built those; Start opens sign-in, where "Create a new account" is one tap away. Say if you want the two wireframe buttons on slide 3 instead.

## Files
New:
- `src/mobile/lib/features/onboarding/presentation/onboarding_page.dart`
- `src/mobile/lib/features/onboarding/application/onboarding_controller.dart`
- `src/mobile/lib/core/l10n/onboarding_strings.dart` (AR + EN, merged into the main maps, so the parity test covers them)
- `src/mobile/test/features/onboarding/onboarding_test.dart`

Changed:
- `src/mobile/lib/core/router/app_router.dart`, `app_routes.dart` (route + redirect + refresh)
- `src/mobile/lib/core/l10n/app_localizations.dart` (merge the new maps)
- `src/mobile/test/support/test_support.dart` (`pumpApp` presets `onboarding_done: true`, so the existing tests are unchanged; a test passes `false` for a first launch)
- `src/mobile/README.md` (CM-01 checklist, layout line)

## Tests (written, not run)
Shown when the flag is unset · not shown when set · Skip sets the flag and opens sign-in · Start sets the flag · Next goes through the 3 slides · choosing Arabic gives RTL and is saved · signed-in user skips it · redirect rules (unit).

## Notes
- Arabic strings are drafts for the client's label approval.
- Not checked by a compiler: see the README §4 commands (`flutter analyze`, `flutter test`) and report errors to the Tech Lead.
