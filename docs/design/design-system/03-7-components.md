<!-- Part 3 of 4 of design-system.md (design/design-system.md). Contents: ../design-system.md -->
## 7. Components

Each component lists its **anatomy, variants, states, tokens** and **AR / EN** copy where it has fixed text.
Common states for every interactive component: **default, hover (web), focus-visible, pressed, disabled, loading**,
plus **error** for inputs. Disabled = 40 % opacity of content and `not-allowed` cursor on web, but disabled buttons
keep a tooltip or helper text explaining *why* (e.g. "Add at least one file to deliver").

### 7.1 Buttons

| Variant | Fill / text | Use |
|---|---|---|
| `primary` | `action.primary` / white | One per view: Submit project, Accept, Deliver, Assign |
| `secondary` | white, 1 px `border.strong` / `text.primary` | Secondary actions: Save draft, Request changes |
| `tertiary` (text) | transparent / `action.primary` | Low emphasis: Cancel in dialogs, "View history" |
| `danger` | `action.danger` / white | Destructive confirmations: Cancel service, Decline |
| `danger-outline` | white, border + text `action.danger` | Destructive action that opens a dialog |
| `accent` | `action.accent` / white | Marketing / onboarding only (max one per screen) |
| `icon` | 40×40 (web) / 48×48 (mobile), `radius.full` | Toolbar actions; always has an accessible label |

Sizes: `sm` 32 (web tables only), `md` 40 (web default), `lg` 48 (mobile default, primary on web forms).
Padding inline 16 (md) / 20 (lg); label `font.label.lg`; icon 20 at the start of the label, gap 8.
States: hover = `*-hover` token; pressed = `*-pressed`; focus = 2 px `border.focus` ring with 2 px offset;
**loading** = spinner replaces the start icon, label stays, button keeps its width and is not clickable
(`aria-busy="true"`); disabled as above.
Common labels: Submit / إرسال · Save draft / حفظ كمسودة · Accept / قبول · Decline / اعتذار · Deliver / تسليم ·
Request changes / طلب تعديلات · Approve / موافقة · Cancel / إلغاء · Back / رجوع · Next / التالي.

### 7.2 Text inputs (text, textarea, number, phone, e-mail, password, OTP)
- Anatomy: label · field (white, 1 px `border.strong`, `radius.md`, height 48 mobile / 40–48 web) · optional
  start icon / end adornment (e.g. `ر.س`, `m²`, show-password) · helper text · error text · character counter
  (textarea, at the end side).
- States: default · hover (border `text.secondary`) · focus (2 px `border.focus`) · filled · read-only
  (`bg.subtle`, no border) · disabled · **error** (border + text `feedback.error`, `alert-circle` icon, message,
  `aria-invalid`, `aria-describedby`).
- OTP: 4–6 separate boxes of 48×56, always LTR (box 1 on the left in both languages), auto-advance, paste fills all,
  `autocomplete="one-time-code"`, resend link with 60 s countdown (NFR-04): "Resend code in 0:42 / إعادة الإرسال
  بعد 0:42".
- Password: show / hide toggle with label "Show password / إظهار كلمة المرور".

### 7.3 Select and multi-select
- **Select**: field + `chevron-down` (not flipped) at the end; opens a listbox (web) or a bottom sheet (mobile, > 6
  options) with search when > 10 options (cities). Options show the localized name (`name_ar` / `name_en`, FR-71).
- **Multi-select** (styles, spaces, services): selected items as **chips** inside the field (wrap), each with a
  remove `x` (label "Remove Modern / إزالة عصري"); listbox items with checkboxes; "Clear all / مسح الكل".
- **Chip group** alternative for ≤ 12 visual options (design styles): toggle chips 40 px high, selected = `bg.selected`
  + `check` icon + `action.primary` border.
- States: default, open, focused option, selected, disabled option (e.g. service already in the project, BR-05, with
  helper "Already in this project / مضافة إلى المشروع"), empty search ("No results / لا توجد نتائج"), loading options
  (skeleton rows), error.

