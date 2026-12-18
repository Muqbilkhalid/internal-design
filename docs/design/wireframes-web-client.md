# Wireframes: client web app, auth and shared screens

Version 0.1 · 2026-12-17 · UI/UX Designer · P1 / M5 / t3

| Item | Value |
|---|---|
| Inputs | `flows.md` (screen IDs, flows FL-01..FL-18), `design-system.md` + `tokens.json`, `architecture.md` §3 (field shaping) and §11 (API, `allowedActions`, error codes) |
| Covers | AU-01..AU-12, SH-01, SH-02, CW-01..CW-15, DLG-01..DLG-06 |
| Final mockups | `screens/web-client-wizard.html`, `screens/web-client-project.html`, `screens/web-client-delivery-review.html`, `screens/web-client-handover.html` (each has an AR/EN toggle) |
| Related | `wireframes-web-freelancer.md`, `wireframes-web-admin.md`, `wireframes-mobile-client.md` |

## Conventions (the same in all four wireframe files)
- **Layouts are drawn in Arabic (RTL)**: the start side is on the **right**. English mirrors the layout (design-system §6.1), so the sketches are not repeated for EN.
- `[P]` primary button · `[S]` secondary · `[T]` tertiary / text · `[D]` danger. `(aA)` = the button is shown only when its action is in `allowedActions` for this user (architecture §4.1). The UI never derives buttons from the status itself.
- Every list and page has 4 states: **loading** (skeletons shaped like the content), **empty**, **error** (retry + support code), and **409 conflict banner** where the user can act (design-system §7.14).
- **Status badges** use the design-system labels (§7.11). For the **client**, a friendlier helper line goes under the badge (the client wording in flows §2.6 is now the helper line, so there is one badge label per status across roles).
- **Tech Lead answers applied:**
  - The client does not see the offered freelancer's name during a normal PENDING_ACCEPTANCE; the name is shown from IN_PROGRESS.
  - The hand-over card shows the freelancer's name, short bio and the design deliverables of this project, with no rating.
  - Ratings are for admins only (N-20 goes to admins).
  - Latin digits, Arabic as the default language, Hijri off, light theme only, reasons of 10–1,000 characters, and the newest event first in timelines.
- User text (titles, notes, chat) uses `dir="auto"`. References (`PRJ-2026-000123`), phone numbers, e-mails, file names and URLs are isolated LTR.

### Web shell (client)
```
┌───────────────────────────────────────────────────────────────────────────────┐
│ [🔔3] [💬2] [English]  [avatar ▾]                                     مسار ▣  │ top bar 64
├───────────────────────────────────────────────────────────────┬───────────────┤
│                                                               │ ◉ الرئيسية    │
│                       content (max 1200, forms 720)           │ ○ المشاريع    │
│                                                               │ ○ الرسائل  2  │
│                                                               │ ○ الإشعارات   │
│                                                               │ ○ الحساب      │
│                                                               │ [+ مشروع جديد]│ side nav 264 (start side)
└───────────────────────────────────────────────────────────────┴───────────────┘
```
EN: the side nav moves to the left and the labels are Home · Projects · Messages · Notifications · Account · + New project. Below 768 px the side nav becomes a drawer opened by ☰ in the top bar.

---

## A. Auth and public screens (web; the same screens appear in the Flutter app, see the mobile file)
Auth layout: a centred card of 440 px on the canvas, with the logo above and the language switch at the top end. On ≥ 1024 px a quiet illustration panel sits on the end side.

