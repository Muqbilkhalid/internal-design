# UAT 13 – Admin on the web (UAT-AW-01..70) (p8 M6 t4)

For the client, alone on local staging. Same rules as `10-client-web.md` §1–§2. Freelancer steps: `12-freelancer.md`. Result: **Pass** /
**Fail** and a note or bug id.

## 1. Before you start

1. Staging up: http://localhost:5301 (health: http://localhost:5300/health/live). Chrome or Edge.
2. Account: `uat-admin@dsr.local` (English). **Password: only in `%LOCALAPPDATA%\dsr\uat\uat-accounts.md`**, never copy it.
3. **Admin sign-in needs an email code (MFA)**. After the password, open `%LOCALAPPDATA%\Platform\dev-outbox\email`, take the
   **newest** file `*-uat-admin@dsr.local.json` (template `admin-mfa`) and type its `code`. Codes expire in minutes.
   PowerShell: `Get-ChildItem "$env:LOCALAPPDATA\Platform\dev-outbox\email" -Filter "*uat-admin*" | Sort-Object LastWriteTime -Descending | Select-Object -First 1 | Get-Content`.
4. Other people: **[Client]** `uat-client-en@dsr.local` / `uat-client-ar@dsr.local`, **[Designer]** `uat-designer@dsr.local`,
   **[Implementer]** `uat-implementer@dsr.local` (a helper or a second private window). Demo projects UAT 1–3 belong to `uat-client-ar`
   (`01-setup.md` §4). The 16 real catalog services, 25 cities, 14 styles (no `QA` names) are what you should see.
5. Lang column: **EN**, **AR** (right to left, mirrored, digits 0-9), **EN+AR** twice. The admin web is mainly English; test the Arabic
   switch on the screens marked AR. Test data names start with `UAT-`.

## 2. Sign-in and access

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-AW-01 | EN | Sign in with email and password. | A second step asks for the **email code**. | | |
| UAT-AW-02 | EN | Enter a wrong code, then the right one from the newest file. | Wrong refused; right opens the admin **Home**. | | |
| UAT-AW-03 | EN | Sign in with a wrong password. | "Email or password is incorrect". | | |
| UAT-AW-04 | EN+AR | Switch language, reload. | Kept; Arabic mirrored. | | |
| UAT-AW-05 | EN | **[Client]** types `/admin` in the address; also sign in as the client on the web. | Client is sent away (403 or redirect). | | |

## 3. Users: freelancers, clients, admins

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-AW-20 | EN | **Freelancers → Add freelancer**. Full name `UAT New FL`, email `uat-newfl-<today>@dsr.local`, mobile (05…), role Designer (or Designer + Implementer), 2 services (they appear after you pick a role), 2 cities. **Create and send invitation**. | Listed as **Invited**. An invitation file appears in dev-outbox `email` (valid 7 days). | | |
| UAT-AW-21 | EN | Invite with no city or no service. | Refused: at least 1 city and 1 service. | | |
| UAT-AW-22 | EN | Invite a **client** email (`uat-client-en@dsr.local`) as a freelancer; invite the same new email twice. | Refused (a client cannot be a freelancer / already invited). | | |
| UAT-AW-23 | EN | **[Designer]** (new) accepts the invitation (see `12-freelancer.md` FW-02). Refresh the list. | Status changes from Invited to **Active**. | | |
| UAT-AW-24 | EN | Open a freelancer: change a city or a service, save. | Saved; an audit row is created (see AW-60). | | |
| UAT-AW-25 | EN | **Deactivate** `uat-newfl` with a reason. | Status **Inactive**; they cannot sign in; running work stays; they get no new offers. **Reactivate**: works again. | | |
| UAT-AW-26 | EN | Open **Admins** and look at your own row (`uat-admin`). | Your own row has **no Deactivate button** (the server also refuses it with 409 "cannot deactivate yourself"). | | |
| UAT-AW-27 | EN | **Clients**: list, search by name, by email (whole or start of address, any case). | Results as expected; search with 1 character refused or ignored. | | |
| UAT-AW-28 | EN | Open a client: see their projects. **Deactivate** a test client (create one by sign-up, never `uat-client-*`), then reactivate. | Inactive client cannot sign in; reactivated works. | | |
| UAT-AW-29 | EN | **Admins**: invite a second admin `uat-admin2-<today>@dsr.local`, accept the link, sign in (needs email code). | Works. You can deactivate **them**, not yourself. | | |

