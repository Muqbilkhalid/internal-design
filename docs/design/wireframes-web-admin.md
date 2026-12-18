# Wireframes: admin web app

Version 0.1 · 2026-12-17 · UI/UX Designer · P1 / M5 / t3

| Item | Value |
|---|---|
| Covers | AW-01..AW-19, DLG-10..DLG-16 (plus the shared AU-01, AU-08, AU-11 and SH-01/SH-02 in `wireframes-web-client.md`) |
| Final mockups | `screens/web-admin-queue.html` (queue + assign dialog), `screens/web-admin-dashboard.html` (AR/EN toggle) |
| Conventions | As in `wireframes-web-client.md`. Every admin route requires the MFA session (AU-08) |

**Admin specifics**
- **Dense layout:** tables with 56 px rows (a 44 px compact toggle), tabular figures, and ISO dates `2026-12-17` in tables.
- **Global search** in the top bar (Q-UX-5): project or service references, client names and freelancer names. Results are grouped (Projects · Services · Clients · Freelancers), with keyboard navigation and `/` to focus.
- Admins see everything, including full timelines with declines, reasons and the System actor with its trigger.

### Shell
- **Side nav:**
  - Dashboard / لوحة المتابعة
  - Queue / قائمة الإسناد (count)
  - Projects / المشاريع
  - Services / الخدمات
  - Messages / الرسائل
  - People: Freelancers / المستقلون · Clients / العملاء · Admins / المشرفون
  - Quality: Ratings / التقييمات
  - Settings: Catalog / كتالوج الخدمات · Lookups / القوائم · Audit log / سجل التدقيق
- **Top bar:** global search · bell · messages · language · avatar.

---

### AW-01 Dashboard · `/admin` · UC-22, UC-24 · FR-67 · **mockup: `screens/web-admin-dashboard.html`**
```
 لوحة المتابعة                                                  آخر تحديث 10:42 [↻]
 ┌بانتظار الإسناد 7┐┌عروض > 48 ساعة 2┐┌بانتظار العميل > 3 أيام 4┐┌متوقفة 1┐┌بلغت حد التعديل 1┐
 ┌ الخدمات حسب الحالة (bar list with numbers) ┐ ┌ قائمة الإسناد (أقدم 5)           [عرض الكل] ┐
 │ مُقدَّمة ▇▇▇▇ 7                            │ │ PRJ-…-S01 · تصميم داخلي · الرياض · منذ 2 يوم │
 │ بانتظار القبول ▇▇ 4                        │ │ …                                            │
 │ قيد التنفيذ ▇▇▇▇▇▇▇▇ 18 …                  │ └──────────────────────────────────────────────┘
 └────────────────────────────────────────────┘
 ┌ تحتاج انتباهًا: عروض متأخرة / عملاء غير متجاوبين / حد التعديل (table, 3 tabs) ┐
 ┌ عبء العمل والتقييم لكل مستقل (table: name, roles, active, avg ★, declines 30d) ┐
```
- Every tile is a link to AW-06 with the matching filter. The chart is a horizontal bar list with the numbers as labels (accessible; no colour-only legend).
- Loading: tile and table skeletons. Error per widget, with retry. Zero values are shown as "0", never blank.

### AW-02 Assignment queue · `/admin/queue` · UC-07 · FR-35 · **mockup: `screens/web-admin-queue.html`**
```
 قائمة الإسناد (7)     [بحث…] (النوع ▾) (المدينة ▾) (الخدمة ▾) (وصلت بعد رفض ☐)
 ┌────────────────────────────────────────────────────────────────────────────────┐
 │ المرجع          │ الخدمة            │ المشروع/العميل │ المدينة │ منذ   │ ملاحظات │   │
 │ PRJ-…-S01       │ التصميم الداخلي    │ فيلا العائلة    │ الرياض  │ 2 يوم │         │[P إسناد]│
 │ PRJ-…-S03       │ الأرضيات           │ فيلا العائلة    │ الرياض  │ 1 يوم │ رُفض ×1 │[P إسناد]│
 │ PRJ-…-S02       │ تنفيذ متكامل       │ شقة الروضة      │ جدة     │ 3 س   │ استكمال مرفوض من العميل │…│
 │ PRJ-…-S04       │ توريد وتركيب مطبخ  │ مكتب العليا     │ الرياض  │ 5 س   │ تصميم العميل مرفق 📎 │…│
 └────────────────────────────────────────────────────────────────────────────────┘
```
- Sorted oldest first (fixed default, can be changed). The Notes column flags: previous declines (count), "hand-over declined by client", "client attached own design" (OQ-2: the admin checks the files, with a quick link), and "released after design".
- A row click opens AW-07. **Assign** opens AW-05 as a dialog over the queue.
- Empty: "The queue is empty. All services are assigned / القائمة فارغة، جميع الخدمات مُسندة".

