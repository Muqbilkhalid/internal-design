# p14 M1 – Verification (CR-6: code boxes, auto-fill, Google chooser)

Status: **in progress**. Work notes: `docs/build/p14-m1/01…04-*.md`. Device runs: `docs/testing/runs/mobile-p14.md`.

## Tasks

| Task | What | Status |
|---|---|---|
| t1 | Web `CodeInput` + all web code screens (vitest 334/4 skipped) | done |
| t2 | Web Google chooser after sign-out (vitest 337) | done |
| t3 | Flutter `CodeBoxes` + iOS one-time-code + Android SMS User Consent (`smart_auth` 3.2.0), flutter test 452/0 | done |
| t4 | Mobile Google plugin sign-out (flutter test 457/0) | done |
| t8 (t5a) | Pixel_Test auth + lock (L-1) + `smart_auth` consent check | done (rerun 2027-01-01) |
| t9 (t5b) | iPhone 17 Pro auth + lock (incl. re-auth lock) + iPhone SE large text, 6 boxes | **reopened (lock 4/5, SE not run)** |
| t10 (t5c) | Google chooser after sign-out (Pixel), iOS sheet, AR/EN box screenshots | todo |
| t6 | Browser e2e AR/EN (QA) | todo |
| t7 | TL review, staging + VPS redeploy, real-SMS auto-fill, submit | todo |

The original t5 was cut off by the per-message time limit ("failed (canceled)"). On 2027-01-01 the TL split it into t8/t9/t10.

## t5a (task t8) – Pixel_Test, 2027-01-01

**State before the run**
- Mac: no leftover flutter/emulator/xcodebuild processes, about 15 GB free.
- Staging API (:5300) was up on the **dev SMS sender** with 4 digits. The last fake number used was +966500000169.

| Check | Result |
|---|---|
| auth suite | **PASS 10/10**. Reused from the cut-off t5 run at 20:36 KSA (`docs/testing/runs/mobile-2027-01-01.md`, "Run 20:36"). Not re-run after it. |
| Android build with `smart_auth` | Builds and runs (the auth run above used that APK). |
| lock suite (incl. L-1) | **No result.** The run went over the agent's 10-minute foreground tool limit and was cut before the report. |
| L-1 (boxes sane after Resend) | **Not confirmed** (it's in the lock suite). |
| SMS User Consent request | Not observed: no logcat was captured, and dev SMS can't reach the emulator. The real-SMS check stays in t7. |

- **Fake numbers used:** +966500000170 and 171 (lock), 172 (registered, not used). The next free number is **+966500000173**.
- **Bugs:** none logged.
- **After the run:** the emulator, Gradle daemon and adb server were stopped, and the Mac is clean (TL re-checked). No device was erased. Staging was left on dev SMS.

### t8 rerun (lock suite started 21:09 KSA, run in the background)

| Check | Result |
|---|---|
| lock suite | **PASS 5/5** |
| L-1 (boxes sane after Resend) | **PASS** |
| SMS User Consent | `adb logcat` shows `SmsRetrieverApiService.START` at 20:59:04 KSA, so the listener starts on the code screen. The dialog itself needs a real SMS, so it's **left for t7** (real-SMS check after the client reconnects Msegat). |

- **Numbers:** +966500000173 and 174. The next free number is **+966500000175** (175–199 are free).
- **Bugs:** none.
- **After the run:** nothing is running on the Mac (TL re-checked), and staging is still on dev SMS.
- **Delete by hand:** `workspace/p14t8-run.sh` (unused).

## t5b (task t9) – iPhone 17 Pro, 2027-01-01 (run took 39 min, over its time box)

| Check | Result |
|---|---|
| auth suite | **PASS 10/10** |
| lock suite | **4/5**. The first test ("C-2/C-3 phone: 4-digit field, 3 wrong codes disable the field, focus to Resend, Resend unlocks") failed with no failed assertion: an `ApiException(kind: unknown, status: null)` was thrown **after** the test body finished. The same suite passes 5/5 on Android. |
| re-auth lock | Probably among the 4 passes, but **not proven**: the test names weren't matched to the log. |
| iPhone SE large text, 6 boxes | **Not run** (no time). |

- **Bug P14-M-01 (low, open):** a request left in flight at the end of the test throws late on iOS. Lead: `src/mobile/lib/.../api_exception.dart:116`, and the request the phone sign-in page (`otp_sign_in_page.dart`) leaves open after Resend. It could be test-only (no await/cancel at teardown) or an uncaught app error. It must be explained before t9 closes.
- **Numbers used:** +966500000175 (auth), 176 and 177 (lock). The next free number is **+966500000178**.
- **Mac:** to pass the script's 15 GB guard, the agent deleted `~/masar/mobile/build` (1.8 GB, rebuilt automatically), leaving 16 GB free. Nothing is left running (TL re-checked).

**Left for t9:**
1. Find out whether P14-M-01 is an app bug or a test-teardown issue, and fix it.
2. Re-run the lock suite on iPhone 17 Pro with the test names mapped, and prove the re-auth lock passes.
3. Run iPhone SE large text with 6 boxes.

Split these into two runs of about 20 minutes each.
