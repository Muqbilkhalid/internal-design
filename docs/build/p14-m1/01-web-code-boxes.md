# p14 M1 t1 – Web code boxes (CR-6 §2 items 1–3)

## Files (under `src/web/`)
- New `src/shared/ui/CodeInput.tsx` (exported from `shared/ui/index.ts`), test `src/test/code-input.test.tsx` (9 tests).
- Screens: `features/auth/OtpVerifyPage.tsx` (phone sign-in and sign-up OTP), `MfaPage.tsx`, `VerifyEmailPage.tsx`, `features/account/ReauthDialog.tsx`.
- i18n: `auth.codeDigit` in `locales/en|ar/common.json`.
- Tests updated: `helpers.tsx` (new `typeCode`, `codeValue`), `account`, `account-locked`, `otp-length`, `recovery`, `signin`, `signup-otp`, `verify-email`.

## Behaviour
- One box per digit, `dir="ltr"` row, group `aria-labelledby` the visible label; every box has its own name ("Digit n of N"); the entered digits are in a visually hidden description; `aria-describedby` points to the error alert when there is one. Box 1: `autocomplete="one-time-code"`; all: `inputMode="numeric"`.
- Typing advances; Backspace clears a box, or on an empty box goes back; arrows move; non-digits ignored; paste (also Arabic-Indic/Persian digits) fills all boxes; clicks land on the next free box.
- Auto-submit: `onComplete(code)` fires once when the last box is filled by the user and never while disabled. Boxes are disabled while the call runs, so the same code can't go twice.
- Wrong code: the screen clears the value and focus returns to the first box (after the boxes are enabled again). After Resend the boxes are empty, enabled and focused (L-1: no code reappears).
- Length: SMS screens use the announced length (4/6, from `codeLength`); **assumption:** if the API gave none, 6 boxes (server default). Email verify and admin MFA: 6.
- **No Verify button** on these screens (CR-6 says none). Fallback if auto-submit fails (network): the error shows, the boxes clear and the user types again. Reauth dialog keeps its button for the password method only.
- 3-tries, `otp_attempts_exceeded`, `account_locked` messages, lock of boxes and the 60 s Resend countdown are unchanged (existing tests still pass with only input steps changed).
- VerifyEmailPage: the email is validated before the code is sent; an invalid email clears the boxes and shows the field error.

## Results
- `npm run typecheck` clean; `npm run lint` clean; `npx vitest run`: 27 files passed, **334 passed / 4 skipped (338)** (was 325; +9 new CodeInput tests; the 19 screen tests adapted).

## Open points
- Stray empty files `src/web/patch-otp.cjs`, `patch-reauth.cjs`, `patch-tests.cjs` (temporary scripts; I can't delete files): delete by hand.
- Not checked in a real browser (AR/EN, phone auto-fill): for QA in the M1 close-out.
- Changing a digit in a completed code (typing over the last box) sends the new code when the screen is enabled again: by design.
