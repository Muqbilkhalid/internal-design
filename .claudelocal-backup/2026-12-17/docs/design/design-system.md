# Design System: "Masar" UI kit (RTL-first, Arabic + English)

| | |
|---|---|
| Version | 0.1 (draft for review) |
| Date | 2026-12-17 |
| Phase / task | P1 · M5 · t2 |
| Platforms | Web app (React + TS + Vite + Tailwind, all roles) · Flutter client app (Android 8+, iOS 15+) |
| Inputs | `docs/analysis/srs-v0.2.md` §3.13, §4.1, §4.4, §8 (NFR-09/10/11) · `docs/architecture/architecture.md` §9 · `docs/design/flows.md` |
| Machine-readable tokens | [`tokens.json`](tokens.json) (same values as this document; this document wins if they differ) |

"Masar" (مسار, "path / track") is a **working name for the design system only**, not a product name **[ASSUMPTION]**.
Anything not confirmed by the SRS or the client is marked **[ASSUMPTION]**.

---

## 1. Brand direction

**Idea: "the calm workshop".** The product moves a home or a shop from an idea to a finished space. The UI should feel
like a well-run studio: warm natural materials, clear tracking, nothing loud. The client's photos and renders are the
colourful part; the UI around them stays quiet.

| Principle | What it means in the UI |
|---|---|
| Material warmth | Warm off-white canvas (plaster), warm greys (stone), a deep green-teal primary (palm / oxidised copper), a clay accent (terracotta, used sparingly). No pure black, no cold blue-grey surfaces. |
| Clarity of progress | Every service shows *where it is* and *who acts next*. Status badges, the stepper and the timeline are the visual signature of the product. |
| Arabic first | Layouts are drawn in Arabic (RTL) first and mirrored to English, not the other way round. Arabic text gets more line height and never letter-spacing. |
| Quiet geometry | Soft 8–12 px corners, 1 px hairlines, low shadows. A subtle 8-point "khatam" star outline may be used as a decorative motif on empty states and the splash only, never as a pattern behind text. |
| Respectful tone | Plain, polite copy in both languages; formal Arabic (فصحى مبسطة), no slang; second person (أنت / you). |

The direction is original: it does not copy the identity of any existing platform. The final logo and product name are
out of scope for this task **[ASSUMPTION: the client supplies or approves the logo later; the app icon source in
`assets/` will use a placeholder monogram]**.

---

## 2. Token architecture

Three layers. Developers use **semantic** and **component** tokens only; primitives exist to build them.

| Layer | Example | Used by |
|---|---|---|
| Primitive | `teal.700 = #1F5F5B` | Only inside the token files |
| Semantic | `color.action.primary = {teal.700}` | All components, all screens |
| Component | `button.primary.bg = {color.action.primary}` | One component |

### 2.1 Naming and mapping

One name, three spellings:

| Token (design / `tokens.json`) | CSS variable (web) | Tailwind (web) | Flutter |
|---|---|---|---|
| `color.bg.canvas` | `--color-bg-canvas` | `bg-canvas` | `context.tokens.bgCanvas` (`AppTokens` `ThemeExtension`) |
| `color.text.primary` | `--color-text-primary` | `text-primary` | `AppTokens.textPrimary` / `ColorScheme.onSurface` |
| `color.action.primary` | `--color-action-primary` | `bg-action-primary` | `ColorScheme.primary` |
| `space.4` | `--space-4` | `p-4`, `ms-4`, `gap-4` (Tailwind default 4 px scale) | `AppSpace.s4` (`16.0`) |
| `radius.md` | `--radius-md` | `rounded-md` | `AppRadius.md` (`BorderRadius.circular(8)`) |
| `font.body.md` | `--font-body-md-*` | `text-body-md` | `TextTheme.bodyLarge` (see §4.4) |
| `status.in_progress.fg` | `--status-in-progress-fg` | `text-status-in-progress` | `AppStatusColors.inProgress.fg` (`ThemeExtension`) |

Rules:
- Dots become dashes in CSS; dashes and underscores become camelCase in Dart.
- Tailwind `theme.extend.colors` points to the CSS variables (`canvas: 'var(--color-bg-canvas)'`), so a theme switch
  only changes variables.