## 4. Catalog and lookups

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-AW-30 | EN+AR | **Service catalog** (menu): list the services. | 16 real services D-01..D-08, I-01..I-08, English and Arabic names. The 20 old `QA P3M7 …` entries are also listed, marked **Inactive** (the client wizard does not show them); ignore them. | | |
| UAT-AW-31 | EN | **Add** `D-09`, then `X-01`, then a repeat of `D-09`. | D-09 added as design; `X-01` refused (code must start with D- or I-); repeat refused (duplicate). | | |
| UAT-AW-32 | EN | Edit D-09 name/description, try to change its **code**. | Name saved; the code **cannot** be changed. | | |
| UAT-AW-33 | EN | In the catalog the button is called **Stop** (deactivate) and **Reactivate**. **Stop** D-09, then check the client wizard (the list is paged: use the next page or the Type filter to find D-09). | Gone from the wizard; running projects keep it. **Activate** brings it back. | | |
| UAT-AW-34 | EN+AR | **Lookups**: cities, property types, styles, space types: add `UAT City`, rename, deactivate. | Changes appear in the client wizard in AR and EN; inactive ones are hidden there. | | |
| UAT-AW-35 | EN | Add a lookup with an empty Arabic or English name. | Refused. | | |

## 5. Queue, search, assign

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-AW-36 | EN | **[Client]** creates and submits `UAT-AD-1` with D-01 + linked I-01 and `UAT-AD-2` with D-02. | Both appear in **Service queue** as **Submitted** (the implementation as **Waiting for design**). | | |
| UAT-AW-37 | EN | **Service queue**: filter by status (Submitted), by a bad status in the address (`?status=zzz`). | Filter works. An invalid status in the address should be refused or ignored (known: UAT-01, the drop-down shows `status.service.zzz`; write the result, do not log it again). The queue holds about 140 old QA services: search by your reference. | | |
| UAT-AW-38 | EN | Queue search by **reference** `PRJ-2026-…`. | Finds the service. | | |
| UAT-AW-39 | EN | Header **search** (opens **Platform search**; press Enter or "Go to results") (2+ characters): a reference, a project name, a client or freelancer name, an email (whole or start). | Results grouped: projects, services, clients, freelancers. One character refused. | | |
| UAT-AW-40 | EN | Open D-01 → **Assign**. Look at the list. | Only freelancers with that service and a **matching role**; implementer-only people are not offered a design. | | |
| UAT-AW-41 | EN | Choose `uat-designer` → **Send offer**. | Status **Pending acceptance**. A history row (who, when, from → to). Nothing sent to the client with the name. | | |
| UAT-AW-42 | EN | **[Designer]** accepts. Refresh. | **In progress**. | | |
| UAT-AW-43 | EN | Assign D-02 to `uat-designer`; **[Designer]** declines (reason). | Back to **Submitted**; history shows the decline and reason (admin only). | | |
| UAT-AW-44 | EN | Assign the same service twice at once (two tabs). | The second is refused: not available. | | |
| UAT-AW-45 | EN | Offers waiting more than 48 hours (ask the team to show one, or see the dashboard). | Listed on the dashboard as "older than 48 h". Write **Not run** if none. | | |