### AU-01 Sign in · `/auth/sign-in` · UC-02 · FL-02
```
            مسار ▣                                      [English]
   ┌──────────────────────────────────────┐
   │ تسجيل الدخول                          │
   │ البريد الإلكتروني  [______________]  │  (dir=ltr)
   │ كلمة المرور       [__________ 👁]    │
   │                    نسيت كلمة المرور؟ │
   │ [P  تسجيل الدخول                  ]  │
   │ ───────────── أو ─────────────        │
   │ [S 📱 المتابعة برقم الجوال        ]  │
   │ [S  G  المتابعة مع Google         ]  │
   │ [S    المتابعة مع Apple          ]  │  (Apple first on iOS/Safari)
   │ ليس لديك حساب؟ أنشئ حسابًا            │
   └──────────────────────────────────────┘
```
- **Errors** (inline, above the button): "Email or password is incorrect / البريد الإلكتروني أو كلمة المرور غير صحيحة"; locked: "Too many attempts. Try again in 15 minutes / محاولات كثيرة. حاول بعد 15 دقيقة"; deactivated: "This account is deactivated. Contact support / هذا الحساب معطّل. تواصل مع الدعم".
- **Loading**: a spinner inside the button and the fields disabled.
- An admin with valid credentials goes to AU-08. A user who came from a deep link returns to the intended route after sign-in.
- AR/EN: email and password fields are LTR in both languages. "Forgot password?" sits at the end side.

### AU-02 Create account (method chooser) · `/auth/sign-up` · UC-01
- Title "Create your account / أنشئ حسابك", subtitle "For clients who want to design or fit out a space / للعملاء الراغبين في تصميم أو تنفيذ مساحاتهم".
- Buttons: Email / البريد الإلكتروني · Mobile number / رقم الجوال · Google · Apple. Footer: "Already have an account? Sign in".
- Note: "Freelancers are added by the platform team / يُضاف المستقلون من قِبل فريق المنصة" (FR-05).

### AU-03 Email sign-up · `/auth/sign-up/email` · UC-01
- Fields: Full name *, Email * (LTR), Password * (with a strength hint: 8+ characters), Language (AR / EN radio, default AR), ☐ "I accept the Terms and Privacy policy / أوافق على الشروط وسياسة الخصوصية" * (links open AU-12 in a new tab).
- [P] Create account / إنشاء الحساب.
- Errors:
  - 422 `identity_in_use` (BR-01, freelancer/admin) shows the neutral message "This email can't be used to create a client account / لا يمكن استخدام هذا البريد لإنشاء حساب عميل".
  - An email that already belongs to a client shows "You already have an account. Sign in / لديك حساب بالفعل. سجّل الدخول".
- Success goes to AU-07, which can be skipped ("Later / لاحقًا").

### AU-04 Mobile number · `/auth/otp` · UC-01, UC-02
- PhoneField: a fixed `+966` prefix on the **left** in both languages, 9 digits starting with 5 (design-system §6.8).
- [P] Send code / إرسال الرمز. Error: "Enter a Saudi mobile number starting with 5 / أدخل رقم جوال سعودي يبدأ بالرقم 5". 429 shows "Too many requests. Try again in {mm:ss}".

### AU-05 Enter code · `/auth/otp/verify`
- "We sent a 6-digit code to ⁨+966 55 123 4567⁩ / أرسلنا رمزًا من 6 أرقام إلى …" and a [T] Change number link.
- OtpField: 6 boxes, LTR, auto-submit when complete. Below it: "Resend code in 0:42" and "4 attempts left / تبقّت 4 محاولات".
- States: wrong code (boxes shake and turn red, with the counter), expired ("Code expired. Send a new one" and the Resend link enabled), blocked after 5 attempts (a countdown banner).

### AU-06 Complete profile and consent · `/auth/complete-profile`
- Shown after the first OTP, Google or Apple sign-up. Fields: Full name * (prefilled from the provider), Language, ☐ consent *. [P] Continue / متابعة.
- An email from Apple "Hide my email" is shown read-only as "Private relay email".

### AU-07 Verify email · `/auth/verify-email`
- Explains the 6-digit code, with OtpField, Resend (60 s) and [T] Later. The link in the email opens this route with a token, which verifies automatically and shows a success state with "Go to my projects".
- States: invalid or expired link → "This link expired. We sent you a new code".

### AU-08 Admin second factor · `/auth/mfa` · FR-08
- Radio: SMS to ⁨+966 5• ••• ••67⁩ / Email to ⁨r•••@platform.sa⁩, then [P] Send code, then the OtpField. Only admins reach this screen. The session is not usable until it is passed.

