# p7 M1 – Backend: chat, notifications, reminder jobs (verification)

_Status: t1 (chat REST) done 2026-12-22. §1.x Hub (t2), §2 Notifications and §3 Jobs are not started._

## 1. Chat

### 1.1 REST part (task t1)

Code: `src/api/src/Platform.Modules.Chat` (`Domain/ChatDomain.cs`, `Application/ChatAccess.cs`, `ChatService.cs`, `ChatModels.cs`,
`ChatModule.cs`) and `Platform.Api/Controllers/ChatController.cs`. Registered in `Program.cs` (`AddChatModule` + model assembly).
Requirements: FR-53..FR-55 (FR-56 real time = t2), DA-02, BR-27, AUD-07.

**Migration: none.** `conversations`, `chat_messages`, `chat_message_attachments` and `chat_read_markers` already exist in the base SQL
(ERD §2.9, `02_services_workflow_chat_audit.sql`, trigger `trg_chat_messages_immutable` in `03_…`). The module only maps them
(`ExcludeFromMigrations`). Nothing was applied to dev; the dev database was used by the tests only.

**Endpoints** (`/api/v1`, all need a token; non-participants get 404):

| Method and path | Who | What |
|---|---|---|
| `GET /projects/{id}/messages?before=<seq>&limit=1..100` | client own · freelancer with access · admin | Newest first. Answer `{ items, nextBefore, unread, canWrite }`. `nextBefore` is the cursor (null at the end) |
| `POST /projects/{id}/messages` `{ body?, fileIds? }` | same, except a reassigned freelancer | 201 message. 400 validation, 403 `chat_read_only`, 404 |
| `POST /projects/{id}/messages/read` `{ messageId? }` | same (read access) | Marker moves forward only. Answer `{ projectId, lastReadSeq, unread }` |
| `GET /chats/unread` | any role | `{ totalUnread, items[{ projectId, projectReference, projectTitle, unread, lastMessageAt }] }`, only chats with unread messages |
| `POST /admin/messages/{messageId}/hide` `{ reason }` | admin | 200 message. 400 reason not 5–500 characters, 404, 409 `already_hidden` |

No edit or delete endpoint exists. Attachments: upload with `POST /files` (purpose `chat_attachment`), then send the ids; read
through the existing `/files/{id}/url` and `/content`.

**Rules**
- One chat per submitted (non-DRAFT) project; the `conversations` row is created on first use (get-or-create, unique index; lost race re-reads).
- Access (DA-02, `ChatAccessResolver`): client = owner; admin = every submitted project; freelancer = a service currently offered or assigned
  to them (not DRAFT/CANCELLED). A **reassigned** freelancer (an assignment ended with `REASSIGNED`) can read messages created up to the end
  of their assignment, cannot write (403 `chat_read_only`) and gets no unread counters. A freelancer who declined has no access.
- Message: text 1–4000 characters (trimmed) and/or 1–10 distinct attachments; empty is 400 `body_or_attachment_required`.
  An attachment must be the sender's own file, purpose `CHAT_ATTACHMENT`, scanned `CLEAN` and not attached before
  (`FileService.FindAttachableAsync`); a pending or infected file is 400 `file_not_available` and nothing is saved.
- `seq` comes from an `UPDATE … RETURNING` on the conversation row inside the transaction (row lock: no gaps, no duplicates; tested with 8 parallel senders).
- Sender id, name, role (`CLIENT|FREELANCER|ADMIN`, stored at send time) and time on every message.
- Names: a client does not see the name of a freelancer who only has a pending offer (`senderName` null until acceptance); a freelancer does not
  see other freelancers' names (BR-27); admins see all.
- Hide: sets the hide columns (allowed by the trigger) and writes one `audit_log` row (`CHAT_MESSAGE_HIDDEN`, entity `CHAT_MESSAGE`, reason, project,
  no message text). Non-admins get `isHidden: true`, no text, no attachments and no reason; admins get the text, `hiddenReason`, `hiddenAt`.
  The attachments of a hidden message are readable by admins only (and by their uploader).
