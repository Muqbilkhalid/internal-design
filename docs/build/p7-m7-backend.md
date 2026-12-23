# p7 M7 t1 – Backend fixes

## Changes
| Item | Change | Files |
|---|---|---|
| B4-BUG-01 | An empty message (no body, no attachment) is now 400 with `code: body_or_attachment_required` (`errors.body = [body_or_attachment_required]`). Other chat validation stays `validation_failed`. | `Platform.Modules.Chat/Domain/ChatDomain.cs`, `Platform.Api/Problems/ApiProblems.cs` (status 400) |
| B4-BUG-02 | `GET /admin/search` also matches **email** (admin only): case-insensitive exact or prefix on `normalized_email` (`LIKE 'TERM%'`, no leading `%`, uses the unique index), in the `clients` and `freelancers` groups. Name hits come first; no duplicates. | `Platform.Modules.Assignments/Application/AdminSearchService.cs` |
| Hub event | `messageCreated` / `messageHidden` payload (the message DTO) now has `projectId`. There is no `serviceId`: the chat belongs to the project, not to a service. | `ChatModels.cs` (`ChatMessageDto.ProjectId`), `ChatService.cs` |

## Contract changes for web and mobile
- New error code `body_or_attachment_required` (400) on `POST /projects/{id}/messages`. Clients that test `validation_failed` for an empty message must also accept this code.
- `ChatMessageDto` (REST list/send and hub events) has a new field `projectId` (additive).
- Admin search: email text now finds people; the response shape is unchanged. `openapi.json` needs the re-export with the `projectId` field and the new error code (done by hand before, see context).

## Tests
- `Messages_are_validated_and_paged_by_cursor` (updated: 400 + `body_or_attachment_required`).
- `The_admin_search_also_matches_an_email_exactly_or_by_prefix_case_insensitively_and_not_in_the_middle` (new).
- Live hub test in `P7ChatApiTests` now asserts `projectId` on `messageCreated`.
- Digest and N-21 were already covered by `P7NotificationsApiTests`: `The_chat_digest_groups_unread_messages_per_recipient_respects_the_opt_out_excludes_admins_and_does_not_repeat`, `The_offer_reminder_fires_after_48_hours_once_per_window_…`, `The_client_reminder_fires_after_3_days_of_waiting_once_per_window_…`. They move the timestamps in the database instead of using a fake clock (the factory has no fake `TimeProvider`); they cover the 30-minute minimum age, no repeat, opt-out, admins excluded, and no repeat reminder inside the window. They passed in this run.

## Results
`dotnet build`: 0 warnings, 0 errors. `dotnet test`: Architecture 6/6, Unit 144/144, Integration 294/294 (total 444, 0 failed). No server left running.