### AU-09 Forgot password · `/auth/forgot-password`
- An email field and [P] Send link. The same success message is shown whether or not the account exists: "If an account exists, we sent a reset link / إن وُجد حساب فقد أرسلنا رابط الاستعادة".

### AU-10 Reset password · `/auth/reset-password?token=`
- New password and Confirm, then [P] Save. On success the user goes to AU-01 with a toast. An expired token shows "This link expired. Request a new one".

### AU-11 Invitation (freelancer / admin) · `/auth/invitation?token=`
- "Welcome, {name}. Set your password to join as a Designer / Implementer / Admin." The email is shown read-only. Password and Confirm, [P] Activate account. Expired or used token: "Ask the platform team for a new invitation / اطلب دعوة جديدة من فريق المنصة". Admins then go to AU-08.

### AU-12 Terms / Privacy · `/legal/terms`, `/legal/privacy`
- A text page (max width 720) with a table of contents and a version and date line. AR and EN versions are provided by the client (OQ-11).

### SH-01 Not allowed / Not found / Error · `/403`, `/404`, `/error`
- Full page: an illustration, a title (design-system §7.14 copy), [P] Back to home, and a support code (correlation id, LTR, copy button).

### SH-02 Notifications · `/{role}/notifications` and the bell panel · UC-23 · FL-13
```
 الإشعارات                                   [تعليم الكل كمقروء]
 (الكل) (غير المقروء)
 اليوم
 ● 🟣 سارة القحطاني سلّمت «التصميم الداخلي» – الجولة 2      منذ 5 دقائق
 ● 🟣 سؤال جديد حول «الأرضيات»                               منذ ساعة
 هذا الأسبوع
   🟢 تم قبول خدمة «التصميم الداخلي»                          أمس
```
- Each item has a tone icon, a title (bold when unread), one body line, the relative time, and an unread dot at the end. A click marks it as read and opens the deep link.
- The bell panel (400 px) shows the last 10 items and "See all / عرض الكل".
- States: empty "You're all caught up / لا توجد إشعارات جديدة"; error with retry. If the target is no longer visible (404), the user sees the SH-01 Not found page with "This item is no longer available to you".

---

## B. Client web screens

### CW-01 Home · `/client` · UC-22, UC-10, UC-12, UC-15, UC-18
```
 مرحبًا عبدالله                                            [P + مشروع جديد]
 ┌ يحتاج إجراءك (3) ───────────────────────────────────────────────────────┐
 │ 🟣 فيلا العائلة · التصميم الداخلي · تم التسليم – راجع التسليم   [راجع ›] │
 │ 🟣 شقة الروضة · تنفيذ متكامل · وافق على المنفّذ                 [وافق ›] │
 │ ⭐ شقة الروضة · تصميم المطبخ · قيّم المستقل                    [قيّم ›] │
 └──────────────────────────────────────────────────────────────────────────┘
 مشاريعي النشطة                                                 [عرض الكل]
 ┌ ProjectCard ┐ ┌ ProjectCard ┐ ┌ ProjectCard ┐
 مسودات (1)   فيلا الياسمين · آخر حفظ أمس  [متابعة]  [حذف]
```
- **"Needs your action"** lists services whose `allowedActions` include `reply`, `accept-delivery`, `approve-implementer`, or a pending rating, oldest first. Each row has a violet dot, the project, the service, the helper text and a link button.
- **Active projects** shows up to 6 ProjectCards (design-system §7.6). **Drafts** shows the title, last saved time, [S] Continue and [T] Delete (DLG-05).
- Empty (new client): an illustration, "No projects yet", "Create your first project to request design or fit-out services", and [P] Create project. When the client has projects but none needs action: "Nothing needs your action right now / لا شيء يحتاج إجراءك الآن".
- Loading: 3 skeleton rows and 3 skeleton cards. Error: an inline ErrorState per section.

