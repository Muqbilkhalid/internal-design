# Wireframes: Flutter client app (clients only)

Version 0.1 · 2026-12-17 · UI/UX Designer · P1 / M5 / t3

| Item | Value |
|---|---|
| Covers | CM-00..CM-16 and the auth stack AU-01..AU-07 on mobile, plus the mobile versions of DLG-01..DLG-06 (bottom sheets) |
| Reference frame | 390×844 (compact). Margins 16, controls 48, touch targets ≥ 48 dp (design-system §5) |
| Final mockups | `screens/mobile-client-home.html`, `screens/mobile-client-project.html`, `screens/mobile-client-delivery-review.html` (phone frame, AR/EN toggle) |
| Deep links (Q-UX-4) | `app://projects/{id}`, `app://services/{id}`, and the https universal links `/client/projects/{id}` (and `/client/projects/{id}/services/{sid}`) |

**Mobile rules**
- **Bottom tabs** (start → end): Home / الرئيسية · Projects / المشاريع · Messages / الرسائل · Notifications / الإشعارات · Account / الحساب. In AR, Home is on the right.
- Flows that create or act on something open as **full-screen stacks** over the tabs, with ‹ back (flipped in RTL).
- **Dialogs become bottom sheets.** A sheet with a textarea goes full-screen while the keyboard is open.
- The **primary action** is a full-width 48 px button at the bottom (sticky above the safe area); secondary is a text or outline button above it.
- **Offline:** a persistent banner, cached lists stay visible, and actions are disabled. Pull to refresh on every list. 409 → a MaterialBanner with [Refresh].
- **Push:** the payload carries only ids; a tap opens the deep link and the app fetches the data. If signed out: sign in, then the target.

---

### CM-00 Launch · Splash, forced update, offline
- **Splash:** logo on canvas, with the khatam outline motif (design-system §1).
- **Forced update** (API 426 `update_required`): a blocking full screen "Please update the app to continue / يرجى تحديث التطبيق للمتابعة" with [Update] (opens the store).
- **Offline at launch** with no cache: "You're offline. Connect to continue" and [Retry].

### CM-01 Onboarding (first launch) · UC-01
- 3 slides: Describe your project · We match you with a professional · Track design to hand-over. A language switch at the top end (العربية / English) and a dot indicator. [Create account] (primary) and [Sign in] (text). Skip is available.

### Auth stack (AU-01..AU-07): same content as web (`wireframes-web-client.md` §A)
- One column. The method buttons are full width. On iOS, Apple is the first provider button (NFR-16).
- AU-04 uses the native phone keyboard. AU-05 uses SMS autofill (`autofillHints: oneTimeCode`).
- AU-12 Terms opens an in-app web view.
- AU-08 (admin) and AU-11 (invitation) are not in the app.

### CM-02 Home (tab 1) · UC-22, 10, 12, 15, 18 · **mockup: `screens/mobile-client-home.html`**
```
┌──────────────────────────────┐
│ مرحبًا عبدالله           🔔  │
│ ┌ يحتاج إجراءك (3) ────────┐ │
│ │🟣 راجع التسليم            │ │
│ │  فيلا العائلة · التصميم ›│ │
│ │🟣 وافق على المنفّذ        │ │
│ │  شقة الروضة · تنفيذ    › │ │
│ │⭐ قيّم سارة القحطاني    › │ │
│ └───────────────────────────┘ │
│ مشاريعي النشطة        الكل › │
│ ┌ProjectCard (cover, title,┐ │
│ │ ref, status, 3 services) │ │
│ └──────────────────────────┘ │
│                     [+ مشروع]│ FAB at the end side
│ 🏠  📁  💬  🔔  👤            │
└──────────────────────────────┘
```
- The cards are the same as CW-01. The FAB "New project" sits at the bottom end (left in AR).
- **Empty:** an illustration, "No projects yet", and [Create project] full width.
- **Loading:** skeletons. **Error:** ErrorState with retry. **Offline:** the banner over cached data.