- Flutter: Material 3 `ThemeData` built from a `ColorScheme` (mapping in §3.5) **plus** two `ThemeExtension`s:
  `AppTokens` (colours that have no `ColorScheme` slot, spacing, radius, elevation) and `AppStatusColors`
  (the 15 status badges).

---

## 3. Colour

All contrast ratios below are computed with the WCAG 2.1 relative-luminance formula. Targets: **4.5:1** normal text,
**3:1** large text (≥ 24 px regular or ≥ 18.66 px bold) and non-text UI (borders of inputs, icons that carry meaning,
focus rings).

### 3.1 Primitives

| Ramp | 50 | 100 | 300 | 500 | 700 | 800 | 900 |
|---|---|---|---|---|---|---|---|
| **teal** (primary) | `#EEF6F5` | `#E2F0EE` | `#9CCFC8` | `#3E8A83` | `#1F5F5B` | `#184C49` | `#123A38` |
| **clay** (accent) | `#FDF3EE` | `#FBEADF` | `#E9A985` | `#C8693E` | `#B4532A` | `#8A3A12` | `#5E270C` |
| **stone** (neutral) | `#FAF8F5` | `#F3F0EB` | `#D9D3CA` | `#8C857C` | `#5C564E` | `#3A3631` | `#1C1A17` |
| **green** (success) | `#F1F9F3` | `#E3F3E8` | `#9FD3B0` | `#2F8A50` | `#1E6B3A` | `#17542D` | `#0F3A1F` |
| **amber** (warning) | `#FEF8EC` | `#FCF1DC` | `#F2C46D` | `#B7791F` | `#7A4A05` | `#5F3A04` | `#422802` |
| **red** (danger) | `#FDF1F0` | `#FBE7E5` | `#F0A39C` | `#C8392E` | `#A3231B` | `#821B15` | `#5C130F` |
| **blue** (info) | `#F2F7FC` | `#E6EFF9` | `#9DBDE3` | `#3A72B8` | `#1D4E89` | `#173E6D` | `#102B4C` |
| **violet** (client action) | `#F7F3FC` | `#EFE8F8` | `#C4B0E3` | `#7A57B0` | `#5B3A8C` | `#482E6F` | `#33204F` |
| **slate** (paused) | `#F4F6F8` | `#E8ECF1` | `#A9B4C2` | `#64748B` | `#3F4A5A` | `#323B48` | `#222832` |

Extra: `white #FFFFFF`, `stone.200 #E4DFD7` (hairline), `stone.600 #78716A` (tertiary text).

### 3.2 Semantic colours, light theme (release 1)

| Token | Value | Use | Contrast (checked) |
|---|---|---|---|
| `color.bg.canvas` | `#FAF8F5` stone.50 | Page background | — |
| `color.bg.surface` | `#FFFFFF` | Cards, dialogs, inputs, tables | — |
| `color.bg.subtle` | `#F3F0EB` stone.100 | Table header, zebra rows, read-only fields | — |
| `color.bg.selected` | `#E2F0EE` teal.100 | Selected row / tab / chip | — |
| `color.text.primary` | `#1C1A17` | Body and headings | 17.4 on white · 16.4 on canvas ✅ |
| `color.text.secondary` | `#5C564E` | Supporting text, labels in tables | 7.25 on white · 6.84 on canvas ✅ |
| `color.text.tertiary` | `#78716A` | Placeholder, hints, timestamps | 4.81 on white · 4.54 on canvas ✅ (do not use on `bg.subtle`) |
| `color.text.on-action` | `#FFFFFF` | Text on primary / danger / accent fills | see below |
| `color.text.link` | `#1F5F5B` teal.700 | Links (always underlined in body text) | 7.38 on white ✅ |
| `color.action.primary` | `#1F5F5B` teal.700 | Primary buttons, active tab, selected step | white text 7.38 ✅ |
| `color.action.primary-hover` | `#184C49` teal.800 | Hover | white text 9.7 ✅ |
| `color.action.primary-pressed` | `#123A38` teal.900 | Pressed | white text 12.4 ✅ |
| `color.action.accent` | `#B4532A` clay.700 | Rare highlights: "next step" marker, onboarding CTA | white text 4.99 ✅ |
| `color.action.danger` | `#A3231B` red.700 | Destructive buttons | white text 7.46 ✅ |
| `color.border.default` | `#E4DFD7` | Card and divider hairlines (decorative) | not required |
| `color.border.strong` | `#8C857C` stone.500 | Input, checkbox, radio borders | 3.64 on white ✅ (≥ 3:1) |
| `color.border.focus` | `#1F5F5B` | Focus ring (2 px, 2 px offset) | 7.38 on white · 6.96 on canvas ✅ |
| `color.feedback.success` | `#1E6B3A` | Success text / icon | 6.52 on white ✅ |
| `color.feedback.warning` | `#7A4A05` | Warning text / icon | 7.47 on white ✅ |
| `color.feedback.error` | `#A3231B` | Field errors, error icon | 7.46 on white ✅ |
| `color.feedback.info` | `#1D4E89` | Info text / icon | 8.4 on white ✅ |
| `color.rating.star` | `#B7791F` amber.500 | Filled star (icon, non-text) | 3.64 on white ✅ |
| `color.rating.star-empty` | `#8C857C` | Empty star outline | 3.64 on white ✅ |
| `color.overlay.scrim` | `rgba(28,26,23,0.48)` | Behind dialogs and sheets | — |