### 7.4 File upload with scan state (NFR-05)
Anatomy: drop zone (web: dashed 1.5 px `border.strong`, `radius.lg`, `upload` icon, "Drag files here or browse /
اسحب الملفات هنا أو تصفّح") / buttons on mobile ("Camera / الكاميرا", "Gallery / المعرض", "Files / الملفات"), the
allowed types and limit line ("JPG, PNG, HEIC, WEBP, PDF, DWG, DXF, SKP, Office, ZIP, MP4 · up to 100 MB each"),
then a list of **file tiles**.

File tile: file-type icon or image thumbnail · name (LTR isolated, ellipsis in the middle on web: `kitchen-final…v3.dwg`)
· size · state line · action.

| State | Visual | Text EN / AR | Action |
|---|---|---|---|
| `uploading` | Linear progress bar (fills from the start side), % | Uploading… 45% / جارٍ الرفع… 45% | Cancel (`x`) |
| `scanning` | Indeterminate bar `info` tone, `shield` icon | Checking the file for safety… / جارٍ فحص الملف أمنيًا… | — (cannot cancel) |
| `ready` | `check-circle` `success`, thumbnail | Ready / جاهز | Remove (draft only, FR-47) · Preview |
| `rejected` | `danger` border-start 3 px, `shield-alert` icon | Rejected: file type not allowed / مرفوض: نوع الملف غير مسموح · Rejected: larger than 100 MB / مرفوض: الحجم أكبر من 100 ميجابايت · Rejected: the file failed the security check / مرفوض: لم يجتز الملف الفحص الأمني | Remove |
| `failed` (network) | `warning` tone, `wifi-off` icon | Upload failed / تعذّر الرفع | Retry / إعادة المحاولة |
| `delivered` (locked) | `lock` icon, no remove | Delivered · cannot be removed / تم التسليم · لا يمكن الحذف | Download |

Rules: the parent action (Next, Deliver, Send) stays **disabled while any file is uploading or scanning**, with the
helper "Wait until all files are checked / انتظر حتى يكتمل فحص الملفات". Each tile announces its state change to
screen readers (`aria-live="polite"` / `SemanticsService.announce`). A **link** tile (cloud folder, 3D viewer,
FR-42) uses the `link` icon with the title and the URL (LTR).

### 7.5 Stepper (project wizard, 7 steps)
Steps (flows.md FL-03): 1 Property / العقار · 2 Spaces / المساحات · 3 Needs / الاحتياجات · 4 Budget / الميزانية ·
5 References / المراجع · 6 Services / الخدمات · 7 Review / المراجعة.

- Web (≥ lg): horizontal, step 1 at the **start** (right in Arabic); each step = numbered circle 32 px + label;
  connector line fills from the start. Below lg: compact header "Step 3 of 7 · Needs / الخطوة 3 من 7 · الاحتياجات"
  + progress bar.
- Mobile: compact header + progress bar always.
- Step states: `upcoming` (outline `border.strong`, number), `current` (filled `action.primary`, white number, bold
  label, `aria-current="step"`), `complete` (filled `teal.100`, `check` icon, clickable to go back), `error`
  (`danger` outline + `alert-circle`, label "has errors / بها أخطاء").
- Footer: Back (tertiary, start) · Save & exit (secondary) · Next / Submit (primary, end). Autosave indicator
  "Saved / تم الحفظ" with time, "Saving… / جارٍ الحفظ…", "Not saved: retry / لم يتم الحفظ: إعادة المحاولة".

### 7.6 Cards
- **Project card**: cover thumbnail (first reference image or a neutral illustration), title (user text, `dir=auto`),
  reference `PRJ-2026-000123` (LTR), city, property type, project status badge, services count with a mini status
  summary ("2 in progress · 1 waiting / 2 قيد التنفيذ · 1 بالانتظار"), unread chat dot.
- **Service card** (on the project page, FR-28): service name, type tag (Design / تصميم · Implementation / تنفيذ),
  status badge, freelancer (avatar + name, or "Not assigned yet / لم يُسند بعد"), revision counter "Revisions 1 of 3 /
  التعديلات 1 من 3", and a **next-step block** (clay `accent` start border 3 px) telling who acts: e.g. "Your turn:
  review the delivery / دورك: راجع التسليم".
- **Offer card** (freelancer): service, city, property, area, submitted date, "Hand-over offer / عرض استكمال
  التنفيذ" tag when flagged, Accept / Decline.
- Anatomy: `bg.surface`, `radius.lg`, `elevation.0` (border), padding 16 mobile / 24 web; whole card is a link with
  a single accessible name; inner buttons are separate focus stops.
- States: default, hover (`elevation.1`), focus ring around the card, selected (admin bulk view), **skeleton**.

### 7.7 Tables (admin, also freelancer lists on web)
- Header `bg.subtle`, `font.label.md`, sortable headers with `arrow-up-down` / `arrow-up` / `arrow-down` icons
  (vertical, not flipped) and `aria-sort`.
- Rows 56 px (comfortable) / 44 px (compact toggle), zebra off, hover `bg.subtle`, selected `bg.selected`, row
  checkbox at the start, row actions menu (`more-horizontal`) at the end.
- Columns are **logical**: first column at the start side. Numeric and date columns use tabular figures and are
  aligned to the **end**.
- Toolbar: search, filter chips (status, service, type, city, freelancer, dates: FR-65), "Clear filters / مسح
  الفلاتر", results count, export **[ASSUMPTION: not in release 1]**.
- Pagination at the bottom: "1–20 of 312 / 1–20 من 312", page size 20/50/100, chevrons flipped in RTL.
- Below `bp.md` the table becomes a list of cards (same data, same order).
- States: loading (5 skeleton rows), empty, empty-after-filter, error (see §7.17), stale-data banner after
  `409 status changed` (NFR-18).

### 7.8 Tabs
- Underline tabs, 48 px high, label `font.label.lg`, active = `action.primary` text + 3 px bottom indicator, inactive
  `text.secondary`. Optional count badge ("Messages 3 / الرسائل 3").
- Order follows reading direction; scrollable on mobile with fade at the ends. Keyboard: arrow keys move in the
  **visual** direction (in RTL, ← goes to the next tab), Home / End.
- Project page tabs: Overview / نظرة عامة · Services / الخدمات · Files / الملفات · Messages / الرسائل · History / السجل.

### 7.9 Timeline (status history, FR-66, §9)
- Vertical line on the **start** side, a dot per event coloured with the event's **status tone**, newest first
  **[ASSUMPTION]**.
- Event: status badge (to) · "from → to" in small text with the arrow flipped in RTL · actor name + role tag
  (Client / عميل · Freelancer / مستقل · Admin / مشرف · System / النظام) · date-time (Riyadh) · **reason** in a quoted
  block when present · links to deliverables of that round.
- Assignment events (assign, reassign, decline) use a `user-round-cog` icon and neutral tone.
- Collapsed after 10 events: "Show all 24 events / عرض كل الأحداث (24)".
- States: loading (3 skeleton events), empty ("No history yet / لا يوجد سجل بعد", only before submission).

### 7.10 Chat bubbles (project chat, FR-53..56)
- Own messages at the **end** side (left in Arabic, right in English), `teal.100` background, `teal.900` text;
  others at the start, `bg.surface` with border. `radius.xl` with the corner nearest the sender's edge at 4 px.
- Above others' messages: name + role tag (Admin messages also get a `shield` icon); below: time and, for own
  messages, delivery state: Sending / جارٍ الإرسال (clock) · Sent / أُرسلت (check) · Failed: tap to retry / تعذّر
  الإرسال: اضغط لإعادة المحاولة (`alert-circle`, danger).
- Message text `dir="auto"`, links underlined, attachments as compact file tiles (with scan states).
- System messages (status changes) are centred, `text.secondary`, no bubble.
- Hidden message (FR-54): "This message was hidden by an admin / أخفى المشرف هذه الرسالة", italic not used, `eye-off` icon.
- Day separators "Today / اليوم", "Yesterday / أمس", dates. "New messages / رسائل جديدة" divider.
- Composer: attach (`paperclip`) at the start, textarea (auto-grow to 5 lines), send (`send`, flipped in RTL) at the
  end, disabled when empty or while files are scanning.

### 7.11 Status badges (11 service statuses + 4 project statuses)

Anatomy: pill (`radius.full`), height 24 (web) / 28 (mobile), padding inline 8–10, icon 14–16 at the start + label
`font.label.md`. Tone colours from §3.3. The icon and the text carry the meaning; colour only groups.
Tone logic: **warning** = waiting for a freelancer · **client (violet)** = waiting for the client · **progress** =
work going on · **info** = handed in / with the admin · **paused / neutral** = blocked · **success / danger** = final.

#### Service statuses (SRS §4.1). Arabic is feminine (الخدمة)

| Code | EN label | AR label | Tone | Icon (Lucide) | Final |
|---|---|---|---|---|---|
| `WAITING_FOR_DESIGN` | Waiting for design | بانتظار التصميم | `neutral` | `hourglass` | No |
| `SUBMITTED` | Submitted | مُقدَّمة | `info` | `inbox` | No |
| `PENDING_ACCEPTANCE` | Pending acceptance | بانتظار القبول | `warning` | `user-round-search` | No |
| `PENDING_CLIENT_APPROVAL` | Pending client approval | بانتظار موافقة العميل | `client` | `user-round-check` | No |
| `IN_PROGRESS` | In progress | قيد التنفيذ | `progress` | `loader-circle` (static, not spinning) | No |
| `AWAITING_CLIENT` | Awaiting client | بانتظار رد العميل | `client` | `message-circle-question` | No |
| `DELIVERED` | Delivered | تم التسليم | `info` | `package-check` | No |
| `REVISION` | Revision | قيد التعديل | `revision` | `rotate-ccw` | No |
| `ON_HOLD` | On hold | متوقفة مؤقتًا | `paused` | `pause-circle` | No |
| `COMPLETED` | Completed | مكتملة | `success` | `circle-check` | Yes |
| `CANCELLED` | Cancelled | ملغاة | `danger` | `circle-x` | Yes |

Client-facing helper line under the badge (optional, cards and service header) **[ASSUMPTION: copy to be reviewed by
the client]**: e.g. `PENDING_ACCEPTANCE` → "We offered your service to a freelancer / عرضنا خدمتك على مستقل";
`DELIVERED` → "Review the delivery / راجع التسليم"; `REVISION` → "The freelancer is applying your changes (round 2 of
3) / يعمل المستقل على تعديلاتك (الجولة 2 من 3)".
Badge modifier: a **hand-over offer** adds a small "Hand-over / استكمال" tag next to the `PENDING_ACCEPTANCE` badge.

