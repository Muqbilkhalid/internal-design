# p7 M7 – Mobile: keep a push tap received while signed out

Code only (no Flutter SDK on this server): `flutter analyze` and `flutter test` were **not run**.

## Behaviour
- The app listens for push taps from start-up, also while signed out or while the session is being restored
  (`PushService.listenForTaps()`, no permission prompt, no token). `unregister()` no longer stops it.
- A tap while not `AuthSignedIn` is saved as **ids only** (kind, projectId, serviceId, user id, time) in the local
  preferences. Only the latest tap is kept.
- Which user: a push carries no user, so the tap is tied to the last account signed in on this device
  (`last_signed_in_user_id`, written when a client session opens). If nobody ever signed in here, nothing is saved.
- After sign-in the shell takes the pending link once. It opens only if the signed-in user id is the same and it is
  under 24 h old; otherwise it is dropped (different account, older, malformed). The store is always cleared on read.
- "Allowed": the screen loads with the new session, so the server decides (403/404 shows the normal error page).
- Account deletion forgets the last user id and any pending link.
- Chat: `ChatMessage.projectId` is read; `messageCreated` / `messageHidden` for another project are ignored (events
  without `projectId`, from an older server, are accepted as before).

## Files (`src/mobile`)
- New: `lib/features/notifications/application/pending_link.dart` (store + `pendingLinkCaptureProvider`),
  `test/features/b4/pending_link_test.dart` (8 store cases + projectId parsing).
- Changed: `push_service.dart` (`listenForTaps`, Firebase init guarded), `app.dart` (starts the capture),
  `core/auth/auth_controller.dart` (remember user, forget on deletion), `shell_scaffold.dart` (opens the pending link),
  `chat_models.dart`, `chat_providers.dart`.
- Any test double that `implements PushService` needs `listenForTaps()` (none exist in the repo today).

## Manual check on the client's Mac (push on, Firebase files in place)
1. Sign in as client A, then tap **Sign out**. Send a chat message to A's project from the web. Tap the push
   banner (the app opens on sign-in). Sign in as **A**: the project chat opens once.
2. Repeat, but sign in as client **B**: the app opens on Home, nothing from A's project.
3. Repeat, wait over 24 h (or set the device clock forward a day), sign in as A: Home, no chat.
4. Cold start: sign out, kill the app, tap the push: sign in as A: chat opens.
5. Signed in, app in background, tap a push: opens at once (unchanged). Foreground push still only updates counters.
6. Open the chat of project 1 and have project 2 receive a message: nothing appears in chat 1.
7. Delete the account: sign up again: no old link opens.