Rule: **colour is never the only signal.** Every status, error and success state also has an icon and text.

### 3.3 Status tones

Badges use a dark foreground on a light tint (both checked as a pair).

| Tone | fg | bg | Ratio |
|---|---|---|---|
| `neutral` | `#4A453F` | `#EFECE7` | 8.0 ✅ |
| `info` | `#1D4E89` | `#E6EFF9` | 7.2 ✅ |
| `warning` | `#7A4A05` | `#FCF1DC` | 6.7 ✅ |
| `client` (violet: client must act) | `#5B3A8C` | `#EFE8F8` | 7.2 ✅ |
| `progress` (teal) | `#1F5F5B` | `#E2F0EE` | 6.3 ✅ |
| `revision` (clay) | `#8A3A12` | `#FBEADF` | 6.7 ✅ |
| `paused` (slate) | `#3F4A5A` | `#E8ECF1` | 7.6 ✅ |
| `success` | `#1E6B3A` | `#E3F3E8` | 5.7 ✅ |
| `danger` | `#A3231B` | `#FBE7E5` | 6.3 ✅ |

### 3.4 Dark theme (tokens defined, not in release 1 scope) [ASSUMPTION]

The SRS does not ask for dark mode. The tokens exist so it can be switched on later without renaming anything.
Release 1 ships **light only**; the Flutter app follows light even when the OS is dark **[ASSUMPTION]**.

| Token | Dark value | Check |
|---|---|---|
| `color.bg.canvas` | `#151412` | — |
| `color.bg.surface` | `#1F1D1A` | — |
| `color.bg.subtle` | `#2A2723` | — |
| `color.text.primary` | `#F2EFEA` | 16.0 on canvas ✅ |
| `color.text.secondary` | `#B8B1A7` | 8.7 on canvas ✅ |
| `color.action.primary` | `#6FC2B8` | text on it `#0E2B28` 7.2 ✅ |
| `color.border.strong` | `#7A736A` | ≥ 3:1 on surface ✅ |
| Status tones | fg = ramp 300, bg = ramp 900 at 60 % | to re-check when dark mode is scheduled |

### 3.5 Flutter `ColorScheme` mapping (light)

| `ColorScheme` slot | Token |
|---|---|
| `primary` / `onPrimary` | `color.action.primary` / `#FFFFFF` |
| `primaryContainer` / `onPrimaryContainer` | `teal.100` / `teal.900` |
| `secondary` / `onSecondary` | `color.action.accent` / `#FFFFFF` |
| `surface` / `onSurface` | `#FFFFFF` / `color.text.primary` |
| `surfaceContainerLowest` … `Highest` | `#FFFFFF`, `stone.50`, `stone.100`, `#EFECE7`, `stone.200` |
| `onSurfaceVariant` | `color.text.secondary` |
| `outline` / `outlineVariant` | `color.border.strong` / `color.border.default` |
| `error` / `onError` | `color.action.danger` / `#FFFFFF` |
| `errorContainer` / `onErrorContainer` | `red.100` / `red.800` |
| `scrim` | `color.overlay.scrim` |
| `Scaffold.backgroundColor` | `color.bg.canvas` |

---

## 4. Typography