### CM-03 Projects list (tab 2) · UC-22
- Segmented chips: All · Drafts · Active · Completed · Cancelled (horizontal scroll). A search icon in the app bar, and filters in a bottom sheet (service, type, city).
- Project cards in a vertical list. Swipe on a draft (towards the end) → Delete (confirmation sheet = DLG-05).
- Empty and filtered-empty states as on web.

### CM-04 Project wizard (stack) · UC-04, UC-05 · FL-03
```
┌──────────────────────────────┐
│ ✕   مشروع جديد     تم الحفظ ✓│
│ الخطوة 6 من 7 · الخدمات      │
│ ▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▭▭▭        │ progress (fills from the start)
│ تصميم                        │
│ ☑ التصميم الداخلي          ⓘ │
│ ☐ تخطيط المساحات           ⓘ │
│ تنفيذ                        │
│ ☑ تنفيذ متكامل  يتطلب تصميمًا│
│   ◉ ربط بـ: التصميم الداخلي ▾│
│   ○ لدي تصميم جاهز (إرفاق)   │
│   ℹ ستنتظر حتى تقبل التصميم  │
│   + ملاحظة للخدمة            │
├──────────────────────────────┤
│ [ رجوع ]          [ التالي › ]│ sticky footer
└──────────────────────────────┘
```
- The same 7 steps and rules as CW-03, one step per screen. ✕ opens a sheet: "Save as draft / Discard changes / Continue editing" (DLG-06).
- **Uploads (step 5 and own design):** a sheet with Camera / Gallery / Files, then file tiles with upload and scan states. The app keeps uploading while it is in the background for up to 10 minutes **[ASSUMPTION-UX]**.
- **Map pin:** a full-screen map picker (optional).
- Step 7 Review: collapsible summary sections with [Edit], the email-verification card if needed, and [Submit project] full width.
- **After the first submit:** the CM-16 push pre-prompt.

### CM-05 Project page (stack) · UC-22, UC-06 · **mockup: `screens/mobile-client-project.html`**
```
┌──────────────────────────────┐
│ ‹  فيلا العائلة – الملقا   ⋯ │  ⋯ = Add service / Edit details
│ [نشط] PRJ-2026-000123        │
│ الرياض · فيلا · 420 م²       │
│ (الخدمات)(التفاصيل)(المراجع)(الرسائل 2)│
│ ┌ التصميم الداخلي [تم التسليم]┐│
│ │ سارة القحطاني · تعديلات 1/3 ││
│ │▌دورك: راجع التسليم         ││
│ │ [   راجع التسليم   ]        ││
│ └────────────────────────────┘│
│ ┌ تنفيذ متكامل [بانتظار التصميم]┐│
│ │ يبدأ بعد قبولك التصميم      ││
│ └────────────────────────────┘│
└──────────────────────────────┘
```
- The segments are Services · Details (CW-05) · References (CW-06) · Messages (CM-12 inline).
- The hand-over banner "2 implementers waiting for your approval" → CM-09.
- On **expanded** width (≥ 840, tablets) the layout is two panes: the services list and the selected service **[ASSUMPTION]**.

### CM-06 Add services (stack) · UC-06
- The same as wizard step 6, alone. [Add services] full width.

### CM-07 Service page (stack) · UC-10, 12, 15, 16, 22, 25
- Header: service name, status badge, helper line and reference.
- **Next-step card** (clay border) with the primary action from `allowedActions` (the same mapping as CW-09).
- Sections: Freelancer (name from IN_PROGRESS on; "We offered your service to a freelancer" before that, Q-UX-2) · Deliveries (rounds list → CM-08) · Questions and replies (reply sheet = DLG-01) · Revisions counter · Timeline (collapsed to 5, "Show all").
- ⋯ menu: Cancel service (aA) → a full-screen sheet with a reason and the BR-19 list (DLG-03).
- ON_HOLD, COMPLETED and CANCELLED banners as on web.

