# B3 "Delivery & hand-over": demo script for the client / سيناريو العرض للعميل

Environment / البيئة: **local staging**: web http://localhost:5301 (API :5300). Arabic (RTL) is the default; the switch is at the top.
About 25 minutes. Walked through by QA on staging on 2026-12-22 with data named `qa-p6m6-*` (by API; see the last section).
Button names below are the English ones; in Arabic use the same place on the page.

الواجهة العربية (من اليمين إلى اليسار) هي الافتراضية، وزر اللغة في أعلى الصفحة. المدة نحو 25 دقيقة.
تم اختبار السيناريو على بيئة staging بتاريخ 2026-12-22 ببيانات `qa-p6m6-*` (عبر الـ API، التفاصيل في القسم الأخير).

## Before you start (team) / قبل البدء (للفريق)
1. Check http://localhost:5300/health/ready shows `Healthy`. / تأكد أن الصحة `Healthy`.
2. Admin password: **set by the presenter** with `Platform.DbTool set-password` (staging: `DSR_SECRETS_ID=dsr-platform-api-staging`,
   see `docs/testing/playwright-howto.md`). Never write it down. Admin sign-in needs an email code: open
   `%LOCALAPPDATA%\Platform\dev-outbox` (paste in Explorer) → `email` → newest file → copy `code` (valid 5 minutes).
   / كلمة مرور المشرف **يضعها مقدّم العرض**؛ رمز الدخول من مجلد dev-outbox (أحدث ملف في `email`).
3. Accounts (names `demo-...@dsr.local`; passwords **set by the presenter**): one **client** (sign up on the web, confirm the email from
   the outbox) and one **freelancer with both work roles, Designer and Implementer**, who covers the services *Interior design (D-01)*
   and *Implementation (I-01)* (admin → Freelancers → Add; open the invitation link from the outbox in a private window).
   Use three windows: client, freelancer, admin. / ثلاث نوافذ: عميل، مستقل (مصمم ومنفّذ)، مشرف.

## 1. Client creates the project (about 4 min) / العميل ينشئ المشروع
1. Client → **New project** → fill the wizard (see B2 demo, part 1). Choose two services: a design service (D-01) and an implementation
   service (I-01) **linked to that design** (the implementation waits for the design). **Submit**.
2. Project page: the design is **Submitted**; the implementation is **Waiting for design**.
   / التصميم «مُقدَّم» والتنفيذ «بانتظار التصميم».

## 2. Assign and accept (about 3 min) / الإسناد والقبول
1. Admin → **Service queue** → open the design → **Assign** → the freelancer → **Send offer** (status **Pending acceptance**).
2. Freelancer → **Offers** → open → **Accept offer**. Status **In progress**. / الحالة «قيد التنفيذ».

## 3. Delivery and revision (about 6 min) / التسليم والمراجعة
1. Freelancer → **My work** → the design → **Add link** (a web link; a file can be uploaded instead) → **Deliver** (round 1, with a note) → confirm.
   Status **Delivered**; the client is told "waiting for your review". / الحالة «تم التسليم».
2. Client → the design → see round 1 and its link → **Request revision** → write what to change (20+ characters). Status **Revision**.
   The service shows how many revisions are left (3 in total; an admin can grant 1–5 more with a reason).
   / العميل يطلب تعديلاً (3 جولات كحد أقصى).
3. Freelancer: the revision comment is shown → add a new link → **Deliver** (round 2). Client: the deliveries list shows **round 2 first**, then round 1.
   / تظهر الجولة الأحدث أولاً.
4. Client → **Accept delivery** → confirm. The design is **Completed**. / العميل يقبل التسليم: التصميم «مكتمل».

## 4. Hand-over (about 5 min) / تسليم الملف للتنفيذ
1. Freelancer (who holds both roles): the linked implementation now appears under **Offers** as a hand-over offer, without admin action
   (status **Pending acceptance**). **Accept**. Status **Pending client approval**.
   / يظهر عرض التنفيذ تلقائياً للمستقل نفسه؛ يقبله، فيصبح «بانتظار موافقة العميل».
2. Client: the implementation needs your action (badge). **Approve hand-over** (or **Decline**, with a reason). A client with several
   such services can approve them together from the list; each service is handled on its own. Status **In progress**.
   / العميل يوافق على التسليم (أو يرفض مع سبب).

## 5. Implementation, completion, rating (about 5 min) / التنفيذ والإكمال والتقييم
1. Freelancer → the implementation → add a link or a site picture → **Deliver**. Client → **Accept delivery**. Status **Completed**.
2. Client → **Rate** the freelancer: 1–5 stars and an optional comment. A rating is final (a second one is refused).
3. Admin → **Ratings** (or the service page): the stars and the comment are visible. **Only admins** see ratings: the freelancer and the
   client cannot read them. The admin can hide a comment; its stars still count in the average.
   / التقييم يراه المشرف فقط.
4. Admin → the implementation service → history: status rows and assignment rows (who, when, from → to).

## 6. Also available (optional, 3 min) / اختياري
Freelancer **Ask a question** before delivering, client **Reply** (the chat is in a later release). Admin **Grant extra revisions**
(1–5 at a time, reason required, audited). Interactive API docs: http://localhost:5300/scalar/v1.

## 7. What is not in B3 / ما ليس في هذه المرحلة
Notifications and chat (B4), payments, quotations, organizations, marketplace. The mobile app is code only until the client builds it
(`src/mobile/README.md` §8).

## Walk-through 2026-12-22 (QA, staging :5300) / نتيجة التجربة
Done by **API script** on staging (`workspace/p6m6/walk.mjs`: random admin password in memory via DbTool, email codes and invitation
token from the dev-outbox; accounts `qa-p6m6-cli-*`, `qa-p6m6-frl-*`). The web screens of these flows were checked in B3 M3/M5
(browser 110/110, AR + EN on dev); **not re-run in the browser on staging in this task**. Run 2 (clean), 15/15 pass. Run 1 had one
failure that was a script field name (`roundNo`), not a product bug.

| # | Script step | Result |
|---|---|---|
| S0 | Admin signs in with the email code from the outbox | PASS |
| S1 | Client signs up; freelancer (Designer + Implementer) accepts the invitation | PASS (201/201/200) |
| S2 | Project with design + linked implementation submitted: design SUBMITTED, implementation WAITING_FOR_DESIGN | PASS |
| S3 | Admin assigns the design: PENDING_ACCEPTANCE | PASS |
| S4 | Freelancer accepts: IN_PROGRESS | PASS |
| S5 | Link added, round 1 delivered: DELIVERED | PASS |
| S6 | Client requests a revision: REVISION | PASS |
| S7 | Round 2 delivered; the list has 2 rounds, round 2 first | PASS |
| S8 | Client accepts: design COMPLETED | PASS |
| S9 | Implementation offered to the same freelancer automatically (PENDING_ACCEPTANCE, `accept` allowed) | PASS |
| S10 | Freelancer accepts the hand-over: PENDING_CLIENT_APPROVAL | PASS |
| S11 | Client sees `needsMyAction`, approves: IN_PROGRESS | PASS |
| S12 | Implementation delivered and accepted: COMPLETED | PASS |
| S13 | Client rates 5 stars (implementation) and 4 stars (design) with comments | PASS (201/201) |
| S14 | Admin reads the rating (200); client and freelancer get 403 | PASS |
| S15 | Admin reads the implementation's history: 10 rows | PASS |

Notes: no UI wording was verified on staging; the button names in parts 1–5 come from the web locale files. Go-live cleanup: the
`qa-p6m6-*` accounts, projects and ratings (two runs, so two sets) on staging.