- Unread = messages after the user's `last_read_seq`, not sent by the user, not hidden (ERD §2.9).
- Hook: `IChatEvents` (`MessageCreatedAsync`, `MessageHiddenAsync`) called after the save; default `NoOpChatEvents`; a failing handler is logged and
  never fails the request. t2 (SignalR) and N-19 plug in here.

**Other changes:** `ApiProblems.StatusFor`: `chat_read_only` → 403. `AssignedFreelancerFileAccessRule` and `ProjectFileAccessRule` now skip
`CHAT_ATTACHMENT` files so only the chat rule decides (found by the hide test: a hidden attachment was still readable). New
`ChatAttachmentFileAccessRule`. `Platform.UnitTests.csproj` references the Chat module. The empty `Class1.cs` of the Chat module is a comment only
(delete by hand with the other empty folders, B3R-1).

**Tests** (`dotnet test Platform.slnx`, 2026-12-22): unit 144 passed (13 new, `P7ChatUnitTests`), architecture 6 passed, integration 196 passed
(11 new, `P7ChatApiTests`, users `qa-p7m1-*`, removed afterwards). Total 346, 0 failed. The new integration tests cover: client / current
freelancer / admin talking, newest-first order, role and time; another client and an unrelated freelancer (404 on list, send, read); no token (401);
DRAFT project (404); offered freelancer name hidden then shown; reassigned freelancer (old messages only, 403 on send, no counters) and the new
freelancer not seeing the old one's name; validation and cursor paging; 8 concurrent senders; attachments (readable by participants only, reuse,
foreign file, wrong purpose); pending-scan and infected files rejected; hide with audit row, hidden attachment, double hide 409, non-admin 403;
unread counters, mark read never moving back, hidden and own messages not counted.

