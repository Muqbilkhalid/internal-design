# p7 M5 – Mobile B4: chat, notifications, push, preferences, dashboard, project filters (verification)

Mobile Developer, 2026-12-22. **Code only: no Flutter SDK here, nothing was compiled, analyzed or run** (`flutter analyze` and `flutter test` not run). The client runs them on the Mac (`src/mobile/README.md` §8d; checklist `docs/testing/b4-test-cases/03-mobile-checklist.md`). No commits, no secrets.

## 1. Features and files (all under `src/mobile/`)

| Feature | Files |
|---|---|
| Live chat | `lib/features/chat/data/{chat_models,chat_api}.dart`, `application/chat_providers.dart`, `presentation/{chat_page,messages_page,chat_error_text}.dart`, `lib/core/realtime/realtime_client.dart` (SignalR behind `RealtimeClient`) |
| Notifications, badge | `lib/features/notifications/data/{notifications_models,notifications_api}.dart`, `application/notifications_providers.dart`, `presentation/notifications_page.dart`, shell badges in `features/shell/presentation/shell_scaffold.dart` |
| Push (flag off) | `features/notifications/application/push_service.dart`, `AppConfig.pushEnabled` / `appVersion`, `AuthController.signOut` (deletes the token first), `core/router/deep_link.dart` |
| Preferences | `application/preferences_controller.dart`, `presentation/preferences_page.dart` (route `/notifications/preferences`) |
| Dashboard | `features/dashboard/{data,application}/…`, `features/home/presentation/home_page.dart` |
| Project list search and filters | `features/projects/data/project_query.dart`, `searchProjects` in `projects_api.dart`, `projects_providers.dart`, `projects_list_page.dart`, `ProjectSummary` unread fields |
| Strings AR/EN | `lib/core/l10n/b4_strings.dart` (merged into the maps; the app uses hand-written maps, not ARB files, as in B1–B3), `format.dart` |
| Other | `app_router.dart`, `app_routes.dart`, `api_providers.dart`, `pubspec.yaml` (+`signalr_netcore`, `firebase_core`, `firebase_messaging`), README §8d |
| Tests | `test/features/b4/{b4_logic_test,b4_pages_test}.dart`, `projects_list_test.dart` (updated), `app_localizations_test.dart` (parity covers `b4_strings.dart`), `test/support/test_support.dart` (fakes) |

## 2. Endpoint to DTO mapping (checked against `docs/api/openapi.json`, 2026-12-22)

| Call in the app | openapi path | DTO |
|---|---|---|
| `ChatApi.messages` | `GET /api/v1/projects/{id}/messages?before&limit` | `ChatPageDto` (items `ChatMessageDto`, `ChatAttachmentDto`) |
| `ChatApi.send` | `POST /api/v1/projects/{id}/messages` | `SendMessageRequest {body, fileIds}` → `ChatMessageDto` |
| `ChatApi.markRead` | `POST /api/v1/projects/{id}/messages/read` | `MarkReadRequest {messageId}` → `ChatUnreadDto` |
| `ChatApi.unread` | `GET /api/v1/chats/unread` | `MyChatsUnreadDto` / `ChatUnreadItemDto` |
| upload chat file | `POST /api/v1/files` purpose `CHAT_ATTACHMENT` (existing B2 flow) | `FileDto` |
| open attachment | `GET /api/v1/files/{id}/url` | `DownloadLinkDto` |
| `NotificationsApi.list` | `GET /api/v1/notifications?page&pageSize&unreadOnly` | `PagedResultOfNotificationDto` / `NotificationDto` / `NotificationLinkDto` |
| `unreadCount` | `GET /api/v1/notifications/unread-count` | `UnreadCountDto` |
| `markRead`, `markAllRead` | `POST /api/v1/notifications/{id}/read`, `/read-all` | `MarkedReadDto` |
| `registerDevice` | `POST /api/v1/me/devices` | `RegisterDeviceRequest` → `DeviceDto` |
| `deleteDevice` | `DELETE /api/v1/me/devices/{token}` | 204 |
| `preferences`, `updatePreferences` | `GET`/`PUT /api/v1/me/notification-preferences` | `NotificationPreferencesDto`, `UpdatePreferencesRequest`, `PreferenceDto` |
| `DashboardApi.client` | `GET /api/v1/dashboard/client` | `ClientDashboardDto` (`ClientCountsDto`, `DraftProjectDto`, `ServiceSummaryDto`) |
| `ProjectsApi.searchProjects` | `GET /api/v1/projects` with `Status, Past, HasUnread, Q, Sort, Page, PageSize` | `PagedResultOfProjectSummaryDto` (`unreadMessages`, `lastMessageAt`, `lastMessagePreview`) |

