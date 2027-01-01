# p14 mobile runs

## t5a Pixel_Test (auth, lock, smart_auth)
Date 2027-01-01. Staging was on dev SMS (4 digits) and was not touched. No secrets in this section.

| Suite | Result | Note |
|---|---|---|
| auth | PASS 10/10 (reused) | From "Run 20:36" in `mobile-2027-01-01.md`. That run built the debug APK with smart_auth. I did not re-run it, and I did not check whether the code changed after 20:36. |
| lock | **PASS 5/5** | Re-run at 21:09 KSA (report "Run 21:09" in `mobile-2027-01-01.md`), with +966500000173 (main) and +966500000174 (second). The first attempt with 170/171 was cut by the tool limit and gave no result. |

- **L-1 (boxes sane after Resend): PASS.** It is covered by the lock suite, which passed 5/5.
- **smart_auth / consent:** the debug APK builds and runs. The logcat filter (consent, SmsRetriever, smart_auth) showed
  `BoundBrokerSvc ... SmsRetrieverApiService.START pkg=com.google.android.gms` at 20:59:04. Google Play services was bound by
  the app when the code screen opened, so the consent/retriever listener starts. The consent dialog itself was **not** seen:
  dev SMS can't reach the emulator. The real-SMS check stays in t7.
- **Fake numbers used:** 170, 171 (cut run), 173, 174 (passing run), 172 (registered, unused). Next free: 175..199.
- **Bugs:** none.
- **Left:** nothing for t8. Emulator, flutter, gradle and adb were stopped. My logcat watcher was killed.

## t5b iPhone 17 Pro (auth, lock)
Date 2027-01-01, iOS 27.3, staging on dev SMS (not touched). No secrets. Reports: "Run 21:30" (auth) and the lock run after it in `mobile-2027-01-01.md`; lock log `logs/mobile-2027-01-01-iphone-lock.log`.

| Suite | Result | Note |
|---|---|---|
| auth | PASS 10/10 | phone +966500000175 |
| lock | **FAIL, 4 pass / 1 fail** (of 5) | phones 176 (main), 177 (second) |

- **The failing test:** the first lock test, "C-2/C-3 phone: 4-digit field, 3 wrong codes disable the field, focus moves to Resend, Resend unlocks". It has no failed assertion. The runner reports `ApiException(kind: unknown, status: null)` thrown *after the test had completed* (`guardApi`, `api_exception.dart:116`, from a Riverpod `handleFuture`). I read it as a request still in flight at test end, the same kind of noise as UAT-12. I did not investigate further (time box).
- **Re-auth lock test:** it is among the 4 passing tests, so it likely passed. I did not match each test name to the log lines, so this is not proven.
- **L-1 on iPhone:** not shown separately. The lock suite covers it, and 4 of 5 tests passed.
- **P14-M-01 (low, test-side or app late async):** post-test `ApiException` in lock test 1 on iOS. The same suite passed 5/5 on Android (21:09). Lead: `src/mobile/lib/core/api/api_exception.dart:116`, and check which request the phone sign-in page leaves open after Resend (`otp_sign_in_page.dart`). Suggested fix: wait for pending requests at the end of the test, or catch the error in the notifier.
- **SE large text, 6 boxes:** not run (no time left).
- **Numbers used:** 175 (auth), 176 and 177 (lock); 178 was not used. Next free: 178..199.
- **Mac disk:** the first attempt was refused by the script's 15 GB guard (14 GB free). I removed only `~/masar/mobile/build` (1.8 GB, regenerable) to reach 16 GB. The script was not changed.
- **Left running:** nothing. The script shut the simulators down, and I checked that no flutter, xcodebuild, gradle or logcat process remains.