### CM-08 Review delivery (stack) · UC-12, UC-13 · **mockup: `screens/mobile-client-delivery-review.html`**
- The freelancer's note, a swipeable image gallery (the order follows the reading direction; images never flip), files with Open / Share, and links opening in an in-app browser.
- The sticky bottom: the counter "Revisions used 1 of 3", then [Request changes] (outline) above [Accept final design] (primary, full width).
- **Limit state:** Request changes is disabled, with a warning card and [Open chat].
- Request changes opens a full-screen sheet (DLG-02) with "Round 2 of 3".
- Accept opens a confirmation sheet with the irreversibility text.

### CM-09 Approve implementers (stack) · UC-15
- The same content as CW-11, as stacked cards. Each card has a segmented control (Approve / Decline); Decline expands a reason field inside the card. [Send decisions (2)] is sticky and full width.
- Results are shown in place. For a partial 409, the failed card is highlighted with [Refresh].

### CM-10 Rate freelancer (bottom sheet) · UC-18
- The stars (48 dp targets, star 1 at the start), the label, an optional comment, the "Only the platform team sees your rating" note, [Submit] and [Later].

### CM-11 Messages inbox (tab 3) · UC-17
- A list of project chats with the unread badge, last message and time. Empty: "No conversations yet".

### CM-12 Chat thread (stack) · UC-17
- The same bubbles as web. The composer sits at the bottom above the keyboard: 📎 (sheet: Camera / Gallery / Files) at the start, send ➤ (flipped in RTL) at the end. Failed messages show "Tap to retry".
- A new message while the thread is open shows "New messages ↓" when the user has scrolled up.

### CM-13 Notifications (tab 4) · UC-23, UC-24
- The same items as SH-02, grouped by Today / This week / Earlier. Swipe → Mark as read; "Mark all as read" sits in the app bar. A tap opens the deep link.
- Target not visible (404): a snackbar "This item is no longer available".

### CM-14 Account (tab 5) · UC-03, UC-23
- Sections as on CW-14, plus **Push notifications** (a switch that links to the OS settings if the permission was denied) and the app version.
- Sign out sits at the bottom (confirmation sheet).

### CM-15 Delete account (stack) · UC-03
- The same content and blocked state as CW-15. Re-authentication uses OTP, password, or the Google/Apple sheet. Required by the App Store and Google Play (NFR-16).

### CM-16 Push permission pre-prompt (sheet) · UC-23 · NFR-16
- Shown once, after the first project submit: an illustration, "Get notified when your designer delivers or asks you something / اعرف فور تسليم المصمم أو عند وجود سؤال لك", then [Allow notifications] (which triggers the OS prompt) and [Not now].
- If refused: the user is asked again only from Account › Push.

### Mobile versions of the client dialogs
| ID | Mobile pattern |
|---|---|
| DLG-01 Reply | Full-screen sheet: the quoted question, the reply textarea, attachments, [Send reply] |
| DLG-02 Request changes | Full-screen sheet with "Round n of N" |
| DLG-03 Cancel service | Full-screen sheet: reason + the BR-19 linked list + the [Ask in chat] link; [Cancel service] in danger |
| DLG-04 Decline implementer | Inline reason inside the CM-09 card |
| DLG-05 Delete draft | Small confirmation sheet |
| DLG-06 Discard changes | Action sheet: Save as draft / Discard / Keep editing |

---

## Use case → screens with AR/EN notes (all roles)
This table closes the task's "done when": every UC has screens, and each has its AR/EN note. All screens exist in both languages. The notes list what changes between them beyond the mirroring.

