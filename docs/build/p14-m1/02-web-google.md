# p14 M1 t2 – Web Google account chooser after sign-out (CR-6 §2 item 4)

## Files (`src/web/src/`)
- `features/auth/externalProviders.ts`: `auto_select: false` in `google.accounts.id.initialize`; new `disableGoogleAutoSelect()` (safe if the library isn't loaded, has no such function, or throws).
- `features/auth/AuthContext.tsx`: calls it on every sign-out path: manual sign-out (`signOut`, also used after account deletion), session lost (refresh refused, `onSessionLost`), and the email-not-verified forced sign-out.
- `test/google-chooser.test.tsx` (3 tests): auto_select false; sign-out calls `disableAutoSelect`; no throw without the library.

## Behaviour
- The web uses Google's rendered button (ID-token flow), not One Tap, so there is no auto sign-in prompt. Explicit `auto_select: false` plus `disableAutoSelect()` on sign-out makes Google forget "last account" auto-selection; the button's popup then lets the user choose the account.
- No server change; Google link/unlink untouched.
- Note: the chooser is Google's own UI. If the browser has only one Google session it may list just that one account (plus "Use another account"); Google decides, we can't force it in the button flow. A forced chooser for every click would need the OAuth code/token flow with `prompt=select_account` (a different flow and server change): not done.

## Check by hand
1. Sign in with Google on the web, then Sign out.
2. Open sign-in, click Continue with Google: Google's account chooser must appear (no instant sign-in).

## Results
typecheck clean, lint clean, vitest 28 files passed, **337 passed / 4 skipped (341)** (+3).