### CW-02 Projects list · `/client/projects` · UC-22 · FR-65
- Tabs: All · Drafts · Active · Completed · Cancelled (with counts). A toolbar with search (title or reference), filters (service, type Design/Implementation, city, created date range), and a view toggle (cards / list).
- The list view has columns: Title · Reference · City · Services (mini summary) · Status · Updated · ›.
- Empty after filters: "No projects match these filters" and [T] Clear filters. Pagination is 20 per page.

### CW-03 Project wizard · `/client/projects/:projectId/wizard/:step` · UC-04, UC-05 · FL-03 · **mockup: `screens/web-client-wizard.html`**
```
 ‹ رجوع إلى المشاريع        مشروع جديد · PRJ-2026-000123            ✓ تم الحفظ 10:42
 ①العقار ─ ②المساحات ─ ③الاحتياجات ─ ④الميزانية ─ ⑤المراجع ─ ❻الخدمات ─ ⑦المراجعة
 ┌ form column 720 ──────────────────────────────┐  ┌ aside 320 ────────────┐
 │ step fields                                    │  │ ملخص المشروع           │
 │                                                │  │ (steps done, ✓/⚠)      │
 └────────────────────────────────────────────────┘  └────────────────────────┘
 [T ‹ السابق]                              [S حفظ والخروج]  [P التالي ›]
```
Steps and fields (* = required to submit, FR-23):
1. **Property / العقار**: Project title *, Property type * (select), City * (searchable select), District, Address, Map pin (optional; a map picker in a dialog, and the address stays hidden from freelancers until they accept).
2. **Spaces / المساحات**: Total area m² *, Floors, then a spaces repeater (space type, count, area m²) with [+ Add space] and remove per row.
3. **Needs / الاحتياجات**: Requirements * (textarea, 2,000 characters), Design styles (chip group, multi), Style notes, Products notes ("Products you want included (notes only) / منتجات ترغب بها (ملاحظات فقط)").
4. **Budget / الميزانية**: Budget from–to in SAR (two number fields with the `ر.س` adornment; "to ≥ from") and Expected completion date (date picker; must be in the future). Info line: "For guidance only. Payments are not made on the platform / للاسترشاد فقط، لا تتم المدفوعات عبر المنصة" (BR-21).
5. **References / المراجع**: FileUpload (drop zone, with the scan states of §7.4) and [+ Add link] (title + https URL). A grid of tiles.
6. **Services / الخدمات** (the key step):
```
 اختر الخدمات المطلوبة
 تصميم                                         تنفيذ
 ☑ التصميم الداخلي D-01                        ☑ تنفيذ متكامل I-01  «يتطلب تصميمًا»
 ☐ تخطيط المساحات D-02                         ☐ الأرضيات I-04     «التصميم اختياري»
 …                                              …
 ┌ الخدمات المختارة ───────────────────────────────────────────────────────────┐
 │ التصميم الداخلي · تصميم        ملاحظة للخدمة [_____________]            [✕] │
 │ تنفيذ متكامل · تنفيذ · يتطلب تصميمًا                                        │
 │   ◉ ربط بخدمة تصميم في هذا المشروع  [التصميم الداخلي ▾]                     │
 │   ○ لدي تصميم جاهز، سأرفق ملفاته    (drop zone, ≥1 file required)           │
 │   ℹ ستنتظر هذه الخدمة حتى تقبل التصميم النهائي                               │
 │   ملاحظة للخدمة [_____________]                                       [✕]   │
 └──────────────────────────────────────────────────────────────────────────────┘
```
   - If no design service is selected and an implementation service needs a design (Yes), the link option is disabled with "Add a design service above or attach your own design / أضف خدمة تصميم أعلاه أو أرفق تصميمك". For "Optional" services: ◉ Not linked (default) / ○ Link to a design.
   - Services already in the project are disabled ("Already in this project"). Stopped services are not listed.