### AW-05 Choose freelancer (assign dialog) · `/admin/services/:serviceId/assign` · UC-07 · FR-38 · FL-05 · **mockup: `screens/web-admin-queue.html` (state "Assign dialog")**
```
 ┌ إسناد «التصميم الداخلي» · PRJ-2026-000123-S01 · الرياض ─────────────────── ✕ ┐
 │ [بحث بالاسم…]  (المدينة: الكل ▾)  (ترتيب: الأقل عبئًا ▾)                       │
 │ ○ (av) سارة القحطاني  مصممة·منفّذة  الرياض، الخرج   أعمال نشطة 3  ★4.8 (21)   │
 │ ◉ (av) نورة العتيبي   مصممة         الرياض          أعمال نشطة 1  ★4.6 (9)    │
 │ ○ (av) ماجد الشهري    مصممة         جدة  ⚠ خارج نطاق المدينة  1  ★4.4 (5)      │
 │ ○ (av) فهد الحربي     مصممة         الرياض   رفض هذا المشروع مرة ⓘ  2  ★4.1     │
 │ ─────────────────────────────────────────────────────────────────────────────── │
 │ ⚠ المستقل المختار لا يغطي مدينة الرياض. يمكنك المتابعة. (if city mismatch)      │
 │ سبب إعادة الإسناد * [____] (reassign only)                                     │
 │                                         [T إلغاء]  [P إسناد إلى نورة العتيبي] │
 └─────────────────────────────────────────────────────────────────────────────────┘
```
- The list shows **eligible candidates only** (BR-04, from `/admin/services/{id}/candidates`). Columns: name, work roles, cities, active workload, average rating (admins only), past declines on this project (with the reason in a tooltip).
- The city warning (an amber tag on the row and a banner after selection) does **not** block.
- The primary label includes the selected name. For **reassign** (from AW-07), the title changes to "Reassign …", the current freelancer is excluded and shown above, and a reason is required (DLG-10 merged in).
- **States:**
  - Loading: 4 skeleton rows.
  - Empty: "No eligible freelancer for this service. Enable it for a freelancer first [Open freelancers]".
  - 422 `freelancer_not_eligible`: inline error and the list reloads.
  - 409: "This service is no longer waiting for assignment [Refresh]".
- On success: a toast "Offered to Noura Al-Otaibi / تم العرض على نورة العتيبي" and the row leaves the queue.

### AW-03 Projects · `/admin/projects` · UC-22
- A table: Reference · Title · Client · City · Property · Services (summary chips) · Project status · Submitted · Updated. Filters: status, city, service, type, freelancer, dates, and "has services needing attention".

### AW-04 Project (admin view) · `/admin/projects/:projectId` · UC-22
- The same structure as CW-04, plus the client name (link to AW-14). The service cards show the current freelancer, the offered freelancer's name **and** the action shortcuts. Tabs: Overview · Details (with full address) · References · Messages (AW-08) · History (all services, merged timeline).

### AW-06 Services · `/admin/services` · UC-22
- A table of all services. Filters: status (multi), type, catalog service, city, freelancer, dates, and "needs attention" presets (offers > 48 h, client inactive > 3 days, on hold, revision limit reached). Bulk: none in Phase 1 **[ASSUMPTION-UX]**.

### AW-07 Service admin page · `/admin/services/:serviceId` · UC-07, UC-13, UC-16, UC-25 · FL-10
```
 الخدمات › PRJ-2026-000123-S01
 التصميم الداخلي [تم التسليم]  فيلا العائلة · عبدالله · الرياض
 [P إسناد/إعادة إسناد (aA)] [S إيقاف مؤقت (aA)] [S منح جولات تعديل] [⋯ إلغاء · فك الارتباط (aA)]
 ┌ main ──────────────────────────────┐ ┌ aside ──────────────────────────┐
 │ التسليمات (rounds, read-only)       │ │ المستقل الحالي: سارة القحطاني    │
 │ أسئلة وردود                         │ │ التعديلات 3 من 3 ⚠ بلغت الحد     │
 │ السجل الكامل (newest first)         │ │ خدمات مرتبطة: تنفيذ متكامل (بانتظار)│
 │ ● النظام · عرض استكمال · «اكتمل…»   │ │ ملاحظة العميل                    │
 │ ● فهد الحربي اعتذر · «جدول مزدحم»   │ └─────────────────────────────────┘
 └─────────────────────────────────────┘
```
- The buttons come strictly from `allowedActions`:
  - `assign` / `reassign` → AW-05
  - `hold` → DLG-11, `resume` (no reason, confirm)
  - `cancel` → DLG-12
  - `unlink-design` → DLG-13
  - extra rounds → DLG-14 (shown when the service is not final)
- **Final states:** no buttons, and a banner "This service is closed".
- The timeline shows everything (AUD-01..03): System events with their trigger, assignment events, and declines with reasons.

### AW-08 Project chat (admin) · `/admin/projects/:projectId/chat` · UC-17
- The same as CW-07, with a hover menu on every message: [Hide message] → DLG-15. Hidden messages show "Hidden by Reem · reason" to admins and the standard hidden text to others.

### AW-09 Messages inbox · `/admin/messages` · UC-17
- All project chats, unread first. A filter "Mentions of admin / unread / all" **[ASSUMPTION-UX]**.