#### Project statuses (SRS §4.4). Arabic is masculine (المشروع)

| Code | EN label | AR label | Tone | Icon |
|---|---|---|---|---|
| `DRAFT` | Draft | مسودة | `neutral` | `pencil-line` |
| `ACTIVE` | Active | نشط | `progress` | `activity` |
| `COMPLETED` | Completed | مكتمل | `success` | `circle-check` |
| `CANCELLED` | Cancelled | ملغى | `danger` | `circle-x` |

Arabic labels are a draft; the client reviews the Arabic wording **[ASSUMPTION, as SRS §6.1]**. The string keys are
`status.service.<CODE>` and `status.project.<CODE>` in i18next and ARB files.

### 7.12 Toasts / snackbars
- Web: top-end corner (top-left in Arabic), stack max 3, width 360; mobile: bottom, above the tab bar, full width
  minus 16 margins.
- Variants: `success` (`circle-check`), `info`, `warning`, `error` (`circle-alert`). Surface white, 4 px start border in
  the tone colour, `elevation.2`, `radius.md`.
- Auto-dismiss 5 s (success / info); **error and warning stay** until closed. Paused on hover / focus. Optional one
  action ("Undo / تراجع", "Retry / إعادة المحاولة", "Refresh / تحديث" for 409).
- `role="status"` (success / info) or `role="alert"` (error); Flutter `SnackBar` + `SemanticsService.announce`.
- Never the only place for important information: workflow results also show on the page.

