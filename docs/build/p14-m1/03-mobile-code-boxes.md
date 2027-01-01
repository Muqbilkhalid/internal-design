# p14 M1 t3 – Flutter code boxes + SMS auto-fill (CR-6)

Status: code + unit/widget tests done on the Mac. Device suites (t5) and a real SMS auto-fill are NOT run yet.
(The file is `03-…` because `02-web-google.md` already exists.)

## What changed
- **New widget** `src/mobile/lib/core/widgets/code_boxes.dart` (`CodeBoxes`), used on every mobile code screen:
  `otp_sign_in_page.dart` (phone sign-in), `reauth_sheet.dart` (OTP tab), `verify_email_page.dart` (email, always 6).
  No other code entry exists in `lib` (grep checked).
- **How it works**: ONE real invisible `TextFormField` (key `otp-code` / `reauth-code` / `verify-code`, as before)
  lies over N drawn boxes and holds the text in the screen's controller. Keyboard, paste, iOS suggestion and tests
  talk to a normal field; the boxes only draw the controller's text. So a code can't look filled while the field is
  empty = **L-1 impossible** by construction.
- Box count = `CodeBoxes.lengthOrDefault(codeLength)`: server 4–8, missing → 6; email codes fixed 6.
- **Auto-submit** on the last digit (typing, paste, SMS). Fires once per full text (`_submitted`), never while
  disabled; screens also keep their `_busy` guards. The Verify button stays (manual, shows validation message).
- **Paste / input**: digits only, Arabic-Indic and Persian digits → Western, longer text keeps the first N digits
  (`Pin Code is: 123456` → first N).
- **After a wrong code or Resend**: screen clears the controller → boxes empty, focus back on the first box as soon as
  the field is enabled again (also if it was cleared while disabled). Rule: a refused code is cleared, except
  new-number 400 (`validation_failed`, keeps the code until "I'm new here" is on) and network/timeout failures
  (code kept so Verify can be pressed again). Re-auth: same.
- **RTL**: the boxes are wrapped in `Directionality(ltr)`; digits keep left-to-right order in Arabic.
- **Accessibility**: `Semantics(label: "Verification code", value: "1 2 3 4")`, boxes excluded from semantics;
  errors in a live region under the boxes.
- Kept: 3 tries → `otp_attempts_exceeded` (field disabled, focus to Resend), lock messages, 60 s Resend countdown.

## Auto-fill
- **iOS**: `AutofillHints.oneTimeCode` on the underlying field (keyboard offers the code). Nothing to configure.
- **Android**: SMS **User Consent** API (no app hash, works with `Pin Code is: xxxx`) through the `smart_auth` plugin,
  behind `SmsCodeSource` (`lib/core/autofill/sms_code_source.dart`; `smsCodeSourceProvider` = Android plugin, else
  no-op). Listening starts when the code screen opens (re-auth: after the code is sent), restarts after each clear
  (Resend), stops on dispose. Our own matcher takes the first run of exactly N digits in the SMS. The user sees the
  system "allow this app to read one message" prompt once per SMS.
- **New package**: `smart_auth ^3.2.0` (locked 3.2.0; 4.0.1 exists, not tried). No `AndroidManifest` or `Info.plist`
  change needed (User Consent needs no permission). `pubspec.lock` copied back from the Mac.
- Not done: Android release build with the plugin (not built here; t5 builds it on Pixel_Test).

## Tests
- New `test/core/widgets/code_boxes_test.dart` (16): 4/6 boxes, lengthOrDefault, type + auto-submit once, paste and
  Arabic digits, longer text, disabled never submits, clear + focus (incl. cleared while disabled), L-1 boxes empty,
  LTR in RTL, semantics, oneTimeCode hint, SMS source (fills + submits once, stop on dispose, re-arm after clear and
  stale answer ignored, declined answer), SMS code extraction.
- Updated `auth_pages_test.dart` (auto-submit instead of tapping Verify; 4/6/default box counts; wrong code clears and
  refocuses; L-1 test now uses a network failure so the code survives until Resend) and `account_pages_test.dart`.
- Integration tests updated, NOT run (t5): `integration_test/auth_test.dart`, `lock_test.dart` (no Verify tap after
  a full code, box counts instead of `maxLength`, `codeFieldEnabled` finder). `l1diag_test.dart` is the local
  diagnostic (never push) and still compiles.
- Mac: `flutter analyze lib test integration_test` → **No issues**; `flutter test` → **452 passed, 0 failed**
  (was 435 + 16 new + 1 split).

## Open points
- t5: device runs (Pixel_Test, iPhone 17 Pro) of auth + lock suites; one real SMS auto-fill on a device (Android
  consent prompt, iOS keyboard suggestion).
- Boxes are 44×52 dp fixed; 8 boxes (max length) still fit a 320 dp phone, not checked on large text (t5).
- Android: the consent prompt appears only when the SMS sender is not a saved contact and the text has no app hash –
  true for Msegat; if a prompt never shows on a device, check Play Services version first.