Hub (not in openapi, documented in `p7-m1-verification.md` §1.2/§2.1): `/hubs/realtime`, methods `JoinProject`/`LeaveProject`, events `messageCreated`, `messageHidden`, `unreadChanged`, `unreadNotifications`. Not used: any endpoint outside openapi.json.

## 3. Behaviour (web live-chat fix copied)
- Token read again on every (re)connect; an expired token is refreshed first by a cheap authed call (the web 401 race).
- `join` starts the connection if needed and retries once; after a reconnect every joined project is joined again and the chat re-fetches the newest page.
- Events merge by id (REST answer + hub event show once); hub payload has no `projectId` (P7M4R-1), so events count only while the chat is open (one joined chat at a time).
- Chat stays open after project end; composer replaced by a notice when `canWrite` is false or a send returns 403 `chat_read_only`. Max 10 attachments, text ≤ 4000.
- Push: off unless `--dart-define=PUSH_ENABLED=true`; token registered after sign-in, deleted before sign-out clears the session; push data → `notificationTarget` (N-19 chat, serviceId → service, else project).
- Poll: counters re-read every 60 s as on the web.

## 4. Decisions and assumptions
1. Messages tab = project list sorted `-lastMessageAt` with an unread filter (own list instance), because `GET /chats/unread` lists only unread chats.
2. New `searchProjects` instead of changing `listProjects` (old method kept; existing tests/stubs unaffected except `projects_list_test`, updated).
3. Push payload keys assumed: `eventCode` (or `event`), `projectId`, `serviceId`; the route string in `NotificationLinkDto.route` is ignored (web route hint).
4. Notification list/open uses ids, so a deleted target shows the target screen's own 404 message.
5. Foreground push does not navigate; it refreshes the counters.
6. Session-expiry sign-out cannot delete the token (no session); the server drops stale tokens. Assumption.
7. Dates shown as `HH:mm` today, `d/M/yyyy HH:mm` otherwise, Western digits.
8. Arabic texts are drafts for the client.

## 5. Open points
- Never compiled: expect analyzer/build fixes. `signalr_netcore` API (`withAutomaticReconnect`, `onreconnected`, `invoke`) was written from memory; verify on the first run.
- Android: after `flutter create`, add the INTERNET permission already required; for push add the Google services plugin (README §8d). iOS push needs the capabilities and APNs key.
- A push tap while signed out is lost (goes to sign-in).
- `_disposed` guard exists in the chat controller for events, but a send finishing after the screen closed could still set state on a disposed notifier (low risk, check on the Mac).
- Hub payload lacks `projectId` (P7M4R-1, backend B5).
- Old `ComingSoonPage` is now unused (delete by hand).

## Tech Lead review

_2026-12-22, Tech Lead (short review, code read only; nothing compiled)._

Checked:
- **REST paths** used by the app against `docs/api/openapi.json`: `/chats/unread`, `/dashboard/client`, `/notifications` (+ `unread-count`, `{id}/read`, `read-all`), `/me/devices` (POST, `DELETE {token}`), `/me/notification-preferences`. All exist.
- **Hub contract** against `src/api/src/Platform.Api/Hubs/RealtimeHub.cs`: methods `JoinProject`/`LeaveProject`; events `messageCreated`, `messageHidden`, `unreadChanged {projectId, unread}`, `unreadNotifications {unread}`. Names and payloads match the server and the web (`src/web/src/features/chat/realtime.ts`).
- **Security**: push is off by default (`bool.fromEnvironment('PUSH_ENABLED')`), and no Firebase config files or keys are in the repo. `signOut()` deletes the device token *before* it clears the session, and errors there never block the sign-out (decision 2026-12-22). Sending stays on REST.
- **Push payload** keys `eventCode`, `projectId` and `serviceId` match the M1 rule (data message with the event code and ids only).

Findings:
- No blocking findings.
- **Medium (first run):** the `signalr_netcore` API calls were written from memory. Check them with `flutter analyze`/`flutter test` on the Mac (B4-MOB checklist).
- **Low:** a push tap while signed out is lost. Accepted for B4; revisit in B5.
- **Low:** delete the unused `ComingSoonPage` by hand.

**Verdict: approved for submission.**
