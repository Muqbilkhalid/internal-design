# p7 M7 verification – B4 fixes, review and demo (2026-12-23)

## 1. Tasks
| Task | Agent | Result | Details |
|---|---|---|---|
| t1 backend fixes | backend-developer | done | `docs/build/p7-m7-backend.md`: B4-BUG-01, B4-BUG-02, hub `projectId`; tests 6/144/294 |
| t2 web fixes | frontend-web-developer | done | `docs/build/p7-m7-web.md`: B4-BUG-03 (realtime `starting` reset), B4-BUG-04 (grids; header `flex-wrap` in `layouts.tsx`), new error text AR/EN |
| t3 mobile | mobile-developer | done (code only) | `docs/build/p7-m7-mobile.md`: push tap kept while signed out, `projectId` filter |
| t4 staging backup, deploy, smoke extended to B4 | devops/tech-lead | done | smoke SMK-86..89 added; staging redeployed again in t5 |
| t5 QA re-tests + demo | qa-tester + Tech Lead | done | `docs/testing/b4-results.md` § "M7 re-tests and demo walk-through"; `docs/build/b4-demo-script.md` |
| t6 review | tech-lead | done | `docs/architecture/reviews/2026-12-23-b4.md` (verdict approved) |

## 2. Re-test results (staging)
| Item | Result |
|---|---|
| B4-BUG-01 empty message → 400 `body_or_attachment_required` | PASS |
| B4-BUG-02 admin search by email | PASS |
| B4-BUG-03 chat live on dev | PASS (chat); bell badge on dev still fails → **B4-BUG-05** (dev only) |
| B4-BUG-04 / B1-WEB-43 `/admin` at 360 px | PASS after redeploy (`cross-cutting` 4/4 AR+EN) |
| S-05 chat attachment | PASS |
| `b4-live` (staging) | 4/4 PASS |
| Smoke staging | **41 / 0 / 10** (`docs/testing/smoke/2026-12-23-staging.md`) |
| Demo walk-through AR+EN | PASS except 2.3 digest email (integration tests only) |

## 3. How to check
1. `pwsh scripts/smoke.ps1 -Environment staging` → 41/0/10.
2. `cd src/web; npm run e2e:staging -- cross-cutting.spec.ts` → 4/4.
3. Follow `docs/build/b4-demo-script.md` on http://localhost:5301.

## 4. Open for B5
- B4-BUG-05 freelancer bell on dev (B4R-1).
- Re-export `openapi.json` and regenerate web types (B4R-2).
- Mobile B4 checklist + push-tap check on the client's Mac (B4R-3).
- Fake `TimeProvider` for digest/reminder tests; real email/push providers (B4R-4).
- From M3: re-measure admin queries at go-live volume; Worker purges notifications/outbox/devices; default grants.
- Go-live cleanup: test data `qa-p7m7-*` (plus earlier prefixes in `memory/context.md`).

## 5. Files the client deletes by hand
- `src/web/e2e/tmp-probe.spec.ts`
- Still from earlier: empty `Class1.cs`, `NotificationBackgroundService.cs`, folders `src/api/src/Platform.Modules.Deliverables` and `...Ratings`.