7. **Review / المراجعة**: summary cards per step, each with [T Edit] (jumps to its step). A "What happens next" box lists each service with its first status (Submitted / Waiting for design). If the email is not verified: a violet banner with an inline OtpField and Resend, and Submit stays disabled until it is verified. [P] Submit project / إرسال المشروع.
- **States:**
  - Autosave shows "Saving… / Saved 10:42 / Not saved: retry".
  - Validation errors put an error summary at the top with links, the steps with errors turn red, and Submit jumps to the first one.
  - Uploads still in progress keep Next/Submit disabled with the helper text.
  - Loading a draft shows skeleton fields. A load error shows ErrorState.
  - Leaving with unsaved edits opens DLG-06.
- **Success:** a toast "Project submitted / تم إرسال المشروع" and a redirect to CW-04.
- AR/EN: the stepper starts at the start side (right in AR), and the Next chevron flips. Number fields follow the page direction with units at the end. URL fields are LTR.

### CW-04 Project page: Overview · `/client/projects/:projectId` · UC-22, FR-28 · **mockup: `screens/web-client-project.html` (state "Project")**
```
 المشاريع › فيلا العائلة – الملقا
 فيلا العائلة – الملقا   [نشط]                       [S + إضافة خدمة] (if ACTIVE)
 PRJ-2026-000123 · الرياض · فيلا · 420 م²
 (نظرة عامة) (التفاصيل) (المراجع) (الرسائل 2) 
 ┌ ServiceCard: التصميم الداخلي · تصميم   [تم التسليم]                      ┐
 │ سارة القحطاني · التعديلات 1 من 3                                         │
 │ ▌دورك: راجع التسليم (الجولة 2)                       [P راجع التسليم ›] │
 └──────────────────────────────────────────────────────────────────────────┘
 ┌ ServiceCard: تنفيذ متكامل · تنفيذ   [بانتظار التصميم]                    ┐
 │ مرتبطة بـ «التصميم الداخلي» · ستبدأ بعد قبولك التصميم النهائي            │
 └──────────────────────────────────────────────────────────────────────────┘
 ┌ ServiceCard: الأرضيات · تنفيذ   [بانتظار القبول]                          ┐
 │ عرضنا خدمتك على مستقل (no name shown, Q-UX-2)                            │
 └──────────────────────────────────────────────────────────────────────────┘
 aside: key details (budget, date, styles) · last messages (2) [فتح المحادثة]
```
- Service cards are ordered: needs your action first, then active, then waiting, then final.
- A banner shows when hand-overs are pending: "2 implementers are waiting for your approval [Review]" → CW-11.
- Project COMPLETED or CANCELLED: [+ Add service] is hidden and the hint reads "To request more work, start a new project".
- States: loading skeleton; 404 → SH-01.

### CW-05 Project details · `/client/projects/:projectId/details` · UC-06 · FL-04
- Read view of all the wizard fields, grouped as in the steps. [S Edit] opens the same step forms inline, and it is shown only while editing is allowed (the project `canEdit` flag from the API, i.e. no service has reached IN_PROGRESS yet, FR-26).
- When locked: an info banner "Details are locked because work has started. Ask for changes in the chat [Open chat]".

### CW-06 References · `/client/projects/:projectId/references` · UC-06
- A grid of file and link tiles, with the image preview opening a lightbox. [+ Add files / links] while editing is allowed; remove is allowed only on references the client added and only while editable.
- Empty: "No references yet. Photos of your space help the designer / لا توجد مراجع بعد. صور مساحتك تساعد المصمم".

### CW-07 Project chat · `/client/projects/:projectId/chat` · UC-17 · FL-11
```
 ┌ participants: عبدالله (أنت) · سارة القحطاني – مصممة · فريق المنصة ┐
 │                    ── اليوم ──                                      │
 │ سارة · مصممة                                                        │
 │ ┌───────────────────────────────┐                                   │
 │ │ أرفقت مقترح الألوان للمجلس…   │                       (start side)│
 │ └───────────────────────────────┘ 10:12                             │
 │                 ┌───────────────────────────┐                       │
 │      (end side) │ ممتاز، شكرًا               │ 10:20 ✓               │
 │                 └───────────────────────────┘                       │
 │   ·· «التصميم الداخلي» أصبحت: تم التسليم ·· (system line)           │
 ├─────────────────────────────────────────────────────────────────────┤
 │ [📎] [اكتب رسالتك…                                        ] [➤]    │
 └─────────────────────────────────────────────────────────────────────┘
```
- Bubbles follow design-system §7.10. Attachments use the scan states. A failed send shows "Failed: tap to retry".
- Empty: "No messages yet. Ask your question here; the platform team can see this chat."
- A note above the composer the first time: "Please don't share phone numbers or e-mails; keep contact in the chat / يرجى عدم مشاركة أرقام الهواتف أو البريد؛ اجعل التواصل عبر المحادثة" (DA-03).