## 6. Hold, resume, reassign, cancel, unlink, extra revisions

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-AW-46 | EN | **Put on hold** a service in progress: reason 5 characters, then 10+. | Short refused; valid: **On hold**. **[Designer]** sees the reason and cannot deliver. | | |
| UAT-AW-47 | EN | **Resume**. | Back to the state before the hold. | | |
| UAT-AW-48 | EN | **Reassign** to `uat-implementer` or another designer, with a reason. | New offer to the new freelancer. The old one is **read-only** on their own rounds. History shows both. | | |
| UAT-AW-49 | EN | **Cancel** a service in progress with a reason (10+). | **Cancelled**. The freelancer sees the reason; a newly assigned freelancer sees the admin reasons. | | |
| UAT-AW-50 | EN | Cancel a design with a waiting implementation and choose **cancel both**; then another time choose **Unlink**. | Both cancelled / the implementation is unlinked and goes to the queue as a normal service (only an admin can unlink). | | |
| UAT-AW-51 | EN | Service with 3 revisions used: **Grant extra revisions**: 0, 6, 3 with no reason, 3 with a reason. | 0 and 6 refused (1–5 only); reason is required; 3 accepted and "revisions left" goes up. Audit row exists. | | |
| UAT-AW-52 | EN | Try to **accept the delivery on the client's behalf**. | Not possible: admins can only send reminders. | | |
| UAT-AW-53 | EN | A service **Completed**: open **Ratings** (list and service page). | Stars and comment visible to you only (the **Ratings** menu list shows freelancer, reference, stars, comment); average per freelancer. | | |
| UAT-AW-54 | EN | **Hide** a rating comment (with a reason). | The comment is hidden in the view; its **stars still count** in the average. | | |
| UAT-AW-55 | EN | **[Designer]** and **[Client]** look for ratings. | Neither can read ratings. | | |

## 7. Audit log, history, chat counters, dashboards

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-AW-60 | EN | **Audit log**: filter by date, entity, action, and by **Actor (user id)** (the filter takes an id, not a name; copy it from a row). Look for what you did above (invite, deactivate, catalog, hold, grant). | Each action: who, when, what; sign-ins appear. | | |
| UAT-AW-61 | EN | Open a service **History**. | Every status change and assignment in order: who, when, from → to. Nothing missing. | | |
| UAT-AW-62 | EN | **Chat** of a project: post a note. | Shown as **You** with a **Hide** button (the client and freelancer see "Platform team"). You get **unread counters** only; no notification for chat. | | |
| UAT-AW-63 | EN | **Hide** a freelancer's message with a reason (10+). | Client and freelancer see "message hidden by the platform team", no reason; audit has it. | | |
| UAT-AW-64 | EN | **Admin Home** tiles: services by status, oldest submitted, offers older than 48 h, revision-limit cases, workload per freelancer, unread chats. Click a tile. | Numbers match the queue and lists; tiles open filtered lists. | | |
| UAT-AW-65 | AR | Switch to Arabic and open Home, Queue, Catalog, Audit. | Mirrored; all texts translated; digits 0-9; nothing cut. | | |

## 8. Keyboard, 200% zoom, NVDA (see also `10d-client-web-accessibility.md`)

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-AW-66 | EN+AR | Sign in (with the MFA step) using only the keyboard; first **Tab** is "skip to content"; visible outline. | Works; no trap. | | |
| UAT-AW-67 | EN | Keyboard: queue filter, **Assign** dialog, **Hold**/**Cancel** dialogs, catalog form. | Focus goes into a dialog, stays inside, **Esc** closes it and focus returns. | | |
| UAT-AW-68 | EN+AR | Zoom **200%** (Ctrl +): sign-in, Home, queue table, a service page, catalog. | Menu usable; tables scroll or stack; no overlap; buttons reachable. Reset with Ctrl+0. | | |
| UAT-AW-69 | EN | NVDA (Ctrl+Alt+N): sign-in and the code step, then the queue table. | Fields have labels; errors announced; table read with column headings; status as text. | | |
| UAT-AW-70 | EN | NVDA: Assign / Hold dialogs and the search results. | Dialog title read, buttons named, results grouped and readable. Arabic voice check: **Not run** if no voice. | | |

## 9. Result sheet

| Part | Pass | Fail | Not run | Date | Browser |
|---|---|---|---|---|---|
| UAT-AW-01..70 | | | | | |

Do not delete the `uat-` data; the team removes it at go-live (`01-setup.md` §6). Sign-off is in the UAT sign-off document (M6).