### AW-10 Freelancers · `/admin/freelancers` · UC-19 · FR-17
- Columns: Name · Work roles · Enabled services (count, hover for the list) · Cities · Active workload · Avg rating · Status (Invited / Active / Deactivated). Filters on all of these. [P + Add freelancer].

### AW-11 Create freelancer · `/admin/freelancers/new` · UC-19 · FL-15
- Fields: Full name *, Email * (LTR), Mobile * (PhoneField), Cities (multi), Short bio, Work roles * (☐ Designer ☐ Implementer, at least 1), Enabled services * (a checklist grouped Design / Implementation; a group is disabled when its role is unchecked).
- [P] Create and send invitation.
- Error: 422 `identity_in_use` → "This email or mobile belongs to a client account (BR-01)".

### AW-12 Freelancer profile · `/admin/freelancers/:id` · UC-19, UC-18
- Header: name, status badge, [S Edit], [S Resend invitation] (if Invited), [D-outline Deactivate] / [S Reactivate].
- Tabs: **Profile & roles** · **Enabled services** · **Assignments** (current + past, with links) · **Ratings** (average, distribution, list with comments; [Hide comment] → DLG-15; admins only) · **History** (AUD-06 changes).
- Deactivate → DLG-16.

### AW-13 Ratings · `/admin/ratings` · UC-18 · FR-64
- A table: Date · Freelancer · Service · Project · Client · Stars · Comment (truncated) · Status (Visible / Comment hidden). Action: Hide comment → DLG-15. Filters: stars, freelancer, dates.

### AW-14 Clients · `/admin/clients`, `/admin/clients/:id` · UC-21 · FL-17
- List: Name · Email · Mobile · Sign-in methods (icons) · Projects · Status · Joined. Detail: profile, projects list, and [D-outline Deactivate] / [Reactivate] with confirmation ("The client won't be able to sign in. Data is kept").
- A deleted (anonymized) client shows "Deleted user", with no actions.

### AW-15 Admins · `/admin/admins`, `/admin/admins/new` · UC-21
- List: Name · Email · 2FA method · Status · Last sign-in. [P + Invite admin] → a form (name, email, mobile). Deactivate is not possible on self (the button is hidden, with a tooltip).

### AW-16 Service catalog · `/admin/catalog`, `/new`, `/:id` · UC-20 · FL-16
- List: Order (drag handle) · Code (LTR) · Name AR · Name EN · Type · Needs design (Yes / Optional / —) · Status (Active / Stopped) · Used in (count).
- The form: Code * (locked after creation), Name AR *, Name EN *, Description AR, Description EN, Type * (locked once used, with a hint), Needs design first (implementation only: Yes / Optional), Display order.
- **Bilingual inputs:** the AR fields are RTL and the EN fields LTR, side by side in both UI languages.
- Stop / Reactivate opens a confirm dialog: "Hidden from new requests; existing services continue".

### AW-17 Lookups · `/admin/lookups/:type` · UC-20
- Tabs: Property types · Design styles · Space types · Cities. Inline-editable table: Name AR · Name EN · Order · Active switch, with [+ Add]. Deactivating hides the value from new projects; existing projects keep it.

### AW-18 Audit log · `/admin/audit-log` · UC-25
- A table: Time · Actor · Category (Catalog, Lookup, User, Revision override, Hidden message, Hidden comment, Security) · Target · Change (old → new) · Reason. Filters by category, actor and dates. It is read-only, and there is no edit or delete anywhere (AUD-04).

### AW-19 Account · `/admin/account` · UC-03
- Profile, language, Hijri switch, 2FA method (SMS / Email), sign-in methods. No delete.

---

### Admin dialogs (all with reason 10–1,000 unless noted)
| ID | Trigger | Content | Primary EN / AR |
|---|---|---|---|
| DLG-10 Reassign | `reassign` | Merged into AW-05: the current freelancer is shown, plus Reason * and the candidate list | Reassign to {name} / إعادة الإسناد إلى {الاسم} |
| DLG-11 Hold | `hold` | Reason *, the note "The client and the freelancer will see this reason" | Put on hold / إيقاف مؤقت |
| DLG-12 Cancel | `cancel` (T-20) | Reason *. **BR-19 block** (design with linked services WAITING_FOR_DESIGN): the list of linked services + a radio ◉ "Cancel them too / إلغاؤها أيضًا" ○ "Unlink and send to the queue / فك الارتباط وإرسالها إلى قائمة الإسناد" (required) | Cancel service / إلغاء الخدمة [D] |
| DLG-13 Unlink design | `unlink-design` (T-22) | Reason *, the note "The service will go to the assignment queue" | Unlink / فك الارتباط |
| DLG-14 Extra revisions | grant (FR-46) | The current "3 of 3 used", a number stepper 1–3, Reason * | Grant {n} rounds / منح {n} جولات |
| DLG-15 Hide message / comment | hide | A preview of the message or comment, Reason * | Hide / إخفاء |
| DLG-16 Deactivate user | freelancer / admin / client | **Blocked** (BR-22): "Noura has 2 active services. Reassign or cancel them first" + links. Allowed: a confirmation | Deactivate / تعطيل [D] |