### 4.1 Fonts (free, open licence)

| Role | Family | Licence | Why |
|---|---|---|---|
| Arabic UI text (primary) | **IBM Plex Sans Arabic** (400, 500, 600, 700) | SIL OFL 1.1 | Modern, highly legible at small sizes, clear numerals, designed to sit with Plex Latin; good for dense admin tables. |
| Latin UI text | **IBM Plex Sans** (400, 500, 600, 700) | SIL OFL 1.1 | Same skeleton and weights, so mixed AR/EN lines look like one family. |
| Fallback (both scripts) | Noto Sans Arabic → Noto Sans → system-ui | SIL OFL 1.1 | Covers missing glyphs. |
| Numbers in tables | Plex `font-feature-settings: "tnum"` (tabular figures) | — | Aligned columns of amounts, dates, IDs. |

Web: self-host WOFF2 files (no Google Fonts CDN, per CSP and data-residency rules), `font-display: swap`, subset
Arabic + Latin + digits + `ر.س`.
CSS stack: `--font-sans: "IBM Plex Sans Arabic", "IBM Plex Sans", "Noto Sans Arabic", "Noto Sans", system-ui, sans-serif;`
In `lang="en"` the order flips so Latin uses Plex Sans first:
`"IBM Plex Sans", "IBM Plex Sans Arabic", …`.
Flutter: bundle the fonts as assets (`fontFamily: 'IBMPlexSansArabic'`, `fontFamilyFallback: ['IBMPlexSans',
'NotoSansArabic']`), choose the first family by locale.

### 4.2 Type scale

Arabic glyphs sit lower and have taller ascenders/descenders, so **Arabic uses a larger line height** than English at the
same size. Sizes are identical in both languages (layouts do not jump when switching).

| Token | Size (px / sp) | Weight | Line height AR | Line height EN | Use |
|---|---|---|---|---|---|
| `font.display` | 32 | 700 | 48 (1.5) | 40 (1.25) | Dashboard hero numbers, splash |
| `font.heading.xl` | 28 | 700 | 42 | 36 | Page title (web) |
| `font.heading.lg` | 24 | 600 | 36 | 32 | Page title (mobile), section title (web) |
| `font.heading.md` | 20 | 600 | 32 | 28 | Card / dialog title |
| `font.heading.sm` | 18 | 600 | 28 | 26 | Sub-section, list group header |
| `font.body.lg` | 16 | 400 | 28 (1.75) | 24 (1.5) | Default body text, inputs (web + mobile) |
| `font.body.md` | 14 | 400 | 24 | 20 | Table cells, secondary text, chat meta |
| `font.label.lg` | 16 | 500 | 24 | 24 | Buttons (md/lg), tabs |
| `font.label.md` | 14 | 500 | 20 | 20 | Field labels, small buttons, badges |
| `font.caption` | 12 | 400 | 18 | 16 | Timestamps, helper text. **Minimum size anywhere.** |

### 4.3 Typography rules
- **No letter-spacing on Arabic** (it breaks letter joining). `letter-spacing` tokens are 0 for AR; EN may use +0.2 px
  on `label.md` only.
- **No italic** for Arabic (no true italic exists); use weight 600 for emphasis in both languages.
- **No `text-transform: uppercase`** anywhere: English labels are sentence case in the strings.
- Kashida (ـ) is never used for justification; text is aligned to the start, never justified.
- Arabic body line length: 45–80 characters; max text column width 720 px on web.
- Truncate with ellipsis at the **end** of the line (logical end), and show the full text in a tooltip on web.

### 4.4 Flutter `TextTheme` mapping

| Token | `TextTheme` slot |
|---|---|
| `font.display` | `displaySmall` |
| `font.heading.xl` / `lg` / `md` / `sm` | `headlineMedium` / `headlineSmall` / `titleLarge` / `titleMedium` |
| `font.body.lg` / `md` | `bodyLarge` / `bodyMedium` |
| `font.label.lg` / `md` | `labelLarge` / `labelMedium` |
| `font.caption` | `bodySmall` |

Line heights are applied as `height` = line height ÷ size, chosen per locale when the theme is built
(`buildTheme(Locale)`).

---

## 5. Spacing, radius, elevation, layout

### 5.1 Spacing (4-point grid)