| UC | Screens | AR / EN notes |
|---|---|---|
| UC-01 Sign up | AU-02..AU-07, CM-01 | Phone, OTP and e-mail are LTR in both; the consent links point to the AR or EN terms; the language chosen at sign-up sets the UI and the e-mails |
| UC-02 Sign in | AU-01, AU-04, AU-05, AU-08..AU-11 | OTP boxes LTR; the "Resend in 0:42" countdown uses Latin digits; the masked phone/e-mail in AU-08 is isolated LTR |
| UC-03 Profile / delete | CW-14, CW-15, CM-14, CM-15, FW-09, AW-19 | The language switch writes each language in its own script; the confirm word is "حذف" in AR and "DELETE" in EN |
| UC-04 Create project | CW-03, CM-04 | The stepper starts at the start side; `ر.س` comes after the number in AR and "SAR" before it in EN; the m² unit at the end; dates in Gregorian with Latin digits |
| UC-05 Services + link | CW-03 step 6, CW-08, CM-04, CM-06 | Service names come from `name_ar` / `name_en`; codes (D-01) are isolated LTR |
| UC-06 Edit / add / cancel | CW-04..CW-06, CW-08, DLG-03, CM-05..CM-07 | The reason counter "0/1000" sits at the end side; the BR-19 list uses localized service names |
| UC-07 Assign / reassign | AW-02, AW-05, AW-07, DLG-10 | Names in Arabic script in AR (as entered); city tags localized; the rating "4.8 (21)" is isolated LTR |
| UC-08 Respond to offer | FW-02, FW-03, DLG-07 | The "Hand-over / استكمال" tag; the budget range format per language |
| UC-09 Ask client | FW-05, DLG-08 | Question text `dir=auto` (it may be in either language) |
| UC-10 Reply | CW-01, CW-09, DLG-01, CM-02, CM-07 | The quoted question keeps its own direction inside the dialog |
| UC-11 Deliver | FW-05, DLG-09 | File names LTR with a middle ellipsis; "Round 2 / الجولة 2" |
| UC-12 Review delivery | CW-10, DLG-02, CM-08, AW-07 | The decision bar primary sits at the end side; galleries swipe in the reading direction, images never flipped |
| UC-13 Extra rounds | DLG-14, AW-07, CW-10 (limit state), FW-05 | "3 of 3 / 3 من 3"; the stepper +/− buttons are not mirrored |
| UC-14 Release after design | FW-03 (hand-over banner), AW-02 (notes), CW-04 | The System actor reads "Platform / المنصة" for clients and "System / النظام" for admins |
| UC-15 Approve implementer | CW-11, CM-09, DLG-04 | The bio is user text (`dir=auto`); the Approve/Decline segment order follows the reading direction |
| UC-16 Hold / resume / cancel | AW-07, DLG-11..DLG-13, CW-09, FW-05 | The pause icon is not flipped; the reason is shown in a quote block with a start border |
| UC-17 Chat | CW-07, CW-13, FW-07, FW-08, AW-08, AW-09, CM-11, CM-12 | Own bubbles at the end side; the send icon flipped in RTL; message text `dir=auto` |
| UC-18 Rate | CW-12, CM-10, AW-12, AW-13, DLG-15 | Star 1 at the start side; the labels Poor…Excellent / ضعيف…ممتاز; not shown to freelancers |
| UC-19 Manage freelancers | AW-10..AW-12, DLG-16 | The bio may be in either language (`dir=auto`); e-mail and phone LTR |
| UC-20 Catalog / lookups | AW-16, AW-17 | AR inputs RTL and EN inputs LTR side by side in both UI languages |
| UC-21 Admins / clients | AW-14, AW-15 | "Deleted user / مستخدم محذوف" for anonymized users |
| UC-22 Track / dashboards | CW-01, CW-02, CW-04, CW-09, CM-02, CM-03, CM-05, CM-07, FW-01, FW-04, FW-06, AW-01, AW-03, AW-04, AW-06 | Table columns follow the reading direction; numbers and dates use tabular Latin digits and end alignment |
| UC-23 Notifications | SH-02, CM-13, CM-16, CW-14 | Relative times "منذ 5 دقائق / 5 min ago"; push texts in the user's language (FR-60) |
| UC-24 Reminders | SH-02, CM-13, AW-01 (offers > 48 h, inactive > 3 days) | "Waiting 2 days / بانتظار منذ يومين" (Arabic dual form handled in the strings) |
| UC-25 History | CW-09, CM-07, FW-05, AW-07, AW-12, AW-18 | The timeline line sits on the start side; "from → to" arrow flipped in RTL; newest first |
