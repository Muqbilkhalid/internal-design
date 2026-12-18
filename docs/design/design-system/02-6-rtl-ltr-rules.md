<!-- Part 2 of 4 of design-system.md (design/design-system.md). Contents: ../design-system.md -->
## 6. RTL / LTR rules

Arabic (`ar`, RTL) is the default language **[ASSUMPTION: default for new visitors is Arabic, user can switch; the choice
is saved on the profile (FR-11)]**.

### 6.1 Layout mirroring
- Web: `<html dir="rtl" lang="ar">` / `dir="ltr" lang="en"`. Use **only logical properties**: `ms-/me-/ps-/pe-`,
  `start-/end-`, `text-start/text-end`, `border-s/border-e`, `rounded-s/rounded-e`. Physical `left/right`, `ml/mr`,
  `pl/pr`, `text-left/right` are **banned** (add an ESLint / stylelint rule).
- Flutter: `Directionality` comes from the locale; use `EdgeInsetsDirectional`, `AlignmentDirectional`,
  `PositionedDirectional`, `BorderRadiusDirectional`, `TextAlign.start/end`. `EdgeInsets.only(left:…)` is banned.
- Things that **mirror**: page structure (side nav on the start side, i.e. right in Arabic), reading order, back
  buttons, breadcrumbs, the wizard stepper (step 1 at the start), progress bars (fill from the start), tab order,
  table column order (first column at the start), the timeline line (on the start side), chat bubbles (own messages at
  the end), toasts (corner at the end-top on web), swipe actions, carousel / gallery direction, slider and the star
  rating (star 1 at the start).
- Things that **do not mirror**: images, renders, plans and photos uploaded by users (never flip content), logos,
  maps, video players and media controls, charts' numeric values, clocks, phone numbers, IDs, codes, file names,
  e-mail addresses, URLs, the shape of checkmarks.

### 6.2 Icons

Icon set: **Lucide** (ISC licence), same icon names on web (`lucide-react`) and Flutter (`lucide_icons` package or the
SVGs exported to `assets/icons/`) **[ASSUMPTION]**. Stroke 1.75 px, 20 px default.

| Flip in RTL (directional meaning) | Do **not** flip |
|---|---|
| `arrow-left` / `arrow-right` (back / next) | `check`, `check-circle`, `x`, `plus`, `minus` |
| `chevron-left` / `chevron-right`, `chevrons-*` (pagination, list "open" affordance) | `search` |
| `send` (paper plane in chat) | `clock`, `hourglass`, `calendar` |
| `reply`, `undo-2` / `redo-2` | `play`, `pause` (media and ON_HOLD badge) |
| `log-out`, `log-in` | `upload`, `download`, `chevron-up/down` (vertical) |
| `list`, `list-ordered`, `text-align-start/end`, `indent` | `star`, `heart`, `bell`, `user`, `phone` |
| `external-link`, `corner-*` arrows | `refresh-cw`, `rotate-cw` (circular, time-based) |
| `message-square` with a tail (tail on the start side) | Brand logos, file-type icons, `help-circle` (but use `؟` glyph variant in AR if drawn custom) |

Web: icons that flip get the `rtl:-scale-x-100` class through an `<Icon flip="rtl">` prop. Flutter: wrap with
`Directionality`-aware `Transform.flip(flipX: isRtl)` in an `AppIcon(…, mirrorInRtl: true)` widget. The list lives in one
place in each code base.

### 6.3 Numbers and digits

**Recommendation: Western (Latin) digits 0–9 in both languages** **[ASSUMPTION: to confirm with the client]**.
Reasons: phone numbers, plate-style IDs (`PRJ-2026-000123`), OTP codes, prices and dates are entered and read with
Latin digits on Saudi government and banking apps; mixing digit systems between input (keyboards often type Latin) and
display confuses users; admin tables align better.

- Web: never call `Intl` with plain `ar-SA` (it outputs Arabic-Indic digits `١٢٣`). Use the locale
  **`ar-SA-u-nu-latn`** for numbers and dates; `en-SA` for English.
- Flutter: format with `NumberFormat`/`DateFormat` and force Latin digits (`NumberFormat.decimalPattern('ar')` →
  verify digits in QA; if a locale returns Arabic-Indic digits, use `'ar_SA'` with a Latin-digit override).
- Inputs accept **both** digit systems and normalise to Latin before validation (OTP, phone, area, budget).