**Decisions and assumptions (for the Tech Lead)**
1. Newest-first order as asked (the contract's chat note says oldest-first; the clients reverse the page). Cursor = `seq`, not message id.
2. Mark read takes `messageId` (contract) and also accepts no body = latest.
3. Reassigned freelancer: read-only up to the end of their assignment (DA-02 "not new messages"). A decline gives no access.
4. Chat stays open after a project is COMPLETED or CANCELLED (the SRS does not close it). Assumption.
5. Max 10 attachments per message (no SRS value). Hide reason 5–500 characters (column is `varchar(500)`).
6. No `Idempotency-Key` on send and no per-user rate limit yet; add both with the hub if abuse is seen.
7. The `ProjectSummaryDto` fields of contract addition G2 (`unreadMessages`, `lastMessageAt`, `lastMessagePreview`, `?hasUnread`) are **not** done:
   `GET /chats/unread` gives the counters now; G2 goes to M2 with the dashboards. `ChatRules.Preview` is ready.
8. The conversation is created lazily, not at submission (no change to the submit code); a project with no messages has no row.

### 1.2 Hub (task t2, done 2026-12-22)

Code: `Platform.Api/Hubs/RealtimeHub.cs` (hub, `SubUserIdProvider`, `SignalRChatEvents`), wiring in `Program.cs`; `IChatEvents` got a third
method `MessagesReadAsync`; `ChatService.RecipientsAsync` builds the per-recipient copies.

**Endpoint:** `/hubs/realtime` (the contract's path; the chat events are its first users, notifications reuse it later).
**Auth:** the normal bearer scheme (same `ActiveUserGuard`: deactivated or deleted users are rejected as on REST; admin needs the `mfa` claim).
Only on the hub path the token is also read from `?access_token=` (WebSockets cannot send headers); the query token is ignored on REST (tested).

**Client to server:** `JoinProject(projectId)` and `LeaveProject(projectId)`. No send method: sending stays `POST /projects/{id}/messages`.
Join runs the REST access check (`ChatAccessResolver`): non-participant, draft or unknown project gives `HubException("not_found")`;
a reassigned (read-only) freelancer gets `HubException("chat_read_only")`.

**Server to client** (pushed after the REST write is saved; a failing push is logged and never fails the REST call):
| Event | Payload | Sent to |
|---|---|---|
| `messageCreated` | `ChatMessageDto` (same as REST) | every current participant who joined |
| `messageHidden` | `ChatMessageDto` (hidden: no text and no attachments for non-admins; admins get text and `hiddenReason`) | same |
| `unreadChanged` | `{ projectId, unread }` | every participant except the sender (created), all participants (hidden), the reader on mark-read (their other devices) |

**Groups and shaping:** one group per participant and project, `project:{projectId}:user:{userId}`, because the name rules (offered freelancer,
BR-27) and the hidden rule differ per viewer. `unreadChanged` goes to `Clients.User(sub)`.
**Live connections after access is lost:** the recipients are computed from the database for every event with the REST rule (client, freelancers
currently offered or assigned, active admins), so a reassigned freelancer stops receiving at once even though the connection and the group
remain; joining again is refused (`chat_read_only`). No connection tracking is needed, which also works with several instances.
**Backplane:** `SignalR:Redis:ConnectionString` (env `SignalR__Redis__ConnectionString`). Empty (default, local and staging) = single instance;
set in the cloud = Redis backplane, channel prefix `platform`. Package `Microsoft.AspNetCore.SignalR.StackExchangeRedis` 10.0.16 is added
(tech-stack.md allows Redis for this); untested against a real Redis (none here), only wired.
**CORS:** none was configured before (the web app calls through its own origin). `Cors:AllowedOrigins` (array) is now optional config with credentials
allowed (needed by SignalR); empty = no CORS. The Vite dev proxy must forward `/hubs` with `ws: true` (web task).

**Tests** (`P7ChatApiTests`, long-polling transport through the test server, token in the query): 4 new. Client, assigned freelancer and admin all
receive `messageCreated`, an unrelated freelancer and another client cannot join (`not_found`) and receive nothing (also no `unreadChanged`); the
unread push goes to the others and not the sender, mark-read updates the reader; no send method; no token or a bad token cannot connect, and the
query token is refused on REST; the hidden event is shaped per viewer; a reassigned freelancer on an open connection gets nothing and cannot
re-join. Whole solution: see the result line in the task answer (build and all tests pass).

**Decisions:** per-user groups instead of one `project:{id}` group (per-viewer shaping); WebSockets themselves were not exercised by the tests
(the server code is transport-independent); chat events are not rate limited.

## 2. Notifications

Task t3, done 2026-12-22. FR-57..FR-60, SRS §7.

### 2.1 How it works
- **Raising:** `IDomainEvents` (SharedKernel) writes an `outbox_messages` row in the caller's unit of work. `ServiceStatusChanger` raises the events of every transition (`TransitionEvents`: T-03→N-02, T-04→N-03, T-05→N-04, T-06→N-05, T-07→N-08, T-08→N-06, T-09/10→N-07, T-11→N-09, T-12→N-10, T-13/15→N-11, T-14→N-12 (+N-13 when the limit is reached), T-16→N-15, T-17/18→N-16, T-19/20→N-17, T-21→N-02 + N-18). `ProjectsService.SubmitAsync` raises N-01, `GrantRevisionsAsync` N-14, chat messages N-19 (`NotificationChatEvents`, after the commit). Payloads hold ids and codes only.
- **Dispatcher** (`NotificationDispatcher`): `ProcessOutboxAsync` claims due `N-*` rows (lease 5 min, back-off, DEAD after 5), resolves recipients (`PlanAsync`), writes in-app rows and one `notification_dispatches` row per email/push; `SendDueAsync` sends them (retries, idempotency key `{outbox}:{user}:{channel}`). Runs in the API as `NotificationBackgroundService` every 3 s (`Notifications:WorkerEnabled`, `PollSeconds`); the unread counter goes out as SignalR event `unreadNotifications` `{unread}`.
- **Rules:** actor never notified; only ACTIVE users; push only to users with the CLIENT role, data message with event code + projectId/serviceId only; email skipped (dispatch `SKIPPED`) when the user turned the category off or has no email; push `SKIPPED` without a device. Texts are rendered at read/send time in the user's current language; N-03 shows the freelancer name to the client only; N-18 never names the new freelancer; offers (N-02) are never sent to the client.

### 2.2 Endpoints (`NotificationsController`, `/api/v1`)
| Endpoint | Role | Notes |
|---|---|---|
| `GET /notifications?page&pageSize&unreadOnly` | any | `PagedResult<NotificationDto>` newest first: `id, eventCode, title, body, createdAt, readAt, isRead, link{entityType, projectId, serviceId, route}` |
| `GET /notifications/unread-count` | any | `{unread}` |
| `POST /notifications/{id}/read`, `POST /notifications/read-all` | any | `{marked, unread}`; someone else's id = 404 |
| `POST /me/devices` `{token, platform android\|ios, appVersion}` | Client | upsert; a token moves to the last client; 400 `validation_failed` |
| `DELETE /me/devices/{token}` | Client | 204 always; deletes only the caller's token |
| `GET/PUT /me/notification-preferences` | any | `{items:[{category, channel:EMAIL, enabled}]}`; only `CHAT_MESSAGES`, `REMINDERS`; others 400 `validation_failed` |

### 2.3 Event → recipients → channels (as built; IA in-app, EM email, PU push clients only)
N-01 admins IA,EM · N-02 freelancer IA,EM · N-03 client IA,EM,PU + admins IA · N-04 admins IA,EM · N-05 freelancer IA,EM + admins IA · N-06 client IA,EM,PU · N-07 freelancer IA,EM + admins IA (T-10: IA,EM) · N-08 admins IA,EM · N-09 client IA,EM,PU · N-10 freelancer IA,EM · N-11 client IA,EM,PU · N-12 freelancer IA,EM + admins IA · N-13 client IA + admins IA · N-14 client IA,PU + freelancer IA,EM · N-15 client IA,EM,PU + freelancer IA,EM + admins IA · N-16 client IA,EM,PU + freelancer IA,EM · N-17 client IA,EM,PU + freelancer IA,EM + admins IA · N-18 previous freelancer IA,EM + client IA,PU · N-19 client and assigned freelancers IA (+PU client) · N-21 OFFER_48H freelancer IA,EM + admins IA; CLIENT_3D client IA,EM,PU + admins IA · N-22 the user EM. N-20 removed. Templates: `NotificationTemplates` (AR/EN drafts, client approves the Arabic). Dev senders write to `%LOCALAPPDATA%\Platform\dev-outbox\{email,push}`.

### 2.4 Migration
None: `outbox_messages`, `notification_dispatches`, `notifications`, `notification_preferences`, `user_devices` already exist in the initial schema; the module only maps them.

### 2.5 Tests
`P7NotificationsApiTests`: 55 cases (rules table 23 + 26 dispatcher recipient/channel cases for every N-event and variant + actor/push-clients-only, deactivated, workflow end-to-end with language AR/EN, hold/cancel, decline/reassign, chat N-19, preference opt-out, workflow category 400, inbox authorization, devices). Integration project 60 → whole run: unit 144, architecture 6, integration 260, all pass. Data `qa-p7m1-*`, cleaned up by the test.

### 2.6 Decisions and assumptions
- Admins are **not** notified of chat messages (SRS says "other participants"; admins use the unread counters). Assumption.
- The email opt-out is effective for N-21 now; N-19 has no email until the 30-min digest (t4).
- N-22 (invitation/verification/OTP) keeps using the existing senders; the rule and template exist but those flows are not routed through the outbox. Adding a service to an ACTIVE project (T-01) raises no N-01.
- Sign-out does not remove the push token (the app calls `DELETE /me/devices/{token}`); account deletion already deletes devices/preferences/notifications.
- Route hints assume the admin routes are prefixed `/admin`. Dispatcher runs in the API; move to the worker with the Redis backplane in the cloud.
- Left for t4: N-21 scheduling (48 h offers, 3-day client inactivity) and the chat email digest.

### 2.7 PM-accepted assumptions (2026-12-22)
- No chat notifications for admins, to avoid noise; admins see the unread counters.
- No N-01 when a service is added to an active project.
- The app deletes the push token on sign-out (`DELETE /me/devices/{token}`).
- N-22 uses the existing senders (invitation, verification, OTP), not the outbox.

## 3. Jobs (task t4, done 2026-12-22)

### 3.1 Jobs and schedules
Code: `ReminderJobs` (Notifications module), run by `NotificationHostedService` together with the outbox dispatcher.
| Job | What | Default schedule |
|---|---|---|
| `RemindPendingOffersAsync` (a) | services in PENDING_ACCEPTANCE with a freelancer and `status_changed_at` older than 48 h → N-21 `OFFER_48H` (freelancer IA,EM; admins IA) | every 60 min |
| `RemindInactiveClientsAsync` (b) | services in DELIVERED, AWAITING_CLIENT or PENDING_CLIENT_APPROVAL for more than 3 days → N-21 `CLIENT_3D` (client IA,EM,PU; admins IA) | every 60 min |
| `SendChatDigestsAsync` | one email per recipient with the count of chat messages that stayed unread for 30 min, per project reference (no message text); template `notif.N-19.digest`, AR/EN | every 30 min |

### 3.2 Config keys (`appsettings` / environment, no secrets)
`Notifications:DispatcherHost` = `Api` (default) | `Worker` · `Notifications:WorkerEnabled` (default true; tests set false) · `Notifications:PollSeconds` (3) · `Notifications:Jobs:OfferHours` (48) · `ClientInactiveDays` (3) · `DigestMinAgeMinutes` (30) · `DigestLookbackDays` (7) · `ReminderIntervalMinutes` (60) · `DigestIntervalMinutes` (30).

### 3.3 Idempotency
- Reminders: the N-21 outbox row is the marker. A service gets a new reminder only when none of that variant was raised in the last window (48 h / 3 days), so repeated runs and several instances do not repeat it; a service that stays waiting is reminded again each window. A new offer or status change resets `status_changed_at`.
- Digest: `chat_read_markers.digest_notified_seq` (existing column). The marker moves before the send (at most once). A user with the chat email off, or without an email, still moves the marker, so turning it on later does not flood. Own messages, hidden messages and messages already read are not counted. Admins are never digested.

### 3.4 Dispatcher host switch
`Notifications:DispatcherHost` decides which host registers `NotificationHostedService` (dispatcher + both jobs): `AddNotificationHost(config, "Api")` in the API, `"Worker"` in the Worker; the other registers nothing, so it never runs twice. Locally: `Api`. For the cloud set `Worker` on both hosts. The Worker needs `ConnectionStrings:App` (the app role, like the API) and `ConnectionStrings:Retention` (purge), through user-secrets or environment variables. Worker limits: email and push use placeholder `LoggingSenders` until the providers exist, and the SignalR `unreadNotifications` event is a no-op there (the web app reads `GET /notifications/unread-count`; a Redis backplane would be needed to push from the Worker).

### 3.5 Migration
None: no new column was needed (outbox row and `digest_notified_seq` are the markers). Nothing to apply to staging.

### 3.6 Tests
`P7NotificationsApiTests` now 66 cases (+11): offer reminder (not at 47 h, fires at 49 h, once per window, recipients, next window raises again), client reminder (not at 71 h, fires at 73 h, once, recipients), digest (30-min age, grouping per recipient, no text, admin excluded, no repeat, opt-out without flooding, read messages skipped), host switch (3 cases). Whole run: unit 144, architecture 6, integration 266, all pass. One earlier full run showed `B2ProjectsApiTests.References_links_files_and_edit_rules` failing once after a failed clean-up of my own test (since fixed); it passes alone and in the repeat run.