### 7.13 Dialogs, including dialogs with a mandatory reason
- Modal, `bg.surface`, `radius.xl`, `elevation.3`, width 480 (web, 560 for lists), mobile as a **bottom sheet**
  (full-screen when it has a textarea and the keyboard is open). Title `font.heading.md`, body, actions at the end
  (mobile: stacked, primary at the bottom). Close `x` at the end of the header.
- Focus is trapped, moves to the first field (or the title when no field), `Esc` closes unless the reason has text
  (then "Discard?" confirmation), focus returns to the trigger.
- **Reason dialog** (T-05, T-10, T-11 question, T-14 change comments, T-17, T-19, T-20, T-21, T-22, FR-46 extra
  rounds; BR-14): textarea labelled with the specific purpose, **required**, min 10 / max 1,000 characters
  **[ASSUMPTION]**, counter at the end, primary button disabled until valid; hint "Everyone on the project will see
  this reason in the history / سيظهر هذا السبب في سجل الخدمة" when the reason is visible to the client
  **[ASSUMPTION: visibility per §9]**. Destructive dialogs use a `danger` primary button with the action as label
  ("Cancel service / إلغاء الخدمة"), never "OK".

| Dialog | Title EN / AR | Reason label EN / AR | Primary |
|---|---|---|---|
| Decline offer (T-05) | Decline this offer? / الاعتذار عن هذا العرض؟ | Reason for declining / سبب الاعتذار | Decline / اعتذار (danger) |
| Decline implementer (T-10) | Decline this implementer? / رفض هذا المنفّذ؟ | Reason / السبب | Decline / رفض (danger) |
| Ask the client (T-11) | Ask the client / سؤال العميل | Your question / سؤالك | Send question / إرسال السؤال |
| Request changes (T-14) | Request changes / طلب تعديلات | What should change? / ما التعديلات المطلوبة؟ (+ "Round 2 of 3 / الجولة 2 من 3") | Send request / إرسال الطلب |
| Put on hold (T-17) | Put on hold / إيقاف مؤقت | Reason / السبب | Put on hold / إيقاف مؤقت |
| Cancel service (T-19, T-20) | Cancel this service? / إلغاء هذه الخدمة؟ | Reason for cancelling / سبب الإلغاء (+ BR-19 linked services list) | Cancel service / إلغاء الخدمة (danger) |
| Reassign (T-21) | Reassign service / إعادة إسناد الخدمة | Reason / السبب (+ freelancer picker) | Reassign / إعادة الإسناد |
| Unlink from design (T-22) | Unlink from design / فك الارتباط بالتصميم | Reason / السبب | Unlink / فك الارتباط |
| Extra revisions (FR-46) | Grant extra revision rounds / منح جولات تعديل إضافية | Reason / السبب (+ number stepper 1–3) | Grant / منح |