### 6.4 Mixed-direction text (bidi)
- Every value of the "other" direction inside a sentence is **isolated**: web `<bdi>` or `unicode-bidi: isolate`;
  Flutter `Text.rich` with `⁨…⁩` (FSI/PDI) or a nested `Directionality`.
- Always isolated, and always LTR: phone numbers, e-mails, URLs, IDs, file names, OTP codes, measurements
  (`120 m²`).
- User text (project title, chat messages, notes) is shown as typed: set `dir="auto"` on web and
  `textDirection: null` + `TextDirection` detection (`Bidi.detectRtlDirectionality`) in Flutter, so an English chat
  message inside the Arabic UI reads correctly.
- Punctuation: Arabic UI uses Arabic comma `،` and question mark `؟` in strings.
- Text inputs: `dir="auto"` for free text, fixed `dir="ltr"` for e-mail, phone, URL, OTP, numeric fields.

### 6.5 Forms
- Label above the field, aligned to the start. Required fields: asterisk after the label + "(required / مطلوب)" in
  the accessible name. Optional fields are labelled "(optional / اختياري)" when most fields are required.
- Helper text and errors under the field, aligned to the start, with an icon (`alert-circle`, not flipped).
- Action row: primary button at the **end** side on web (left in Arabic, right in English), secondary before it.
  On mobile, primary is full width at the bottom, secondary as a text button above it.
- LTR-value fields (phone, e-mail, URL, OTP) keep the label aligned to the page start; the **value** is typed and
  shown LTR, left-aligned inside the box in both languages. Plain number fields (area, budget) follow the page
  direction (right-aligned in Arabic) with the unit adornment (`m²`, `ر.س`) at the end side.
- Validation on blur, then live after the first error; on submit, focus moves to the first invalid field
  (flows.md: wizard jumps to the first step with errors).

### 6.6 Dates and time
- Stored UTC, shown in **Asia/Riyadh** (architecture §9).
- Gregorian always shown; **Hijri optional** as a second line or after a separator, controlled by a profile setting
  **[ASSUMPTION: off by default]** (FR-70).

| Context | Arabic | English |
|---|---|---|
| Full date | `17 ديسمبر 2026` | `17 Dec 2026` |
| With Hijri (setting on) | `17 ديسمبر 2026 · {d} {month} {y} هـ` | `17 Dec 2026 · {d} {month} {y} AH` |
| Date + time | `17 ديسمبر 2026، 3:45 م` | `17 Dec 2026, 3:45 PM` |
| Relative (≤ 7 days) | `منذ 5 دقائق` · `أمس` | `5 min ago` · `Yesterday` |
| Table (admin) | `2026-12-17` (ISO, sortable) | `2026-12-17` |

Hijri: `Intl.DateTimeFormat('ar-SA-u-ca-islamic-umalqura-nu-latn')` on web; `hijri` Dart package (Umm al-Qura) in
Flutter **[ASSUMPTION: package choice for the mobile team]**. 12-hour clock with `ص / م` and `AM / PM`. Week starts on
**Sunday** in date pickers.

### 6.7 Currency (SAR)
- Amounts are integers in SAR (budgets are information only, BR-21), thousands separator `,`, no decimals unless
  needed.
- Arabic: number then `ر.س` → `12,500 ر.س`. English: `SAR 12,500`. Ranges: `50,000 – 80,000 ر.س` / `SAR 50,000 – 80,000`.
- The new Saudi Riyal symbol (Unicode U+20C1) may replace the text code **only after** the bundled fonts support it
  **[ASSUMPTION: text codes in release 1]**.
- The whole amount (number + code) is one isolated LTR/RTL-safe unit: wrap in `<bdi>` / FSI-PDI, never split across
  lines (`white-space: nowrap`).

### 6.8 Phone numbers (+966)
- Display (always LTR, isolated): `+966 5X XXX XXXX` (e.g. `+966 55 123 4567`).
- Input: field is `dir="ltr"`, a fixed, non-editable `+966` prefix inside the field on its **left** in both languages
  (numbers read LTR), the user types the 9 digits starting with `5`; also accepts a pasted `05…` or `+9665…` and
  normalises to E.164 `+9665XXXXXXXX` (architecture §9). Keyboard: `inputmode="tel"` / `TextInputType.phone`.
- Error copy: "Enter a Saudi mobile number starting with 5" / "أدخل رقم جوال سعودي يبدأ بالرقم 5".

---