### CW-08 Add services · `/client/projects/:projectId/services/add` · UC-06, FR-27
- The same component as wizard step 6, alone on a page. Already-requested services are disabled. Linking works only to design services of this project that are not CANCELLED. [P] Add services ("Each new service starts its own workflow").
- If the project is not ACTIVE: redirect to CW-04 with a toast.

### CW-09 Service page with timeline · `/client/projects/:projectId/services/:serviceId` · UC-10, UC-12, UC-15, UC-16, UC-22, UC-25 · **mockup: `screens/web-client-project.html` (state "Service")**
```
 المشاريع › فيلا العائلة › التصميم الداخلي
 التصميم الداخلي  [تم التسليم]  PRJ-2026-000123-S01           [⋯ إلغاء الخدمة (aA)]
 ┌ next-step block (clay border) ─────────────────────────────────────────┐
 │ دورك: راجع التسليم الثاني                          [P راجع التسليم ›] │
 └────────────────────────────────────────────────────────────────────────┘
 ┌ main 760 ─────────────────────────────┐ ┌ aside 360 ──────────────────┐
 │ التسليمات                              │ │ المستقل: سارة القحطاني       │
 │  التسليم 2 · 15 ديسمبر · 6 ملفات › (new)│ │ النوع: تصميم                 │
 │  التسليم 1 · 2 ديسمبر · 4 ملفات ›      │ │ التعديلات: 1 من 3 ▮▯▯        │
 │ أسئلة وردود                             │ │ ملاحظتك على الخدمة           │
 │  س: هل تفضّل الرخام في المدخل؟ / ج: نعم │ │ خدمات مرتبطة: تنفيذ متكامل   │
 │ السجل (newest first)                    │ └──────────────────────────────┘
 │  ● تم التسليم · قيد التعديل → تم التسليم│
 │    سارة القحطاني · مستقل · 15 ديسمبر    │
 │  ● قيد التعديل · «يرجى تغيير لون…»      │
 │  …  [عرض كل الأحداث (9)]                 │
 └─────────────────────────────────────────┘
```
- The **primary action** depends on `allowedActions`:
  - `accept-delivery` / `request-revision` → "Review delivery" (CW-10)
  - `reply` → a question card with [P Reply] (DLG-01)
  - `approve-implementer` → [P Review implementer] (CW-11)
  - rating pending → [P Rate] (CW-12)
  - `cancel` → in the ⋯ menu (DLG-03)
- With no action: a neutral block "Nothing to do now. Next: {who} / لا شيء مطلوب الآن. التالي: {الطرف}".
- **Freelancer display:** in a normal PENDING_ACCEPTANCE the card shows "We offered your service to a freelancer" with **no name** (Q-UX-2). The name is shown from IN_PROGRESS. On ON_HOLD a banner shows the reason; on CANCELLED or COMPLETED a final banner.
- **Timeline (client view, AUD-05):**
  - Shown: status changes, the current freelancer joining, and reasons on hold, cancel and revision.
  - Hidden: other freelancers' declines and decline reasons.
  - Labels: a "System" actor reads "Platform / المنصة"; an anonymized user reads "Deleted user / مستخدم محذوف".
- **States:** loading skeleton; 409 banner "This service changed while you were viewing it [Refresh]".

