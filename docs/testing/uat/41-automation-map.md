# UAT automation map: client web scripts 10* (t22)

Step ids `UAT-CW-nn` from `10a`–`10d` → the Playwright spec in `src/web/e2e/uat/` (Chromium, AR + EN, staging :5301).
Specs write per-step results to `uat-out/results-<spec>-<lng>.json`. Run: `npm run e2e:staging -- uat/<spec> --project en|ar`.
Checked 2026-12-24 by comparing every step id in the scripts with the ids and assertions inside the specs. **No new spec was needed.**
Last green run of these specs: `docs/testing/runs/2026-12-24-1303.md` and `30-dry-run.md` §9–10. They were **not re-run in t22** (only the mapping was done).

| Script | Steps | Automated in | Notes |
|---|---|---|---|
| 10a account | CW-01..10 | `client-a.spec.ts` (re-run by `t14-a.spec.ts` for 07–10, 17, 22) | |
| | CW-11 used reset link | `client-a` / `t14-a` "CW-10/11" | expects the "link expired" heading |
| | CW-12..14 mobile sign-up, wrong code, new account | `client-a` "CW-12..14" | OTP read from the staging test-support outbox |
| | CW-15, 17..24 sessions, profile, language, delete account | `client-a`, `t14-a` | CW-20 empty name: `client-a` "CW-18/19/20" |
| | **CW-16 Google/Apple** | **manual-only** | providers not configured; real accounts needed |
| 10b projects | CW-30..36 wizard, drafts, offline | `client-b.spec.ts` | |
| | CW-37..40 file type, size, EICAR, links | `client-b` "CW-36..40" | EICAR depends on the scanner (DevStub locally, ClamAV in the cloud): check the recorded text |
| | CW-41..44 services, link rule, submit | `client-b` "CW-41..44" | |
| | CW-45..52 project page, assign/accept/decline, add service, cancel rules | `client-b` | |
| 10c delivery, chat | CW-60..73 questions, delivery, links/files, revisions, accept, rating | `t14-c.spec.ts` C1 | CW-64 link/file opens in a new tab: checked |
| | CW-74..82 hand-over, batch approve/decline, completion | `t14-c.spec.ts` C2 | |
| | CW-83..96 chat, notifications, dashboard, search | `t14-c.spec.ts` C3 | CW-92 mark-all-read in "CW-91/92" |
| 10d accessibility | CW-100..119, 121 keyboard, focus, zoom, dialogs (Esc returns focus: 105–108), contrast, programmatic a11y | `t14-d.spec.ts` | axe results also in `docs/testing/b5-a11y.md` |
| | **CW-120, 122..125 screen reader (NVDA/VoiceOver, Arabic voice)** | **manual-only** | needs a real screen reader; the programmatic names/roles are covered by CW-118/119 |

Also manual: visual judgement of wording and layout (the `survey.spec.ts` screenshots help), real email/SMS delivery.

Open points: none of the bugs found by these specs are new; see `20-bug-log.md`.

---

# Freelancer (12) and admin (13) scripts (t23)

Checked 2026-12-24 by comparing every step id (`UAT-FW-01..60`, `UAT-AW-01..70`; script 13 uses `AW`, not `AD`) with the ids inside the specs.
Specs record per-step results through `Recorder` (`uat-out/results-<spec>-<lng>.json`). **No new spec was needed**; 11 (client mobile) is a separate task (mobile suites).
`t14-probe.spec.ts` / `t14-probe2.spec.ts` are throw-away probes (not part of the UAT group): **delete by hand** with `t14-probe*.spec.ts`.

## 12 Freelancer

| Steps | Automated in | Notes |
|---|---|---|
| FW-01..05 invitation, first password | `p4-fl-a.spec.ts` | |
| FW-06 sign-in, FW-07/08/09/11/13 session, language, route guard, account, no self-delete, FW-60 | `freelancer.spec.ts` | |
| FW-10 forgot password, FW-12 profile, FW-14 deactivation, FW-15 assign list, FW-19/20 decline + name hidden, FW-25 files, FW-28 revision + bell, FW-30 limit | `p4-fl-a.spec.ts` | |
| FW-16, 17, 18, 21, 22/23, 24/27, 26/29, 31..34, 48/50 offers, accept, deliver, rounds, hand-over, no rating visible | `freelancer.spec.ts` | |
| FW-35..37 hand-over offer, accept, deliver | `p4-fl-b.spec.ts` | |
| FW-38..42 implementer only, hold, reassign (FW-40 read-only own rounds), cancel, declined | `p4-fl-b.spec.ts` | |
| FW-43..54 chat, hide, notifications, dashboard | `p4-fl-b.spec.ts` | |
| **FW-55..59 NVDA / Arabic voice** | **manual-only** | needs a real screen reader (skipped and recorded "not run") |

## 13 Admin

| Steps | Automated in | Notes |
|---|---|---|
| AW-01..05 sign-in + MFA, wrong password, language, client blocked | `admin.spec.ts` | |
| AW-20..29 freelancers, clients, admins | `admin.spec.ts` | |
| AW-30..35 catalog, lookups | `admin.spec.ts`; AW-31b/32/33/34 again in `p4-admin.spec.ts` | |
| AW-36..43 queue, search, assign, accept, decline | `admin.spec.ts`; AW-43 history reason also `p4-admin` | UAT-01/02/03/05 (queue filter, etc.) re-checked in `p4-admin.spec.ts` |
| AW-46..51 hold, resume, reassign, cancel, unlink, extra revisions | `admin.spec.ts`; AW-51 also `p4-admin` | |
| AW-53..55 ratings, hide comment, no access for others | `admin.spec.ts`; AW-53/54 also `p4-admin` | |
| AW-60..65 audit, history, chat note + hide, home tiles, Arabic | `admin.spec.ts`; AW-62/63 also `p4-admin` | |
| AW-66..68 keyboard, dialogs, zoom 200% | `admin.spec.ts` (66, 67), `p4-admin.spec.ts` (67, 68) | |
| AW-44 two tabs assign | skipped in spec | covered by the version check in API tests (B2); manual if wanted |
| AW-45 offer older than 48 h | skipped in spec | no such offer can be made on staging; tile exists (0). Manual / fake clock (B5 carry-over) |
| AW-52 accept for the client | skipped in spec | no such action exists (checked on the service page) |
| **AW-69, 70 NVDA** | **manual-only** | real screen reader |

## Run result (t23, 2026-12-24)

`pwsh -NoProfile -File scripts/test-all.ps1 -Only uat` → **PASS: 32 passed, 0 failed, 0 skipped tests** (AR + EN, Chromium headless, 14 spec files, 28 m 56 s). Report: `docs/testing/runs/2026-12-24-1754.md`.
Steps that the specs deliberately record as "skipped / not run" (AW-44, 45, 52, FW-55..59, AW-69/70, CW-16, CW-120/122..125) are the manual-only items above. No new app bugs; `20-bug-log.md` unchanged.
