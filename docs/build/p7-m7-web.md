# p7 M7 t2 – Web fixes

## Changes (`src/web`)
| Finding | Change |
|---|---|
| B4-BUG-03 (bell not live on dev) | Cause found by reading the code: dev runs React `StrictMode` (subscribe, unsubscribe, subscribe). `closeIfIdle` in `src/features/chat/realtime.ts` dropped the connection but left `starting` set, so the new connection never started. Fix: reset `starting = null` there. The release build has no double effect, which is why staging passed. |
| B4-BUG-04 = B1-WEB-43 (`/admin` 41 px overflow at 360 px) | `src/features/dashboard/parts.tsx`, `Dashboards.tsx`: single-column grids (`grid-cols-1`, children `min-w-0`), `Section` `min-w-0`, service row text `min-w-0 break-words`. **The exact overflowing element was not measured** (see below), so this is a defensive fix. |
| `projectId` on chat events | The generated `ChatMessageDto` already has `projectId`; no contract change, no type regeneration needed. Nothing in the UI needed it (the chat page already filters by its own project). |
| `body_or_attachment_required` | Added `errors.body_or_attachment_required` (AR + EN) to `locales/*/common.json`, the namespace `describeProblem` reads. The chat composer shows it through `describeProblem`. |

## Results
| Check | Result |
|---|---|
| `npm run build` | PASS |
| `npm run lint` | PASS |
| `vitest run` | PASS: 265 passed, 4 skipped (20 files) |
| `npm run e2e:dev -- b4-freelancer.spec.ts b4-admin.spec.ts` | **NOT RUN** |
| Bell live check on dev | **NOT RUN** |
| `/admin` at 360 px (AR + EN) | **NOT RUN** |

Why the browser checks did not run: the dev API (:5189) was down (the web on :5180 answered 502 on login). The sandbox refused to start it (`dotnet run` with environment variables) and refused the overflow-probe cleanup too.

## To run (needs the dev API up, e.g. `pwsh scripts/dev.ps1`)
1. `npm run e2e:dev -- b4-freelancer.spec.ts b4-admin.spec.ts`
2. `npm run e2e:dev -- b4-client.spec.ts` (bell, 2 FAIL before)
3. `npm run e2e:dev -- cross-cutting.spec.ts` (B1-WEB-43)

If `/admin` still overflows, run a probe that lists elements with `getBoundingClientRect().right > 360`.

Housekeeping: delete `src/web/e2e/tmp-probe.spec.ts` (my temporary probe; the sandbox blocked `rm`).