### 7.14 Empty, loading and error states (every list and page)

| State | Pattern | Example EN / AR |
|---|---|---|
| **Empty (first use)** | Line illustration (from `assets/illustrations/`, 160 px), title, one sentence, one primary action | "No projects yet / لا توجد مشاريع بعد" · "Create your first project to request design or fit-out services. / أنشئ مشروعك الأول لطلب خدمات التصميم أو التنفيذ." · "Create project / إنشاء مشروع" |
| **Empty (filtered)** | No illustration, text + "Clear filters / مسح الفلاتر" | "No services match these filters / لا توجد خدمات تطابق الفلاتر" |
| **Loading** | **Skeletons** shaped like the content (cards, rows, timeline); shimmer disabled with reduced motion; spinner only inside buttons and for < 1 s actions; `aria-busy` on the region | — |
| **Error (load)** | `cloud-off` icon, title, plain reason, Retry, support code (correlation id, LTR, copyable) | "We couldn't load your projects / تعذّر تحميل مشاريعك" · "Retry / إعادة المحاولة" |
| **Offline** (mobile) | Persistent banner on top, cached data stays visible, actions disabled | "You're offline. Showing saved data. / أنت غير متصل. نعرض البيانات المحفوظة." |
| **No access (403)** | Full-page message + "Back to home / العودة للرئيسية" | "You don't have access to this page / لا تملك صلاحية الوصول لهذه الصفحة" |
| **Not found (404)** | Same pattern | "This page doesn't exist / هذه الصفحة غير موجودة" |
| **Conflict (409, NFR-18)** | Inline warning banner + Refresh | "This service changed while you were viewing it. / تغيّرت حالة هذه الخدمة أثناء عرضك لها." · "Refresh / تحديث" |
| **Update required (426)** | Blocking full screen (mobile) + store button | "Please update the app to continue / يرجى تحديث التطبيق للمتابعة" |