### CW-10 Review delivery · `/client/projects/:projectId/services/:serviceId/deliveries/:round` · UC-12, UC-13 · FL-08 · **mockup: `screens/web-client-delivery-review.html`**
```
 ‹ التصميم الداخلي     التسليم 2 من سارة القحطاني · 15 ديسمبر 2026
 ┌ note from freelancer ───────────────────────────────────────────────┐
 │ «عدّلت ألوان المجلس وأضفت إضاءة مخفية…»                              │
 └──────────────────────────────────────────────────────────────────────┘
 الملفات (6)                                  [⬇ تنزيل الكل]
 ┌thumb┐┌thumb┐┌thumb┐  plan-ground-floor-v2.pdf  ·  kitchen-elev.dwg
 الروابط   🔗 جولة ثلاثية الأبعاد ↗ (LTR url)
 التسليمات السابقة ▸ التسليم 1
 ┌ sticky decision bar ────────────────────────────────────────────────┐
 │ التعديلات المستخدمة 1 من 3      [S طلب تعديلات]   [P قبول التصميم النهائي] │
 └──────────────────────────────────────────────────────────────────────┘
```
- **Accept** opens a confirm dialog:
  - Design: "Accept the final design? This completes the service and starts any linked implementation. You can't undo this / قبول التصميم النهائي؟ …"
  - Implementation: "Accept the site hand-over? / قبول استلام الموقع؟"
- **Request changes** → DLG-02.
- **Revision limit state** (`request-revision` not in `allowedActions` and `revisionsUsed == revisionsAllowed`): the button is disabled with a warning banner: "You've used all 3 revision rounds. Accept the delivery or ask the platform team in the chat for more rounds / استخدمت جولات التعديل الثلاث. اقبل التسليم أو اطلب من فريق المنصة جولات إضافية عبر المحادثة" and [S Open chat].
- **Older round** (not the latest, or the service is not DELIVERED): read-only, with no decision bar.
- **Files:** a file still scanning on the freelancer's side is never shown, because only clean files are delivered. Preview opens a lightbox for images and PDFs; others download (signed URL). Download errors show a toast.
- AR/EN: the decision bar has the primary at the end (left in AR). File names are LTR.

### CW-11 Approve implementers (batch) · `/client/projects/:projectId/handover` · UC-15 · FL-09 · **mockup: `screens/web-client-handover.html`**
```
 وافق على منفّذي مشروعك
 قبلت التصميم النهائي. عرضنا التنفيذ على مصممتك وقبلت. وافق لتبدأ الأعمال.
 ┌ HandoverCard ───────────────────────────────────────────────────────────┐
 │ تنفيذ متكامل I-01 · PRJ-…-S02                                           │
 │ (av) سارة القحطاني · مصممة ومنفّذة                                        │
 │ «مصممة داخلية بخبرة 9 سنوات في الفلل السكنية…» (short bio)               │
 │ صممت لك: التصميم الداخلي · التسليم النهائي 3 ملفات ›  [thumb][thumb]     │
 │ (◉ موافقة) (○ رفض)                                                       │
 └──────────────────────────────────────────────────────────────────────────┘
 ┌ HandoverCard: توريد وتركيب المطبخ I-06 … (○ موافقة) (◉ رفض)              ┐
 │ سبب الرفض * [________________________________] 0/1000                    │
 │ ℹ سيختار فريق المنصة منفّذًا آخر لهذه الخدمة                              │
 └──────────────────────────────────────────────────────────────────────────┘
 [T لاحقًا]                                        [P إرسال القرارات (2)]
```
- Each card has a segmented choice: Approve / Decline, with no default (the client must choose). Decline reveals a reason field of 10–1,000 characters.
- Submit is enabled when every card has a decision and every reason is valid.
- **No rating** is shown (Q-UX-3, OQ-5).
- **Result:** the screen lists each card's result: Approved → "Work will start / سيبدأ العمل"; Declined → "Returned to the platform team". If one card failed with 409: a banner "1 decision couldn't be saved because the service changed [Refresh]", and the other results stay.
- **States:**
  - One pending service shows a single card with the same layout.
  - None pending (for example a stale link): empty "No implementers waiting for approval" and [Back to project].
