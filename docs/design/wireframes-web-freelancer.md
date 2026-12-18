# Wireframes: freelancer web app

Version 0.1 · 2026-12-17 · UI/UX Designer · P1 / M5 / t3

| Item | Value |
|---|---|
| Covers | FW-01..FW-09, DLG-07..DLG-09 (plus the shared AU-01, AU-09..AU-11 and SH-01/SH-02 in `wireframes-web-client.md`) |
| Final mockups | `screens/web-freelancer-offer.html`, `screens/web-freelancer-workspace.html` (AR/EN toggle) |
| Conventions | As in `wireframes-web-client.md`: drawn in RTL, `(aA)` = the button is shown only if the action is in `allowedActions` |

**Rules specific to the freelancer**
- **No ratings anywhere** (OQ-5, Q-UX-1): no rating tile, no stars on their profile, and no N-20 notification.
- **No client contact details** (DA-03). The client is shown by first name only, "Abdullah / عبدالله" **[ASSUMPTION-UX]**. The **site address** is hidden on the offer (city and district only) and shown after acceptance (architecture §3).
- **After reassignment** (DA-02, BR-18), a past service stays under My work › Past as read-only: own deliverables and history only, with no chat access to new messages.

### Shell
The same as the client shell. Side nav: Home / الرئيسية · Offers / العروض (count) · My work / أعمالي · Messages / الرسائل · Notifications · Account.

---

### FW-01 Home · `/freelancer` · UC-22 · FR-68
```
 مرحبًا سارة                                   أدوارك: مصممة · منفّذة
 ┌ عروض بانتظارك 2 ┐┌ أعمال نشطة 3 ┐┌ بانتظار العميل 1 ┐┌ مكتملة 14 ┐   (no rating tile)
 عروض جديدة
  ⓗ تنفيذ متكامل · الرياض · فيلا 420 م² · عرض استكمال · منذ 3 ساعات     [عرض ›]
  تصميم المطبخ · جدة · شقة 160 م² · منذ يوم                             [عرض ›]
 أعمالك النشطة
  التصميم الداخلي · فيلا العائلة   [قيد التعديل] الجولة 2 من 3          [فتح ›]
```
- The tiles link to the filtered lists. An offer older than 48 h has the tag "Waiting 2 days / بانتظار منذ يومين".
- Empty: "No offers right now. The platform team will send you work that matches your services."
- Loading: tile skeletons. Error: ErrorState.

### FW-02 Offers list · `/freelancer/offers` · UC-08
- A table (cards below md) with: Service · Type · City · Property · Area · Offered (relative) · Tag (Hand-over / استكمال) · ›.
- Sorted oldest first. Empty: "No offers right now".

### FW-03 Offer detail · `/freelancer/offers/:serviceId` · UC-08 · FL-06 · **mockup: `screens/web-freelancer-offer.html`**
```
 العروض › تنفيذ متكامل
 تنفيذ متكامل  [بانتظار القبول] [استكمال]          PRJ-2026-000087-S02
 ┌ ℹ عرض استكمال: أنت من صمّم هذا المشروع. إذا قبلت سيُطلب من العميل الموافقة. ┐
 ┌ main ─────────────────────────────────────┐ ┌ decision card (sticky) ───┐
 │ ملخص المشروع                              │ │ هل تقبل هذا العرض؟          │
 │ شقة · جدة · حي الروضة · 160 م² · طابق 1   │ │ [P قبول العرض]              │
 │ (العنوان التفصيلي يظهر بعد القبول)         │ │ [S اعتذار]                  │
 │ المتطلبات «…»                             │ │ عُرض عليك منذ 3 ساعات        │
 │ الأنماط: عصري، نجدي                        │ └────────────────────────────┘
 │ المساحات: مجلس×1، غرف نوم×3 …              │
 │ الميزانية 50,000 – 80,000 ر.س · التاريخ    │
 │ ملاحظة العميل على الخدمة «…»               │
 │ المراجع (5) [thumb][thumb]…                │
 │ التصميم المرتبط: التصميم الداخلي (مكتملة)  │
 │   التسليم النهائي › (hand-over only)       │
 └───────────────────────────────────────────┘
```
- **Accept** (`accept`) opens a confirmation:
  - Normal offer: "Start working on this service? / بدء العمل على هذه الخدمة؟", then a toast and FW-05.
  - Hand-over offer: "Accept the implementation? The client will be asked to approve you before work starts". After it, the page shows the PENDING_CLIENT_APPROVAL state: "Waiting for the client's approval / بانتظار موافقة العميل", with no actions.
- **Decline** (`decline`) → DLG-07.
- **States:**
  - Offer withdrawn while viewing (reassigned or cancelled) → 404 page "This offer is no longer available".
  - 409 → banner.
- AR/EN: the decision card sits at the end side (left in AR). The budget uses the SAR format of §6.7.

### FW-04 My work · `/freelancer/work` · UC-22
- Tabs: Active (In progress, Revision, Awaiting client, Delivered, Waiting client approval) · On hold · Completed · Past (reassigned away, read-only).
- Columns: Service · Project · City · Status · Round / revisions · Updated · ›. Filters: type, status, city, dates.
- Empty per tab, for example "No completed work yet".

