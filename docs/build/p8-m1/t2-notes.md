# p8 M1 t2: production config hardening, fake clock, digest test

## Rules added (a)
`Platform.Persistence/ProductionStartupGuard.cs` (new), called first in `Platform.Api/Program.cs` and `Platform.Worker/Program.cs`.
In Production it throws one `InvalidOperationException` listing every problem (setting names only, no values):
- API: `ConnectionStrings:Default`, `Jwt:PrivateKey`, `Uploads:SigningKey` (>= 32 chars) required; `Scanner:Provider` must not be DevStub/empty;
  `Senders:Email|Sms|Push:Provider` must not be empty/Dev/DevStub/Fake/Logging/None.
- Worker: `ConnectionStrings:Default`, `ConnectionStrings:Retention` required; the email/push provider rule applies only when `Notifications:DispatcherHost` = Worker.
- `ApiDocsEnabled(config, isProduction)`: Scalar and OpenAPI are off in Production even if `ApiDocs:Enabled` = true (used in Program.cs).
- Kept: the existing `FilesModule` guards (signing key, DevStub scanner) as a second line.
- Names list: `docs/operations/environments.md` section 10.

## Fake clock (b)
- Package `Microsoft.Extensions.TimeProvider.Testing` 10.0.0 (Directory.Packages.props, IntegrationTests).
- New test `The_chat_digest_follows_the_schedule_window_of_a_fake_clock_and_sends_once` (`P7NotificationsApiTests.cs`): at 29 min nothing is sent;
  at 31 min one email per recipient with the right counts (client 3, freelancer 2, admin none); no repeat an hour later; a new message waits for its
  30 min; an 8-day-old message is outside the look-back. It uses the capturing email test double, no SQL back-dating.
- `NotificationRetentionPurgeTests` now uses FakeTimeProvider instead of its own FixedClock.
- FakeTimeProvider cannot go back, so the test builds a fresh one per phase. The older digest test (SQL back-dating) stays.

## (c) Locale key
`cannot_change_own_account` removed from `src/web/src/locales/en|ar/common.json` (unused; B1-API-74 was already updated).

## Tests
- Unit: 167 passed, 0 failed (new `ProductionStartupGuardTests`: each rule, other environments unchecked, no values in the message, docs off).
- Architecture: 6 passed, 0 failed.
- Integration: 297 passed, 0 failed (new digest test).
- `dotnet build`: 0 warnings, 0 errors. No process left running.

## Files
- src/api: `Platform.Persistence/ProductionStartupGuard.cs`, `Platform.Api/Program.cs`, `Platform.Worker/Program.cs`, `Directory.Packages.props`.
- Tests: `Platform.UnitTests/{ProductionStartupGuardTests.cs, csproj}`, `Platform.IntegrationTests/{P7NotificationsApiTests.cs, NotificationRetentionPurgeTests.cs, csproj}`.
- Web: the two locale files.

## Open points
- Staging is unaffected (environment Staging) but needs a redeploy to carry the code; not done here.
- `Senders:*:Provider` are new settings; Program still registers only the dev senders (the guard stops Production). Real providers replace them later.
- Storage provider and ClamAv host/port are not in the guard (storage is local until the cloud is chosen); add them with the cloud.