| Token | px | Typical use |
|---|---|---|
| `space.0` | 0 | — |
| `space.1` | 4 | Icon-to-text gap in badges |
| `space.2` | 8 | Icon-to-label in buttons, chip gap |
| `space.3` | 12 | Input inner padding (vertical), list item gap |
| `space.4` | 16 | Card padding (mobile), input inner padding (inline), mobile screen margin |
| `space.5` | 20 | Form field vertical gap |
| `space.6` | 24 | Card padding (web), section gap (mobile) |
| `space.8` | 32 | Section gap (web), web content gutter |
| `space.10` | 40 | Page top padding (web) |
| `space.12` | 48 | Large empty-state spacing |
| `space.16` | 64 | Page sections on wide screens |

Tailwind: these equal the default scale (`1 = 4px`), so `p-4`, `gap-6`, `ms-2` work unchanged.
Flutter: `AppSpace.s1 … s16` doubles; use only with `EdgeInsetsDirectional` / `SizedBox`.

### 5.2 Radius

| Token | px | Use |
|---|---|---|
| `radius.sm` | 4 | Badges, checkboxes, table cell highlights |
| `radius.md` | 8 | Buttons, inputs, chips, toasts |
| `radius.lg` | 12 | Cards, dropdown menus, file tiles |
| `radius.xl` | 16 | Dialogs, bottom sheets (top corners only), chat bubbles |
| `radius.full` | 9999 | Avatars, pills, switches, notification dots |

### 5.3 Elevation (light, warm-tinted shadows)

| Token | CSS `box-shadow` | Flutter | Use |
|---|---|---|---|
| `elevation.0` | none + 1 px `border.default` | `elevation: 0` + border | Cards in lists (default) |
| `elevation.1` | `0 1px 2px rgba(28,26,23,.06), 0 1px 3px rgba(28,26,23,.08)` | 1 | Hovered card, sticky table header |
| `elevation.2` | `0 4px 8px rgba(28,26,23,.08), 0 2px 4px rgba(28,26,23,.06)` | 3 | Dropdowns, popovers, toasts |
| `elevation.3` | `0 12px 24px rgba(28,26,23,.12), 0 4px 8px rgba(28,26,23,.08)` | 6 | Dialogs, bottom sheets |

Shadows have **no horizontal offset**, so they do not need mirroring.

### 5.4 Breakpoints and grid

| Token | Min width | Layout (web) |
|---|---|---|
| `bp.sm` | 640 | Phone landscape: single column, bottom actions |
| `bp.md` | 768 | Tablet: 8-column grid, side nav collapses to icons |
| `bp.lg` | 1024 | Desktop: side nav 264 px + content, 12-column grid, gutter 24 |
| `bp.xl` | 1280 | Admin tables show all columns |
| `bp.2xl` | 1440 | Design reference width; content max-width 1200 (forms 720) |

Flutter (client app): `compact < 600` (design reference 390×844, margins 16), `medium 600–839` (tablet portrait,
margins 24, max content 600), `expanded ≥ 840` (two-pane project page) **[ASSUMPTION: tablets get the same app]**.

### 5.5 Sizes

| Token | Value | Note |
|---|---|---|
| `size.touch.min` | 48 (mobile) / 44 (web pointer: coarse) | All tappable targets |
| `size.control.sm / md / lg` | 32 / 40 / 48 | Web control heights; mobile uses `lg` (48) by default |
| `size.icon.sm / md / lg` | 16 / 20 / 24 | `md` in buttons and inputs, `lg` in navigation |
| `size.avatar.sm / md / lg` | 24 / 32 / 48 | Chat, lists, profile |
| `motion.fast / base / slow` | 120 / 200 / 320 ms | `ease-out` enter, `ease-in` exit. Disabled when the user asks for reduced motion |

---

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

## 8. Accessibility