### 7.15 Notification list (FR-58)
- Web: bell icon in the top bar with an unread counter (max "99+"), opens a 400 px panel; full page at
  `/notifications`. Mobile: tab "Notifications / الإشعارات".
- Item: tone icon (status tone of the event), title (bold when unread), one-line body, relative time, unread dot
  `action.primary` at the end. Whole item is a link to the project / service. Swipe (mobile) or menu (web): "Mark as
  read / تعليم كمقروء".
- Header: "Mark all as read / تعليم الكل كمقروء"; filters "All / الكل" · "Unread / غير المقروء".
- Grouped by "Today / اليوم", "This week / هذا الأسبوع", "Earlier / أقدم".
- States: loading (skeleton items), empty ("You're all caught up / لا توجد إشعارات جديدة"), error.
- Push permission (mobile, NFR-16): asked in context after the first project submission, with an explanation sheet
  first ("Get notified when your designer delivers / اعرف فور تسليم المصمم").

### 7.16 Star rating input (client only, FR-61..62)
- Five 40 px stars (48 px touch target), star 1 at the **start**, filled `rating.star`, empty outline
  `rating.star-empty`. Selection label next to it: 1 Poor / ضعيف · 2 Fair / مقبول · 3 Good / جيد · 4 Very good /
  جيد جدًا · 5 Excellent / ممتاز.
- Accessibility: a **radio group** named "Rate {freelancer name} / قيّم {name}", each star a radio "4 out of 5
  stars / 4 من 5 نجوم"; arrow keys follow visual direction. Flutter: `Semantics(slider/inMutuallyExclusiveGroup)`.
- Optional comment textarea (max 1,000), Submit disabled until a star is chosen; after submit, read-only display
  "Your rating / تقييمك" (cannot be changed, FR-62). "Later / لاحقًا" keeps a reminder card on the project.
- Read-only rating (freelancer and admin views): stars at 16 px + numeric average "4.6 (12)" (LTR isolated).

### 7.17 Navigation (shared names)
- Web: side nav (264 px, on the start side, collapsible to 72 px icons at `md`), top bar with search (admin), language
  switch "English / العربية" (each written in its own language), notifications, account menu. Breadcrumbs with
  flipped chevrons.
- Mobile: bottom tab bar (Home / الرئيسية · Projects / المشاريع · Messages / الرسائل · Notifications / الإشعارات ·
  Account / الحساب), labels always visible, 64 px high + safe area; tab order follows the reading direction (Home at
  the start side).
- Language switch reloads strings and direction **without** losing the current page or form data.

### 7.18 Other small components
Checkbox, radio, switch (48 px touch, `border.strong` outline, `action.primary` when on; the switch thumb moves to the
**end** when on), avatar (initials fallback in the user's script), tag (service type, role), divider, tooltip (web
only, never holds essential info), progress bar, link, banner (info / warning / error, full width, dismissible unless
blocking), countdown text (OTP).

---

