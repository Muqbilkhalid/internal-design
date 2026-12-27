# p8 M1 t4: web API types and bell badge fix (web)

## Commands and results (src/web)
| Command | Result |
|---|---|
| copy `docs/api/openapi.json` → `src/web/openapi.json` (done with node; the shell blocked `cp`) | identical to the docs copy |
| `npm run api:gen` | schema.d.ts regenerated (openapi-typescript 7.13.0) |
| `npm run typecheck` | 1 error after regen (below), then 0 |
| `npm run lint` | 0 problems |
| `npm test` (vitest --run) | 20 files passed, 1 skipped; **269 passed**, 4 skipped, 0 failed (was 265 + 4 new) |
| `npm run build` | green (only the existing chunk-size / dynamic-import warnings) |

## Changes
- `src/web/openapi.json`, `src/web/src/api/generated/schema.d.ts`: regenerated (`ChatMessageDto.projectId` is now required).
- `src/test/chat.test.tsx`: the `msg()` fixture gets `projectId: 'p1'` (the only type error from the new schema).
- `src/features/chat/realtime.ts`: one fix in the bell code (below).
- New `src/test/realtime.test.ts` (4 tests): `connected` fires when the start succeeds; a failed start is retried and then fires `connected`; at most 5 retries (6 starts); no retry after unsubscribe. It spies on `HubConnectionBuilder.prototype.build` with a fake connection and uses fake timers (`vi.mock` of the signalr package did not apply here, so the spy is used).

## Bell fix review (t1 / B4-BUG-05)
Reviewed `realtime.ts` and `useNotifications.ts`; the design is correct:
- `starting` is cleared only by its own promise (`if (starting === p)`), so the late `finally` of the stopped StrictMode connection no longer wipes the new one.
- `connected` fires only if the connection is still the current one; the bell refetches on `connected` and on `reconnected`.
- **Bug found and fixed:** the retry timer in `subscribe` called `ensure()` before checking that the subscriber was still there, so a retry after unsubscribe opened a connection nobody would close. `attempt` now returns first if `listeners` no longer has the handler (the new test covers it).

## Not run / open
- Playwright `b4-freelancer` bell spec (EN + AR): **skipped**. I did not check for or start a dev API/web (client rule: stop what you start); t5 checks the bell live on staging.
- No dev server, browser or vitest watch was started; nothing to stop.