### 8.1 Web: WCAG 2.1 AA (NFR-11, main flows)
| Area | Rule |
|---|---|
| Contrast | Tokens in §3 meet 4.5:1 for text and 3:1 for UI parts. New colour pairs must be checked before use; `text.tertiary` is not allowed on `bg.subtle` or tinted backgrounds. |
| Colour alone (1.4.1) | Status = colour + icon + text; errors = colour + icon + message; links in text underlined. |
| Keyboard (2.1.1, 2.4.3) | Every action reachable by Tab in reading order (which follows `dir`); no keyboard traps except modal focus trap; skip link "Skip to content / انتقل إلى المحتوى". |
| Focus visible (2.4.7) | 2 px `border.focus` ring + 2 px offset on all focusables (`:focus-visible`); never `outline: none` without a replacement. |
| Language (3.1.1, 3.1.2) | `lang` and `dir` on `<html>`; `lang="en"` / `lang="ar"` on fragments in the other language (e.g. the language switch). |
| Labels (1.3.1, 3.3.2, 4.1.2) | Every input has a visible `<label>`; icon buttons have `aria-label` in the UI language; required = `aria-required`. |
| Errors (3.3.1, 3.3.3) | Inline message tied by `aria-describedby`; on submit, an error summary at the top with links to fields, and focus moves to it. |
| Status messages (4.1.3) | Toasts, upload / scan progress, autosave, new chat messages use `aria-live` (polite; assertive for errors only). |
| Resize and reflow (1.4.4, 1.4.10) | Works at 200 % zoom and 320 px width without horizontal scroll (tables become cards). |
| Text spacing (1.4.12) | No fixed-height text containers; layouts survive line-height 1.5× and extra word spacing (Arabic already uses 1.75). |
| Target size | 44×44 px for pointer: coarse; 24×24 minimum with spacing on desktop (beyond AA, recommended). |
| Motion | Respect `prefers-reduced-motion`: no shimmer, no slide animations; no auto-moving content. |
| Time limits (2.2.1) | Session expiry warns 2 min before with "Stay signed in / البقاء متصلًا" **[ASSUMPTION]**; OTP countdown is visible. |
| Tables | `<th scope>`, `aria-sort`, caption (visually hidden) per table. |
| Charts (admin dashboard) | Every chart has the numbers as a table or labels; no colour-only legends. |

### 8.2 Flutter (client app)
- **Text scaling**: support the OS font size up to **200 %** without clipping: no fixed heights on text containers,
  `TextScaler` respected (never `textScaler: TextScaler.noScaling`), long labels wrap; above 130 % the bottom bar hides
  labels' second line rather than truncating meaning; test at 100 / 130 / 200 % in AR and EN.
