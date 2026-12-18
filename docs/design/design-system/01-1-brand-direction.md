<!-- Part 1 of 4 of design-system.md (design/design-system.md). Contents: ../design-system.md -->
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

