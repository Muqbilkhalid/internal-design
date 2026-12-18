<!-- Part 4 of 4 of design-system.md (design/design-system.md). Contents: ../design-system.md -->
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
