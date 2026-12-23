# B4 "Chat, notifications & dashboards": demo script / سيناريو العرض للعميل

Environment / البيئة: **local staging**: web http://localhost:5301 (API :5300). Arabic (RTL) is the default; the switch is at the top.
About 25 minutes. Walked through by QA on staging on 2026-12-23 with data named `qa-p7m7-*` (by API, see the last section).
Button names below are English; in Arabic use the same place on the page.

الواجهة العربية (من اليمين إلى اليسار) هي الافتراضية، وزر اللغة في أعلى الصفحة. المدة نحو 25 دقيقة.
تم اختبار السيناريو على staging بتاريخ 2026-12-23 ببيانات `qa-p7m7-*` (عبر الـ API، التفاصيل في القسم الأخير).

## Before you start (team) / قبل البدء
1. `http://localhost:5300/health/ready` shows `Healthy`. / الصحة `Healthy`.
2. Admin password is **set by the presenter** with `Platform.DbTool set-password` (staging: `DSR_SECRETS_ID=dsr-platform-api-staging`). Never write it down.
   Admin sign-in needs an email code: open `%LOCALAPPDATA%\Platform\dev-outbox` → `email` → newest file → `code` (valid 5 minutes).
   / رمز الدخول من مجلد dev-outbox (أحدث ملف في `email`).
3. Accounts, by role and email only (passwords set by the presenter): **client** (`demo-client@dsr.local`), **freelancer** with both roles
   (`demo-freelancer@dsr.local`) and a **second freelancer** (`demo-freelancer2@dsr.local`) for the reassignment step, **admin** (`admin@dsr.local`).
   Four windows: client, freelancer, second freelancer (optional), admin.
4. One project with a design service **In progress** (create, submit, assign, accept as in the B3 demo, parts 1–2).

## 1. Chat: client, freelancer, admin (about 8 min) / المحادثة
1. Client → open the project → **Chat**. Type a message and **Send**. / العميل يرسل رسالة.
2. Freelancer window: the project list shows an **unread** badge and the message arrives **without reload**; the bell count goes up.
   Open the chat: the badge clears. / تصل الرسالة دون إعادة تحميل وتظهر شارة غير مقروء.
3. Client attaches an image (paperclip, up to 10 files) and sends. Freelancer opens the attachment. A client of another project cannot open it (404).
4. Freelancer replies. Client sees the reply with the freelancer's name (the name is hidden while the offer is still pending).
5. Admin → project → Chat: post a note (shown with the Admin role). Admins get unread counters only, no notifications.
6. Admin **Hide** on the freelancer's message with a reason (min. 10 chars). Client sees "message hidden" with no text and no reason; the audit log has the event.
7. Empty message: **Send** with nothing typed is refused (400 `body_or_attachment_required`).
8. Admin → service → **Reassign** to the second freelancer, with a reason. First freelancer: the chat opens but the box is **read-only** ("you can read but not write"); the new freelancer can write.
   / بعد إعادة الإسناد يقرأ المستقل السابق فقط.

## 2. Notifications (about 5 min) / الإشعارات
1. Bell in the header shows the unread count (updates live). Open **Notifications**: list newest first, click an item → opens its page and marks it read; **Mark all read** → count 0.
2. **Preferences** (Account → Notifications): turn **Chat messages: email** off, **Save**, reload: the choice is kept.
   **Workflow** notifications have no off switch (API answers 400 if you try). Admin and freelancer keep in-app notifications.
3. Digest: unread chat messages older than 30 minutes produce one email per recipient (not for admins, not for opt-outs). Check the newest `email` file in dev-outbox. (Covered by backend tests.)

## 3. Dashboards (about 5 min) / لوحات المعلومات
1. **Client home**: needs-my-action, drafts, to rate, counts by status, services awaiting me, unread messages. Click a tile → filtered project list (filter kept in the URL).
2. **Freelancer home**: offers to answer, active work, waiting on the client, completed, unread messages. **No rating** is shown to the freelancer.
3. **Admin home**: tiles, services by status, oldest submitted, offers older than 48 h, revision-limit cases, workload per freelancer, unread chats.
4. A client opening the admin dashboard gets 403 / is redirected.

## 4. Admin search and filters (about 4 min) / البحث والفلاتر
1. Admin → search box (header, 2+ characters). Search by **project reference** (`PRJ-2026-…`), by a **name**, and by an **email** (exact or start of the address, any case). Results are grouped: projects, services, clients, freelancers.
2. A single character is refused (400). Admin → **Service queue**: filter by status (e.g. Submitted); an invalid status is refused. Admin → **Clients**: search box.

## Known issues at the time of the walk-through
- `/admin` at 360 px (phone) overflows by 50 px because of the header row (B4-BUG-04 reopened): use a normal window for the demo.
- On the dev server the freelancer bell badge does not show; staging is fine (use staging).

## Walk-through result (QA, staging, API) / نتيجة التجربة
Done by API with `qa-p7m7-*` data on 2026-12-23. The browser steps are covered by `b4-live.spec.ts` (4/4 pass); layout at 360 px fails (above).

| Step | Result | Note |
|---|---|---|
| 1.1–1.2 send, unread, mark read | PASS | unread 1 → cleared after read |
| 1.3 attachment (`fileIds`) | PASS | freelancer 200, other client 404 |
| 1.4 reply visible with name | PASS | |
| 1.5 admin posts | PASS | role ADMIN |
| 1.6 admin hides | PASS | client sees hidden, no text, no reason |
| 1.7 empty message | PASS | 400 `body_or_attachment_required` |
| 1.8 reassign → read-only | PASS | 403 `chat_read_only`, list 200, `canWrite` false; new freelancer 201 |
| 2.1 bell live + list + read all | PASS | `messageCreated` and `unreadNotifications` over WebSocket; count 8 → 0 |
| 2.2 preferences, WORKFLOW 400 | PASS | chat email off saved; WORKFLOW cannot be changed |
| 2.3 digest | NOT RUN | backend tests only |
| 3.1–3.4 dashboards, 403 | PASS | |
| 4.1 search reference, name, email | PASS | |
| 4.2 filters | PASS | queue by status 200, invalid 400, clients search 200 |