- Mobile equivalent: CM-09.

### CW-12 Rate freelancer · `/client/projects/:projectId/services/:serviceId/rate` · UC-18 · FL-12
- A dialog-like page (560): "How was your experience with Sara Al-Qahtani on Interior design?", RatingInput (5 stars, star 1 at the start, with labels), Comment (optional, 1,000), a privacy line "Only the platform team sees your rating / يطّلع على تقييمك فريق المنصة فقط".
- [P] Submit rating (disabled until a star is chosen) and [T] Later.
- After submit: read-only "You rated 4 ★ – Very good" on CW-09, and it cannot be changed.
- Error 409 (already rated): show the read-only state.

### CW-13 Messages inbox · `/client/messages` · UC-17
- A list of projects that have a chat: project title, last message preview (sender: text), time, unread badge. It is sorted by the latest message. A click opens CW-07.
- Empty: "No conversations yet. A chat opens when you submit a project."

### CW-14 Account · `/client/account` · UC-03, UC-23 · FL-14
Sections (left/right nav within the page):
- **Profile**: name, email (verified ✓ or Verify), mobile.
- **Language**: AR / EN, applied instantly (it also changes the language of emails and push messages).
- **Show Hijri date**: a switch, off by default.
- **Sign-in methods**: rows for Password, Mobile, Google and Apple, each with Linked / [Link]. [Unlink] is disabled on the last method, with "Keep at least one way to sign in".
- **Notifications**: email for chat messages (switch), email for reminders (switch), and workflow emails "Always on" (locked switch with an explanation).
- **Privacy**: [S] Download my data (PDPL), the terms and privacy links, and [D-outline] Delete account → CW-15.
- [T] Sign out.

### CW-15 Delete account · `/client/account/delete` · UC-03, FR-10
- An explanation: what is deleted (name, contacts, sign-in methods) and what is kept anonymized (projects, history, ratings).
- **Blocked state** (API 422 `account_has_active_work`, or pre-checked): "You can't delete your account while work is in progress" plus the list of services (IN_PROGRESS, AWAITING_CLIENT, DELIVERED, REVISION) with links, and "Ask the platform team to cancel them in the chat".
- **Allowed:** re-authentication (password, OTP or provider), then type "حذف" / "DELETE" to confirm, then [D] Delete my account. Success shows a goodbye screen and signs the user out.

---

## C. Client dialogs
All of them follow design-system §7.13: a reason of 10–1,000 characters with a counter, a primary button disabled until the input is valid, Esc with confirmation when text was entered, and the focus trapped inside the dialog.

| ID | Trigger (action) | Content | Primary EN / AR | Errors |
|---|---|---|---|---|
| DLG-01 Reply to question | `reply` on CW-09 | The freelancer's question (quoted), Reply * textarea, attachments (optional, scan states) | Send reply / إرسال الرد | 409 → banner + refresh |
| DLG-02 Request changes | `request-revision` on CW-10 | "Round 2 of 3 / الجولة 2 من 3", "What should change?" *, optional attachments; for implementation the label is "Snag list / قائمة الملاحظات" | Send request / إرسال الطلب | 422 `revision_limit_reached` → switch CW-10 to the limit state |
| DLG-03 Cancel service | `cancel` (T-19) on CW-09 | Reason *. **BR-19:** if it is a design with linked services waiting, a list "These linked services will be cancelled too: Full fit-out, Kitchen" + [T] "Want to keep them? Ask the platform team in the chat" | Cancel service / إلغاء الخدمة [D] | 409 |
| DLG-04 Decline implementer | inline on CW-11 (not a separate dialog on web; a bottom sheet on mobile) | Reason * | — | — |
| DLG-05 Delete draft | CW-01 / CW-02 draft row | "Delete this draft? Files you uploaded will be removed." | Delete draft / حذف المسودة [D] | — |
| DLG-06 Discard changes | leaving the wizard with unsaved field edits | "Leave without saving the latest changes?" | Leave / مغادرة · [S] Stay / البقاء | — |