### FW-05 Service workspace · `/freelancer/work/:serviceId` · UC-09, UC-11, UC-22, UC-25 · FL-07/08 · **mockup: `screens/web-freelancer-workspace.html`**
```
 أعمالي › التصميم الداخلي · فيلا العائلة
 التصميم الداخلي [قيد التعديل]  التعديلات 1 من 3          [S اسأل العميل (aA)]
 ┌ revision request (clay) ─────────────────────────────────────────────┐
 │ طلب العميل تعديلات (الجولة 1) · 10 ديسمبر                           │
 │ «يرجى تغيير لون الجدار الرئيسي في المجلس إلى درجة أفتح…»            │
 └───────────────────────────────────────────────────────────────────────┘
 (التسليم الحالي) (ملخص المشروع) (التسليمات السابقة) (السجل)
 ┌ Draft round: التسليم 2 (مسودة) ─────────────────────────────────────┐
 │ [drop zone: اسحب الملفات هنا أو تصفّح]   [+ إضافة رابط]              │
 │ ▣ majlis-v2.jpg      جاهز ✓                       [معاينة] [حذف]   │
 │ ▣ plan-ground.pdf    جارٍ الفحص الأمني…  ▬▬▬▭                       │
 │ ▣ kitchen.dwg        جارٍ الرفع 45%   ▬▬▭▭             [✕]          │
 │ 🔗 جولة ثلاثية الأبعاد  https://…                         [حذف]     │
 │ ملاحظة التسليم [______________________________]                     │
 │ ⓘ انتظر حتى يكتمل فحص الملفات                [P تسليم الجولة 2 (aA)] │
 └──────────────────────────────────────────────────────────────────────┘
```
- **Deliver** is enabled when ≥1 *ready* item is new in this round and nothing is still uploading or scanning (BR-16). It opens DLG-09.
- For **implementation**, the labels change to "Site hand-over / تسليم الموقع", "Hand-over photos and documents / صور ومستندات التسليم", and the button reads "Submit site hand-over / تسليم الموقع".
- **Ask client** (`ask-client`) → DLG-08. In AWAITING_CLIENT a violet banner reads "Waiting for the client's reply to your question (2 days)" and Deliver is hidden.
- **Other statuses:**
  - DELIVERED: "Waiting for the client's review", and the draft area is hidden.
  - ON_HOLD: a slate banner with the admin's reason; uploads are disabled.
  - COMPLETED: "Completed on …", with **no** rating shown.
  - Past (reassigned): read-only with "You're no longer assigned to this service".
- **Project summary** tab: the full brief including the address (after acceptance), references, linked design deliverables, and the client's replies to questions.
- **Previous rounds**: frozen deliveries with lock icons, including the rounds of earlier freelancers (BR-27), labelled "by a previous freelancer / من مستقل سابق".
- **Timeline** (own view, AUD-05): own assignment events and the status changes made while assigned.
- **States:** loading skeleton; 409 banner; 422 `no_new_deliverable` → inline error on the draft area.

### FW-06 Project brief · `/freelancer/projects/:projectId` · UC-22
- The read-only project fields (with the address only if the freelancer has an accepted service there) and a list of **my services** in this project with their status. A [Chat] tab goes to FW-07.

### FW-07 Project chat · `/freelancer/projects/:projectId/chat` · UC-17
- The same component as CW-07. Participants are shown by name and role. With no access (reassigned away), the page shows "You no longer have access to new messages in this chat" and hides the composer.

### FW-08 Messages inbox · `/freelancer/messages` · UC-17
- The same as CW-13, limited to projects with a current offer or assignment.

### FW-09 Account · `/freelancer/account` · UC-03, UC-23
- **Profile**: Name, Short bio (editable; it is shown to clients at hand-over approval, Q-UX-3), Email and Mobile (read-only, with "Ask the platform team to change these").
- **Work roles** (read-only chips Designer / Implementer), **Enabled services** (read-only list), **Cities** (read-only).
- Language, Hijri switch, Sign-in methods, and Notifications (email for chat and reminders). There is **no** delete account (the admin deactivates).

---

### Freelancer dialogs
| ID | Trigger | Content | Primary EN / AR |
|---|---|---|---|
| DLG-07 Decline offer | `decline` on FW-03 | "Decline this offer?", Reason for declining * (10–1,000), the note "The platform team will see your reason / سيطّلع فريق المنصة على السبب" (the client never sees it, AUD-05) | Decline / اعتذار [D] |
| DLG-08 Ask client | `ask-client` on FW-05 | "Ask the client", Your question *, attachments (optional), the note "Work status changes to Awaiting client until they reply / ستتحول الحالة إلى بانتظار رد العميل حتى يرد" | Send question / إرسال السؤال |
| DLG-09 Deliver | `deliver` on FW-05 | "Deliver round 2?", a summary (4 files, 1 link), the delivery note (optional, editable), the warning "You can't remove files after delivery / لا يمكن حذف الملفات بعد التسليم" (FR-47) | Deliver / تسليم |
