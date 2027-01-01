# p12 M1 t3 – Web job validation + Flutter job review

Date: 2027-01-01. Scope: jobs `web` and `mobile` of `.github/workflows/ci.yml`. Local: Windows, Node 22 (CI: ubuntu-latest, Node 22).

## 1. Web job, run locally (in `src/web`, one command at a time)

| Step | Command | Result |
|---|---|---|
| Install | `npm ci` | OK (lockfile in sync; `npm audit` hints only, not failing) |
| Typecheck | `npm run typecheck` | OK, 0 errors |
| Lint | `npm run lint` | OK, 0 problems |
| Unit tests | `npm run test -- --reporter=default --reporter=junit --outputFile.junit=vitest-results/junit.xml` | **26 files passed, 1 skipped; 323 tests passed, 4 skipped, 0 failed**; 157 s; `vitest-results/junit.xml` written, so the flag works with vitest 5 |
| Build | `npm run build` (`tsc && vite build`) | OK, built in 2.2 s (warnings only: chunk size, one ineffective dynamic import of `AdminSearch.tsx`) |

Not run: nothing of the web job was skipped. The 1 skipped file is `src/test/live-signin.test.tsx`
(`describe.skipIf(!live)`: only runs when live-API env variables are set, so it is skipped in CI by design).

## 2. Linux checks

- **Scripts**: no Windows-only syntax (`set X=`, `copy`, `del`, backslashes) in `package.json`. `e2e*` scripts call node
  scripts or Playwright and are not used by CI.
- **Import case**: a node script (`workspace/p12t3-case-check.mjs`) resolved all relative imports against the exact
  file/folder names on disk: 850 imports in 158 files, **0 case mismatches**.
- **E2E excluded**: `vite.config.ts` has `include: ['src/**/*.test.{ts,tsx}']`, so Playwright `e2e/*.spec.ts` never run in vitest.
- **Environment**: tests use jsdom and `src/test/setup.ts` (committed); no `.env.local` or file outside the repo is read.
  Only `live-signin.test.tsx` reads `process.env` (skipped when unset). `TZ=UTC` is set in the workflow `env`.
- **Node version**: no `engines` field and no `.nvmrc`; CI uses Node 22, same as the local 22.x. Matches.
- **Lockfile**: `npm ci` succeeded, so `package-lock.json` is in sync. `overrides` (openapi-typescript → typescript) works.
- **Risk (low)**: the Windows `npm ci` does not prove Linux optional native packages (rolldown, esbuild, tailwind oxide)
  install. They are optional dependencies in the lockfile for all platforms, so this should be fine; the first CI run is the proof.
- **Slow**: vitest takes ~2.6 min here (jsdom created 27 times). The job timeout is 20 min, so there is room. Optional later
  speed-up: `pool: 'vmThreads'` (not changed).

**Fixes to ci.yml for web: none needed.**

## 3. Flutter job, static review (Flutter can't run here)

- `pubspec.lock` is committed (not ignored; header of `src/mobile/.gitignore` says so). Its `sdks:` block says
  `dart >=3.10.3 <4.0.0`, `flutter >=3.38.4`: it was resolved with exactly the Flutter version CI pins (3.38.4 / Dart 3.10.3).
  `pubspec.yaml` constraints (`sdk >=3.8.0 <4.0.0`, `flutter >=3.32.0`) are satisfied. `flutter pub get` will find the lock consistent.
- `flutter test` with no argument runs only `test/` (`integration_test/` needs `flutter test integration_test` and a device). OK.
- `flutter test --file-reporter json:flutter-test-results.json` is a valid option of Flutter 3.38.
- **No code generation**: `generate: false` (no gen-l10n), l10n is hand-written under `lib/core/l10n`; no `build_runner`,
  no committed-vs-generated `*.g.dart` need. No codegen step is needed in CI.
- **Gitignored files**: `google-services.json`, `GoogleService-Info.plist` and `env/*.json` are gitignored, but nothing in
  `lib/` or `test/` imports them. `firebase_options.dart` does not exist. Push is off unless `--dart-define=PUSH_ENABLED=true`
  (default false), so tests never initialise Firebase. `AppConfig` values come from `--dart-define` with defaults. CI needs **no stub**.
- **Assets**: `assets/onboarding/*.svg` are committed. The `fonts:` block is commented out (TTFs not in the repo), so
  nothing is missing at `pub get`/test time.
- **Files in tests**: only `app_localizations_test.dart` reads repo files (`lib/core/l10n/*.dart`, relative path, run from the
  package root). In CI `working-directory: src/mobile`, so it works. Other `/tmp/...` paths are fake picker values, never opened.
- **Device needed**: none in `test/` (widget tests only). `integration_test/` is the device suite.
- **analyze**: `analysis_options.yaml` = flutter_lints + strict-casts/inference/raw-types + extra lints. The team's Mac
  record is "analyze clean" (`docs/testing/b5-mobile-mac.md`: "analyze clean, flutter test 388/0"), with no
  `--no-fatal-infos` anywhere in docs, so plain `flutter analyze` (fatal on infos) matches. Keep as is.
- Android/iOS native folders are present but not built by CI (tests need no Gradle/Xcode).

### Flutter risks (cannot be proven here)

| # | Risk | Likelihood | If it happens |
|---|---|---|---|
| F-1 | Last Mac record is flutter test 409/0 (2026-12-27) and was run on macOS; a Linux-only difference (path separators, case-sensitive asset or import paths) is not excluded | low | fix the test or the import case |
| F-2 | Analyze infos introduced after the last Mac run (the code changed in p11 M2; Mac not available) would fail the job | low–medium | fix the infos (preferred), or allow `--no-fatal-infos` only with the client's OK |
| F-3 | `subosito/flutter-action@v2` needs `flutter-version: 3.38.4` to exist in its stable manifest | low | pin by `channel: stable` + exact version is already used; if missing, change the version in ci.yml and the lock together |
| F-4 | Time-dependent tests (`DateTime.now` in wizard/controller tests) | low | `TZ=UTC` is set; first run shows it |

## 4. Changes made

- `src/web/.gitignore`: added `vitest-results/`.
- `src/mobile/.gitignore`: added `flutter-test-results.json`.
- `.github/workflows/ci.yml`: **no change**.

## 5. Recommendations

1. Push and read the first run: the first green run of `web` and `mobile` is the real proof for F-1, F-2.
2. If `mobile` fails only on analyze infos, fix them in a small mobile task (the Mac is not needed for `flutter analyze` on CI).
3. Later: web test time (~2.6 min) can be cut with `pool: 'vmThreads'`; not needed now.

## 6. Clean-up

- **Delete by hand**: `src/web/vitest-results/` (junit.xml from the check run; my delete command was refused; it is now gitignored)
  and `workspace/p12t3-case-check.mjs` (kept only as a reusable check; delete when not needed).
- No dev server or test runner is left running.
