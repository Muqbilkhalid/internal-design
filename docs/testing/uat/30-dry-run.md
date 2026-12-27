# UAT 30 – QA dry run of the web scripts (p8 M6 t8)

Date 2026-12-23, local staging (API :5300, web :5301), headless Chromium (Playwright), AR (RTL) and EN. Accounts: `uat-*`
(passwords read at run time from the local file, never stored). Extra data: prefix `qa-p8m6-` (clients, freelancers,
projects `qa-p8m6 AD-1/AD-2`; catalog and lookup items it created were deactivated again). Demo projects UAT 1–3 were not touched.
Specs: `src/web/e2e/uat/` (`admin.spec.ts`, `survey.spec.ts`, `probe.spec.ts`, `cleanup.spec.ts`, helpers); run with
`node scripts/uat-run.mjs e2e/uat/<spec> --project <ar|en>`. Output folder `src/web/uat-out/` (screenshots and JSON; **Tech Lead: add `uat-out/` to .gitignore**).

## 1. Result per script section

Legend: **Pass** = step works as the script says (some after a wording fix), **Fail** = bug logged, **Test?** = the dry-run
spec itself was not reliable for that step (not an app finding); re-check by hand, **Not run**.

| Script | Section | EN | AR | Notes |
|---|---|---|---|---|
| 13-admin | §2 Sign-in (AW-01..05) | Pass | Pass | wrong password, wrong then right MFA code, client sent to `/client`; language switch kept after reload (EN run, clean context). AR persistence not separately run |
| 13-admin | §3 Users (AW-20..29) | Pass (AW-20 row text: Invited confirmed by probe) | Pass | AW-26: no button on own row (script reworded). Bug UAT-03 (S4) |
| 13-admin | §4 Catalog/lookups (AW-30..35) | AW-30, AW-35 Pass; AW-31 Pass (add works, bad code and duplicate keep the dialog open; message text not captured); AW-32/33/34 **Test?** | same | AW-32/33: new row is on page 2 of the list (spec could not find it); AW-34 lookup add worked but rename/deactivate/wizard not checked |
| 13-admin | §5 Queue, search, assign (AW-36..45) | AW-36..41 Pass, AW-42 Pass, AW-43 **Test?**; AW-44, AW-45 Not run | AW-36..41 Pass; AW-42/43 **Test?** | UAT-01 (S3) on `?status=zzz`; UAT-02 (S4) in search. In AR the freelancer's accept after the UI assign answered 404: **check by hand in AR** (cause not found: could be the spec) |
| 13-admin | §6 Hold … extra revisions (AW-46..55) | AW-46/47, 48, 49/50 Pass; AW-51 Not run (needs a service at the revision limit); AW-52 Not run (no such action on screen: expected); AW-53/54 list loads, hide not clicked (partial); AW-55 Pass (403/403) | AW-46/47 **Test?**; AW-48..50, 53..55 as EN | AW-48 accept answered 404 in both languages (reassign step; **check by hand**) |
| 13-admin | §7 Audit, history, chat, dashboard (AW-60..65) | AW-60, 61, 64, 65 Pass; AW-62/63 **Test?** (message did not show after Enter; composer not found by the spec) | same | AW-65: no raw keys, dir correct, digits 0-9 on Home, Queue, Catalog, Audit |
| 13-admin | §8 Keyboard (AW-66, 67) | AW-66 Pass; AW-67 **Test?** (button not present on that service) | AW-66 Pass; AW-67 **Test?** | AW-68 200% zoom Not run (optional); AW-69, 70 **not run (manual)**: NVDA |
| 12-freelancer | UAT-FW-06..09, 11, 13, 16..18, 21..24, 26/27, 29, 31..34, 48, 50 (partial), 60 | Pass (see §5) | Pass (see §5) | t10; details in §5 |
| 12-freelancer | UAT-FW-01..05, 10, 12, 14, 15, 19, 20, 25, 28, 30, 35..47, 49, 51..54 | **Not run – left** | **Not run – left** | §5 |
| 12-freelancer | UAT-FW-55..59 (NVDA) | **not run (manual)** | **not run (manual)** | |
| 10a client account | CW-01..06, 12..15, 18..21, 23, 24, 24b | Pass | Pass | t11, §6 |
| 10a client account | CW-07..11, 17, 22 | **Test?** (spec stopped at the "Email verified" screen) | **Test?** | §6 |
| 10b client projects | CW-30..35 | Pass | not run | t11 (EN only); CW-36..52 **Test?** / not run, §6 |
| 10c, 10d | all | **Not run – left** (UI pages only looked at in a probe, §6) | **Not run – left** | NVDA steps **not run (manual)** |
| 11 mobile | all | skipped (client's Mac) | | |

A survey spec (`survey.spec.ts`) also opened every admin, freelancer and client screen in AR and EN and found no raw keys, correct `dir`/`lang`
and digits 0-9 (its JSON was lost when Playwright cleaned `test-results/`; the output is now in `uat-out/`; it was **not re-run**,
so treat the freelancer and client screens as not checked).

## 2. Wording changes made (13-admin.md)

| Step | Was | Now (live screen) |
|---|---|---|
| AW-20 | Freelancers → Invite | Freelancers → **Add freelancer**, full form, **Create and send invitation** |
| AW-26 | Try to deactivate your own account → refused | Own row has no Deactivate button (server answers 409) |
| AW-30 | Catalog; "no QA names" | **Service catalog**; the 20 old QA entries are listed as Inactive |
| AW-33 | Deactivate | catalog button is **Stop** / Reactivate (lookups: Deactivate); list is paged |
| AW-37 | invalid status refused | expected refused/ignored; known UAT-01; queue holds ~140 old QA services, search by reference |
| AW-39 | Header search | opens **Platform search**, Go to results |
| AW-60 | filter by a user | filter is **Actor (user id)** |

Other scripts: not yet compared with the screens (not run).

## 3. Bugs found (details in `20-bug-log.md`)

| ID | Sev | Summary |
|---|---|---|
| UAT-01 | S3 | `/admin/queue?status=zzz` shows raw `status.service.zzz` in the filter, not refused |
| UAT-02 | S4 | admin search results show raw `ACTIVE` / `DEACTIVATED` (EN; AR not checked) |
| UAT-03 | S4 | inviting a client email as freelancer says "Sign in instead" |

No S1 or S2 found. Two things to look at by hand before the client's round (not logged as bugs: cause unknown): AR admin
**Assign → freelancer accepts** answered 404 in the spec, and the freelancer's accept after **Reassign** (AW-48) answered 404 in both languages.

## 4. Left to do

1. Admin: AW-32..34, 62/63, 67 still **Test?** (not re-run in t10); AW-51, 53/54 hide, 68. (AW-43, 46/47, 48 settled in §5.)
2. Freelancer: the "Not run – left" steps in §1/§5 (invitation, profile edit, deactivation, chat, notifications, Home tiles, keyboard/zoom, hand-over decline, hold/reassign/cancel as seen by the freelancer); client web `10`, `10a`..`10d`, in AR and EN (not run).
3. Wording check of those scripts against the live screens.
4. Staging side effects of this run: the `qa-p8m6-*` accounts/projects stay until the go-live cleanup (add `qa-p8m6-*` to `scripts/go-live-cleanup.ps1`);
   `QA`-named catalog/lookup items created by the run are deactivated. The admin list now also shows D-xxx "qa-p8m6" inactive services. All browsers and test runners started were closed; staging API and web were not touched.

## 5. Part 2 (task t10, 2026-12-23)

### 5.1 The accept-404: **spec problem, not an app bug** (no bug logged)
- **Reproduced** through the UI (admin Assign, then freelancer accept) in EN: the freelancer's offer list was empty and accept answered
  404 "The service does not exist or is not yours". The admin screen's history said "Assigned to qa-p8m6 freelancer …".
- **Cause:** my dry-run spec created test freelancers with the same display name in every run (`qa-p8m6 freelancer des` …) and picked
  them in the Assign / Reassign drop-down **by name**. The drop-down takes the first match, which was a leftover freelancer of an
  earlier run, so the offer went to someone else and the new freelancer rightly got 404. The 404 was the correct server answer.
- **Fix (spec only):** test names now carry a run id (`e2e/uat/uat-data.ts`). Re-run with `e2e/uat/accept404.spec.ts` in **AR and EN**:
  Assign → accept 200 (IN_PROGRESS); Put on hold (short reason refused, then valid) → Resume → IN_PROGRESS; Reassign → the old
  freelancer gets 404 on the service, the new one sees the offer and accepts 200. So **AW-42, AW-46/47 (AR and EN), AW-48 = Pass**.
- **Script impact:** none for a real tester, but UAT-FW/AW steps that pick a freelancer **by name** need a unique name: the setup
  in `01-setup.md` uses the `uat-*` accounts, which are unique, so no change.
- AW-43 (decline reaches the admin): decline through the UI works (service back to Submitted, FW-17); the reason in the admin history
  was not re-read → stays "partly checked".

### 5.2 12-freelancer.md results (EN and AR unless stated)
| Step | Result | Note |
|---|---|---|
| FW-06 wrong password | Pass | message shown |
| FW-07/08/09 sign-in `uat-designer`, dir/lang, digits 0-9, `/admin` | Pass | sent away from `/admin`; no Arabic-Indic digits |
| FW-11/13 account page, no delete | Pass | no "Delete my account" button for a freelancer. The page shows name, email, mobile, language; **cities/services/work roles are not on the Account page** (script reworded) |
| FW-16 offer list | Pass | no client name on the list (page still "Loading" when read; detail page shows the brief with address hidden) |
| FW-17 decline with 5 chars / empty / valid | Pass | dialog stays open with the 10–1,000 rule; valid reason returns the service to Submitted |
| FW-18 accept | Pass | IN_PROGRESS |
| FW-21 second accept | Pass (API) | 409 (two-tab UI check not run) |
| FW-22/23 ask, client reply | Pass | empty refused, status Awaiting client, answer shown |
| FW-24/27 links and files | Pass | http link not added, https added, `.exe` refused ("bad.exe: this file type is not allowed"), Deliver disabled while empty |
| FW-26/29 deliver, revision, deliver | Pass | round 2 listed first |
| FW-31/32 completed, no rating | Pass (no stars in the page text; Home/Account not scanned) | |
| FW-33/34 hand-over offer and accept | Pass | EN. AR: first run failed because the spec looked before the offer existed (race); the follow-up (`freelancer2.spec.ts`) shows "Hand-over" offer with "قبول العرض" |
| FW-48/50 bell, Home | **Partial** | bell is `aria-label` "Notifications, N unread" (AR "الإشعارات، N غير مقروء"); Mark-all and Home tiles not exercised (spec key error) |
| FW-60 sign out | Pass | the back button returns to sign-in |
| FW-55..59 NVDA | not run (manual) | |

No new app bug from the freelancer run. S1/S2: **none**.

### 5.3 Wording fixed in 12-freelancer.md
Invitation link is `/auth/invitation?token=…` (script said `accept-invitation`); used link shows **"Invitation already used"**; buttons are
**Accept offer / Decline / Ask the client / Add link / Deliver / Submit site hand-over**; menu is **Home, Offers, My work, Projects**; admin
button is **Put on hold**; account page has no cities/services list.

Specs added: `e2e/uat/accept404.spec.ts`, `freelancer.spec.ts`, `freelancer2.spec.ts` (results in `src/web/uat-out/`). All browsers/runners were closed; :5300/:5301 untouched. New `qa-p8m6-*` data stays for the go-live cleanup.

## 6. Part 3 (task t11, 2026-12-23): client web (10a..10d)

Specs: `e2e/uat/client-probe.spec.ts` (screens in each state, output `uat-out/survey-client-<lng>.json`), `client-a.spec.ts` (10a),
`client-b.spec.ts` (10b); results in `uat-out/results-client-*-<lng>.json`. Data: `qa-p8m6-*` clients/freelancers/projects (new
accounts only; no uat- account was changed or deleted). All browsers/runners closed; :5300/:5301 untouched. **S1/S2: none.**

### 6.1 Results
| Steps | EN | AR | Note |
|---|---|---|---|
| CW-01..04 sign-in page, empty/bad sign-up, staff email | Pass | Pass | staff email gets "This email is already registered. Sign in instead" (no hint it is an admin) |
| CW-05, 06 sign-up, wrong code | Pass | Pass | |
| CW-07..11 resend, sign-out/in, wrong password, forgot/reset | **Test?** | **Test?** | the spec stopped on the "Email verified" screen (its Continue button was not found as a button, probably a link); later steps then had no session. Forgot/reset itself passed in the earlier B1 browser checks. Re-run |
| CW-12..15 mobile sign-up, wrong code, same number | Pass | Pass | wrong code: "The code is wrong or has expired"; a second code for the same number within ~1 min answers "Too many attempts" (see wording) |
| CW-16 Google/Apple | Not run | Not run | not configured |
| CW-17 language switch + reload | **Test?** | **Test?** | spec clicked the wrong button state; CW-19 shows the language is kept after sign-out/in |
| CW-18..21 Arabic/English home, empty name, language saved, linked logins | Pass | Pass | digits 0-9, correct dir; saved language wins after sign-in |
| CW-22 wrong-role | **Test?** | **Test?** | not reached (spec) |
| CW-23, 24 delete (cancel, wrong password, right password, sign-in refused) | Pass | Pass | on a fresh qa client (the CW-05 account's password had changed in CW-10) |
| CW-24b active service blocks deletion | Pass | Pass | on a qa client with an accepted service, not on uat-client-ar (a failing guard would delete a demo account) |
| CW-30..35 empty list, empty title, draft created, spaces, save and exit, offline | Pass | not run | offline: "Could not reach the server. Check your connection"; one draft only |
| CW-36..52 | **Test?** | not run | big-file step used a >50 MB buffer Playwright refuses (use a temp file); services step: un-selecting a service by clicking again did **not** un-check in the spec (could be the spec: re-check by hand, may be a bug); later steps then had no submitted project |
| 10c CW-60..96, 10d CW-100..125 | **Not run** | **Not run** | probe only (below); NVDA steps **not run (manual)** |

Probe (client screens in EN and AR, states Submitted, Waiting, Awaiting client, Delivered, Revision, chat, notifications, preferences,
account, wizard): no raw keys, correct dir/lang, digits 0-9 (AR JSON saved, not read in detail).

### 6.2 Wording fixed (10a/10b/10c)
See the "Wording check" lines at the top of each file: no confirm-password field at sign-up; sign-up needs terms **and** privacy; after
verifying the email an "Email verified" page with **Continue** shows; budget message is "The maximum budget must be at least the minimum";
buttons **Request changes** (not Request revision), **Accept the final design / Accept the site hand-over**, **Send snag list** (implementation);
service page shows a **Rate the freelancer** card for the client (script says no rating screen: the card exists, "Only the platform team sees your rating").

### 6.3 Bug
UAT-05 (S4): client service page in **Delivered** shows "Deliveries: Nothing delivered yet." under the delivery that waits for review (EN).

### 6.4 Left to do
1. Re-run 10a CW-07..11, 17, 22 (fix the Continue step); 10b CW-31..52 in AR and CW-36..52 in EN (temp file for the 50 MB step; check un-select by hand).
2. 10c (questions, deliveries, revisions, hand-over, rating, chat, notifications, dashboard, search) and 10d (keyboard, 200% zoom): not run. Seed with `b3-support` helpers + `uat-data.ts`; all labels are in the locale files (`clientDelivery`, `chat`, `notifications`, `dashboards`).
3. 10b UAT-CW-52 and 10c are blocked until CW-44 (project submitted through the wizard) works in a run.

## 7. Part 4 (task t13, 2026-12-23): re-tests, admin "Test?" steps, rest of 12-freelancer

Staging redeployed with the web fixes (API :5300, web :5301), headless Chromium, AR and EN. Specs: `e2e/uat/p4-admin.spec.ts`,
`p4-fl-a.spec.ts`, `p4-fl-b.spec.ts` (output `uat-out/results-p4-*-<lng>.json`). Data `qa-p8m6-*`; demo projects UAT 1–3 not touched.
The lint errors in my three older specs are fixed. **Result: S1 none; S2: UAT-07 (new).**

### 7.1 Re-tests (all in 20-bug-log.md)
| Bug | Result |
|---|---|
| UAT-01 `?status=zzz` | **Closed** (EN + AR): shows "All"; `?status=SUBMITTED` still selects Submitted |
| UAT-02 raw `ACTIVE` | **Closed** (EN + AR): Active / نشط for clients and freelancers |
| UAT-03 wrong "sign in" advice | **Closed** (EN + AR): "already has an account (a client or another user)…" |
| UAT-05 "Nothing delivered yet" | **Closed** (EN + AR): not shown under the review card |

### 7.2 Admin (13-admin.md), EN and AR: all **Pass**
AW-32 (name saved, code read-only), AW-33 (Stop removes it from the client catalog, Reactivate brings it back), AW-34 (lookup added, renamed,
deactivated, hidden from the client list), AW-43 (decline reason in the admin history, not shown to the client), AW-51 (0 and 6 refused, no reason
refused, 3 + reason → 3 of 6 rounds), AW-53/54 (comment hidden after a reason ≥10 characters; stars row listed), AW-62/63 (admin note shown; a
freelancer's message hidden: client sees the placeholder, no reason), AW-67 (Hold, Cancel, Reassign and the catalog dialog: focus stays inside,
Esc closes, focus returns), AW-68 (200% ≈ 640 px viewport: no horizontal overflow on Home, queue, service, catalog, audit log). The earlier "Test?" was
my spec (names must be unique: a leftover "D-09" with the same name blocked the add). Not checked: that the hidden comment's stars still count in the average (average number not read). AW-44, AW-45, AW-52 as in §1; AW-69/70 **not run (manual)**.

### 7.3 Freelancer (12-freelancer.md)
| Steps | EN | AR | Note |
|---|---|---|---|
| FW-01..03, 05 | Pass | Pass | invitation by the admin screen, short/different/good password, sign-in; page does not show name/email (script reworded) |
| FW-04 | Pass (reworded) | same | used link: form opens, after Activate "This invitation has expired" → **UAT-06 (S4)** |
| FW-10, 12, 14 | Pass | Pass | reset on a qa freelancer (not uat-implementer); empty name refused; deactivated → sent to sign-in, "This account is deactivated", reactivation works |
| FW-15 | Pass | Pass | designer listed, implementer-only not offered a design |
| FW-19/20 | Pass | Pass | name hidden until accept, then shown; client never sees the decline reason; service back to Submitted |
| FW-25 | Pass | Pass | PDF > 50 MB: "larger than 50 MB"; `qa-eicar.pdf`: refused (file type). `.txt` is refused by type before the scanner |
| FW-28, 30 | Pass | Pass | bell goes up; after 3 revisions client sees the limit text, no Request-changes button, a 4th revision answers 409; round 4 shows for the freelancer. Admin grant after the limit: see AW-51 |
| FW-35 | Pass (reworded) | same | after the client declines the hand-over the service is Submitted; the freelancer's page says Not found and the reason is not shown. Notification text not read: **left** |
| FW-36/37 | Pass | Pass | approve → In progress under My work; site delivery by screen; client accepts → Completed |
| FW-38 | **Partial** | Partial | an implementation without a linked design can be added and assigned (200); the implementer-only login (accept, deliver, "no hand-over offer") **not run** |
| FW-39 | Pass | Pass | hold reason shown, Deliver/Ask buttons hidden, Resume works |
| FW-40 | **Fail → UAT-07 (S2)** | Fail | `GET /services/{id}` 404 and "Not found" page after reassignment although the freelancer delivered round 1; `/deliveries` answers 200; chat read-only notice and no composer: Pass |
| FW-41, 42 | Pass | Pass | cancelled reason shown; declined service: 404 and "no longer available", chat 404 |
| FW-43..47 | Pass | Pass | send, empty refused, box cuts at 4,000 (script reworded); 2 files sent, 12 → "at most 10"; client message arrives live, once, with name; hidden message placeholder without reason; AR dir rtl, digits 0-9, no overflow. "File from another project" **not run** (B4 API tests cover it) |
| FW-48..50 | Pass | Pass | bell → list → Mark all → no badge; chat email switch kept after reload, workflow switch locked; Home tiles (offers, active, waiting, completed, month, unread), first tile opens the filtered list; no stars |
| FW-51..54 | Pass | Pass | first Tab = skip link, 2 px outline, keyboard sign-in; decline dialog focus in/out; deliver by Enter + confirm; 200% (640 px) no overflow on sign-in, Home, Offers, service, chat. FW-51 "right-to-left Tab order" judged by eye: **left for the client** |
| FW-55..59 | not run (manual) | | NVDA |

### 7.4 Bugs
| ID | Sev | Summary |
|---|---|---|
| UAT-06 | S4 | used invitation link: form shown again, then "This invitation has expired" |
| UAT-07 | **S2** | reassigned freelancer who delivered gets 404 / "Not found" on the service page; decision 2026-12-22 says read-only access to own rounds |

### 7.5 Left to do
1. Client web scripts 10a–10d: CW-07..11, 17, 22, 10b AR + CW-36..52, all of 10c/10d (see §6.4); not touched in t13.
2. FW-38 with an implementer-only login; FW-35 notification text; average-with-hidden-comment (AW-54).
3. Fix UAT-07 (and decide UAT-06), then re-test FW-40 (EN + AR).
4. Staging side effects: more `qa-p8m6-*` clients/freelancers/projects (add to `scripts/go-live-cleanup.ps1`), catalog test services `D-7xx/D-8xx` and lookups `QA_P8M6_*` left **inactive**; temp files in `%TEMP%\qa-p8m6-files` (51 MB, delete by hand). All browsers and runners started were closed; :5300/:5301 untouched.

## 8. Part 5 (task t14, 2026-12-23): UAT-07 re-test and client web (10a, 10b) – FINAL SUMMARY

Headless Chromium, AR and EN, local staging. Specs: `e2e/uat/t14-uat07.spec.ts`, `t14-a.spec.ts`, `client-b.spec.ts` (updated); output
`uat-out/results-t14-*.json`, `results-client-b-*.json`. Data `qa-p8m6-*`; demo projects untouched; the 51 MB temp file (`%TEMP%\qa-p8m6-files`) is deleted.
Lint is clean in the three spec files. **S1: none. S2: UAT-07 reopened.**

### 8.1 UAT-07 / FW-40 re-test: **still FAIL (reopened)**
`GET /services/{id}` now answers 200 for a reassigned freelancer who delivered, and the chat is read-only (Pass), the new freelancer's offer page works, a freelancer
with no delivered round still gets 404 (Pass). But the **service page still shows "Not found"** (EN and AR): the page also calls `GET /projects/{projectId}` and
`GET /services/{id}/info-requests`, which answer 404 for that freelancer. Fix needed on those two endpoints (or on the page). FW-35 "Not found" after a declined hand-over: **Pass** (judged correct; script already worded so).

### 8.2 Results (this part)
| Steps | EN | AR | Note |
|---|---|---|---|
| 10a CW-07..11, 17, 22 | Pass | Pass | the "Continue" after "Email verified" is a **link**. Home does not show the name (Account page does). CW-17 needs a clean browser (the test fixture resets the language on every load). A visitor's first language is Arabic |
| 10b CW-30..35 | Pass | Pass | offline message shown in both |
| 10b CW-36..40 references | Pass* | Pass* | `.exe`, over 50 MB (temp file), `.txt` refused with messages; http link refused, https added. *Two files chosen together: both saved but only one listed → **UAT-09 (S3)** |
| 10b CW-41..44 services, submit | Pass* | Pass* | linked-design message, submit, Submitted + Waiting for design. *Un-selecting a service: **real bug UAT-08 (S3)** (server removes it, screen keeps it ticked until reload) |
| 10b CW-45..52 | Pass | Pass | pending offer hides the name, accept shows it; decline looks like Submitted; add service; cancel rules (short reason refused, linked implementation cancelled, no cancel when In progress) |
| 10b draft delete (extra) | **Test?** | **Test?** | the dialog's Cancel button was not found by the spec (maybe another dialog role); check by hand |
| 10c CW-60..96 | **Not run** | **Not run** | out of turns: screens only probed in t11 (no raw keys, dir, digits OK) |
| 10d CW-100..125 | **Not run** | **Not run** | same; NVDA steps not run (manual) |

### 8.3 Final status per script (whole dry run)
| Script | EN | AR |
|---|---|---|
| 13-admin | all steps run Pass, except AW-44/45/52 Not run, AW-69/70 manual | same |
| 12-freelancer | Pass except FW-40 **Fail (UAT-07)**, FW-38 Partial, FW-51 Tab order by eye; FW-55..59 manual | same |
| 10a client account | Pass (CW-16 Google/Apple not run: not configured) | Pass |
| 10b client projects | Pass, 2 bugs (UAT-08, 09), draft-delete extra Test? | same |
| 10c, 10d | Not run | Not run |
| 11 mobile | not run (client's Mac) | |

### 8.4 Bugs (details in `20-bug-log.md`)
| ID | Sev | Status |
|---|---|---|
| UAT-01 | S3 | Closed |
| UAT-02, 03, 05 | S4 | Closed |
| UAT-04 | – | Not a bug (spec) |
| UAT-06 | S4 | New (decide: accept as is or fix wording) |
| UAT-07 | **S2** | **Reopened** (page still Not found; 2 endpoints) |
| UAT-08 | S3 | New: wizard un-select does not update the screen |
| UAT-09 | S3 | New: two files chosen together, only one shown |

### 8.5 Left for the client's round / next run
1. Fix UAT-07, UAT-08, UAT-09 (decide UAT-06), redeploy, re-test.
2. **10c and 10d not run** by the dry run (client delivery, revisions, hand-over, rating, chat, notifications, dashboard, search; keyboard and 200% zoom): run by the client or in one more QA task (seed with `b3-support` helpers + `uat-data.ts`).
3. Manual only: NVDA (13 AW-69/70, 12 FW-55..59, 10d), mobile script 11 on the Mac, Google/Apple sign-in, FW-51 Tab order, FW-38 with an implementer-only login, 10b draft-delete dialog.
4. Go-live cleanup: add `qa-p8m6-*` data (more clients/freelancers/projects from t14) to `scripts/go-live-cleanup.ps1`. Browsers and runners were closed; :5300/:5301 untouched.

## 9. Part 6 (task t14, second run, 2026-12-23): re-tests of the fixes, 10c, 10d – FINAL

Staging was redeployed with the UAT-07/08/09 fixes. Headless Chromium, AR and EN. Specs: `t14-uat07.spec.ts`, `client-b.spec.ts` (re-run), `t14-c.spec.ts` (10c,
3 tests), `t14-d.spec.ts` (10d); output `uat-out/results-t14-*.json`. Data `qa-p8m6-*` (new clients/freelancers/projects only; demo projects untouched; account
deletion not repeated: it passed on a new qa client in 10a CW-23/24). Lint: `eslint e2e/uat` is clean; `npm run lint` still stops only on `a11y-out/sum.cjs`
(the known file to delete by hand). **S1: none. S2: none open.** This section replaces §8.1 and §8.4.

### 9.1 Re-tests
| Bug | Result |
|---|---|
| UAT-07 (FW-40) | **Closed** (EN + AR): the former freelancer's page opens read-only with own round 1, no action buttons, new name hidden, chat read-only; no delivered round = still 404. UAT-10 (S4, admin reassign reason shown to the former freelancer) was fixed later and is closed in §10 |
| UAT-08 un-select | **Closed** (EN + AR) |
| UAT-09 two files | **Closed** (EN + AR) |

### 9.2 10c client delivery, hand-over, rating, chat, notifications (EN and AR): all run steps **Pass**
| Steps | Result | Note |
|---|---|---|
| CW-60..62 question, reply, offline | Pass | empty refused; offline: "Could not reach the server"; text kept; one answer saved |
| CW-63..64 delivery, link | Pass | **Open link** button opens the link in a new tab; page stays; file deliverable **not run** (link only) |
| CW-65..70 revisions, accept | Pass | short reason refused; round order newest first; after 3 the Request-changes button is gone ("You've used all 3 revision rounds … none left"); admin grants 1 → button back; accept → Completed |
| CW-71..73 rating | Pass | 1–5 stars + comment, one time (second = 409), "rated" note, no stars back; freelancer page has none, ratings API 403 |
| CW-74..79 hand-over | Pass | name hidden while pending; banner; short decline reason keeps Submit off; approve 2 + decline 1 in one go. "Approve all with one already approved elsewhere" **not run** |
| CW-80..82 site hand-over, history | Pass (partial) | implementation Completed; whole-project Completed and "other freelancers' names hidden" (needs two freelancers on a project) **not run** |
| CW-83..87, 89, 90 chat | Pass | live once, unread badge cleared, 2 files sent, 12 → "at most 10 files", 4,000-character cap, RTL + digits 0-9, completed project chat still writable. CW-88 (hidden message): covered by AW-62/63 |
| CW-91..93 notifications | Pass | bell "Notifications, N unread" → 0 after Mark all; Unread filter empty; chat e-mail switch kept, workflow locked |
| CW-94..96 dashboard, search, /admin | Pass | tile opens `?status=ACTIVE`; search by reference and title works; no result shows "No projects match this search"; client at `/admin` sent away |

Script wording (10c): "Request revision" is **Request changes**; the link opens through **Open link**; one search character shows "0 results" (it does search, not "nothing/refused").

### 9.3 10d keyboard, 200% zoom, screen-reader proxies (EN and AR): 23 Pass, 0 Fail, 3 Not run each
CW-100..103 Pass (skip link first, outline on every stop, order email → password → Sign in, errors with `role=alert` + `aria-invalid`, keyboard sign-in). CW-104 wizard step 1
by keyboard Pass (the later steps were not walked by keyboard). CW-105 Pass (Enter opens the file chooser, focus returns). CW-106/107/108 Pass for delete-account, Cancel service
and Request changes: focus goes in, Tab stays inside, Esc closes, focus returns, `role=dialog`, `aria-modal`, named. CW-109 Pass (Attach → Send, Enter sends). CW-110: the bell is a **link**,
not a menu (Enter opens Notifications). CW-111..116 Pass at 640 px (200%): no sideways scroll, chat box + Send visible, dialog fits. CW-118..122 programmatic proxies Pass (title, main, h1, every
field labelled, errors announced, no unnamed buttons, status as text). **Not run:** CW-108 Decline hand-over (inline form, no dialog), CW-117 (Ctrl+0 not available headless), and **all NVDA/reader steps (CW-118..125)**: manual.

### 9.4 Final status per script
| Script | EN | AR |
|---|---|---|
| 13-admin | Pass; AW-44/45/52 not run; AW-69/70 NVDA manual | same |
| 12-freelancer | Pass (FW-40 now Pass); FW-38 partial; FW-51 Tab order by eye; FW-55..59 manual | same |
| 10a | Pass (CW-16 Google/Apple not run) | Pass |
| 10b | Pass (UAT-08/09 fixed); draft-delete extra **Test?** (dialog button) | Pass |
| 10c | Pass (items listed above not run) | Pass |
| 10d | Pass (23); NVDA manual | Pass (23) |
| 11 mobile | not run (client's Mac) | |

### 9.5 Bugs
| ID | Sev | Status |
|---|---|---|
| UAT-01, 02, 03, 05 | S3/S4 | Closed |
| UAT-04 | – | Not a bug |
| UAT-06 | S4 | **Closed** (§10) |
| UAT-07 | S2 | **Closed** |
| UAT-08, 09 | S3 | **Closed** |
| UAT-10 | S4 | **Closed** (§10) |

### 9.6 Left for the client's round
1. **NVDA** (admin AW-69/70, freelancer FW-55..59, client CW-118..125) and a screen-reader pass in Arabic.
2. **Mobile script 11** on the Mac; Google/Apple sign-in once configured.
3. Not run by me: 10b draft-delete dialog, CW-64 file deliverable, CW-78 "approve all with one already approved", CW-81 whole-project Completed, CW-82 other freelancers' names, FW-38 implementer-only login, FW-51 Tab order by eye, wizard steps 2–6 by keyboard (CW-104), AW-44/45/52.
4. (Done) UAT-06 and UAT-10 were decided, fixed and re-tested: §10.
5. Go-live cleanup: more `qa-p8m6-*` clients/freelancers/projects (add to `scripts/go-live-cleanup.ps1`). The 51 MB temp file is deleted. All browsers and runners were closed; :5300/:5301 untouched.

## 10. Final re-test (UAT-06, UAT-10) (task t14, 2026-12-23)

Staging redeployed with the fixes. Smoke: **41 pass / 0 fail / 10 skip** (`docs/testing/smoke/2026-12-23-staging.md`). Spec `e2e/uat/t14-final.spec.ts`, headless Chromium, EN and AR, data `qa-p8m6-*` only; output `uat-out/results-t14-final-{en,ar}.json`. **6 of 6 checks Pass in EN and in AR.**

| Bug | Check | Result |
|---|---|---|
| UAT-06 | Admin invites a new freelancer; link activated once | Pass: lands in the freelancer area |
| UAT-06 | Same link again + Activate | Pass: "Invitation already used / This invitation has already been used – please sign in" (AR «تم استخدام هذه الدعوة من قبل – يرجى تسجيل الدخول»); no password form; never "expired"; the **Sign in** button opens `/auth/sign-in` |
| UAT-06 | Made-up token + Activate | Pass: still "This invitation has expired" (AR equivalent) |
| UAT-10 | Replaced freelancer: service page and `GET /services/{id}/history` | Pass: no reassign reason, no new freelancer name |
| UAT-10 | Admin history | Pass: shows the reassign reason |
| UAT-10 | New freelancer (service put on hold with a reason first) | Pass: sees the hold reason (page + API); former freelancer's name hidden (BR-27) |

**Open bugs: none (S1 0, S2 0, S3 0, S4 0).** Dry-run bugs: 9 found (UAT-01..03, 05..10; UAT-04 was not a bug), all closed. Left for the client: §9.6 items 1–3 and 5 (NVDA, mobile on the Mac, the "not run" steps, go-live cleanup of `qa-p8m6-*`). Browsers and runner closed; :5300/:5301 untouched.