- **Screen readers** (TalkBack / VoiceOver): every icon button has `tooltip` or `Semantics(label:)`; status badges
  read "Status: In progress / الحالة: قيد التنفيذ"; images of references have a label ("Reference image 2 of 5 /
  صورة مرجعية 2 من 5"); decorative illustrations are `excludeSemantics`.
- **Reading order** follows `Directionality`; group card content with `MergeSemantics`; dialogs and sheets announce
  their title.
- **Touch targets** ≥ 48×48 dp (`MaterialTapTargetSize.padded`).
- **Live updates** (upload scan, sent message, errors): `SemanticsService.announce(text, textDirection)`.
- Respect **reduce motion / disable animations** (`MediaQuery.disableAnimations`) and **bold text** settings.
- Contrast: the same tokens as web, so the same ratios apply.

---

## 9. Component mapping: design → web (React) → Flutter

Web column assumes React + Tailwind with headless accessible primitives (**Radix UI** or **React Aria**, the
frontend team chooses; both support RTL) **[ASSUMPTION]**. Component names are the same on both platforms.

| Component (shared name) | Web (React + Tailwind) | Flutter widget |
|---|---|---|
| `AppButton` (primary / secondary / tertiary / danger / accent, sm/md/lg, loading) | `<Button variant size loading>` on `<button>` | `AppButton` wrapping `FilledButton` / `OutlinedButton` / `TextButton` with `ButtonStyle` from tokens |
| `AppIconButton` | `<IconButton aria-label>` | `IconButton(tooltip:)` |
| `AppTextField` (text, textarea, number, email, password) | `<TextField>` = `<label>` + `<input>`/`<textarea>` + helper / error | `TextFormField` with `InputDecorationTheme` |
| `PhoneField` (+966) | `<PhoneField>` (`dir="ltr"`, fixed prefix, E.164 normaliser) | `PhoneField` (`TextFormField`, `prefixText: '+966 '`, `TextDirection.ltr`) |
| `OtpField` | `<OtpField length={6}>` (`autocomplete="one-time-code"`) | `OtpField` (row of `TextField`s or `pinput`-style widget) **[ASSUMPTION]** |
| `AppSelect` | Radix Select / React Aria `ComboBox` | `DropdownMenu` (≤ 6) or `showModalBottomSheet` list with search |
| `MultiSelect` / `ChipGroup` | `<MultiSelect>` (combobox + chips) / `<ToggleGroup>` | `FilterChip` in `Wrap` / bottom-sheet checklist |
| `FileUpload` + `FileTile` | `<FileDropzone>` + `<FileTile state>` (uploading / scanning / ready / rejected / failed / delivered) | `FileUploadField` (`file_picker` + `image_picker`) + `FileTile` |
| `WizardStepper` | `<Stepper steps current>` (nav + `aria-current="step"`) | `WizardHeader` (custom; not Material `Stepper`, which does not fit the mobile layout) + `LinearProgressIndicator` |
| `ProjectCard` / `ServiceCard` / `OfferCard` | `<Card>` variants (`<article>` + link) | `Card` + `InkWell` (custom widgets) |
| `DataTable` (admin) | TanStack Table + `<table>` markup, responsive card list < md | — (admin is web only) |
| `AppTabs` | Radix Tabs / React Aria Tabs | `TabBar` + `TabBarView` |
| `StatusTimeline` | `<Timeline>` (`<ol>`) | `StatusTimeline` (custom, `ListView` of events) |
| `ChatThread` / `ChatBubble` / `ChatComposer` | `<ChatThread>` virtualised list, `<ChatBubble>` | `ListView.builder(reverse: true)` + `ChatBubble` + `ChatComposer` |
| `StatusBadge` (service / project) | `<StatusBadge kind="service" code="IN_PROGRESS">` | `StatusBadge.service(ServiceStatus.inProgress)` using `AppStatusColors` |
| `Toast` | Sonner-style toaster or Radix Toast (`role="status"/"alert"`) | `ScaffoldMessenger.showSnackBar` with `AppSnackBar` |
| `AppDialog` / `ReasonDialog` / `ConfirmDialog` | Radix Dialog / AlertDialog + `<ReasonForm>` | `showDialog` (`AlertDialog`) / `showModalBottomSheet(isScrollControlled: true)` + `ReasonForm` |
| `EmptyState` / `ErrorState` / `Skeleton` | `<EmptyState>`, `<ErrorState>`, `<Skeleton>` | `EmptyState`, `ErrorState`, `Skeleton` (custom shimmer, off with `disableAnimations`) |
| `Banner` (offline / 409 / info) | `<Banner tone>` | `MaterialBanner` |
| `NotificationList` / `NotificationItem` | `<NotificationPanel>` (popover) + `/notifications` page | `NotificationsScreen` + `NotificationTile` (`ListTile`, `Dismissible`) |
| `RatingInput` / `RatingDisplay` | `<RatingInput>` (radio group) / `<RatingDisplay>` | `RatingInput` (row of `IconButton`s in `Semantics`) / `RatingDisplay` |
| `AppNav` | `<SideNav>` + `<TopBar>` + `<Breadcrumbs>` | `NavigationBar` (bottom) + `AppBar` |
| `Checkbox` / `Radio` / `Switch` | Radix / native inputs | `Checkbox` / `Radio` / `Switch` (themed) |
| `Avatar`, `Tag`, `Divider`, `Tooltip`, `ProgressBar` | `<Avatar>`, `<Tag>`, `<hr>`, Radix Tooltip, `<progress>` | `CircleAvatar`, `Chip`, `Divider`, `Tooltip`, `LinearProgressIndicator` |
| `AppIcon` (mirror rule) | `<Icon name flip="rtl">` (lucide-react) | `AppIcon(LucideIcons.x, mirrorInRtl: true)` |
| Theme | `theme.css` variables + `tailwind.config` extend | `AppTheme.light(locale)` → `ThemeData` + `AppTokens` + `AppStatusColors` |

---

## 10. Next steps and open points
1. Write `theme.css` and `app_theme.dart` from `tokens.json` (handoff, next design task).
2. Client review: Arabic status labels, digits (Latin recommended), Hijri default (off), brand colours.
3. Export the icon subset (Lucide names above) and empty-state illustrations to `assets/`.
4. Re-check status tones and all pairs if dark mode is scheduled.
