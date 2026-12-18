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


## Contents

This document is split into parts. Read only the part you need, and edit the part, not this page.

| Part | Lines | Covers |
|---|---|---|
| [01-1-brand-direction.md](design-system/01-1-brand-direction.md) | 285 | 1. Brand direction; 2. Token architecture; 3. Colour; 4. Typography; 5. Spacing, radius, elevation, layout (2.1 Naming and mapping, 3.1 Primitives, 3.2 Semantic colours, light theme (release 1), 3.3 Status tones, 3.4 Dark theme (tokens defined, not in release 1 scope) [ASSUMPTION], 3.5 Flutter `ColorScheme` mapping (light) …) |
| [02-6-rtl-ltr-rules.md](design-system/02-6-rtl-ltr-rules.md) | 111 | 6. RTL / LTR rules (6.1 Layout mirroring, 6.2 Icons, 6.3 Numbers and digits, 6.4 Mixed-direction text (bidi), 6.5 Forms, 6.6 Dates and time …) |
| [03-7-components.md](design-system/03-7-components.md) | 274 | 7. Components (7.1 Buttons, 7.2 Text inputs (text, textarea, number, phone, e-mail, password, OTP), 7.3 Select and multi-select, 7.4 File upload with scan state (NFR-05), 7.5 Stepper (project wizard, 7 steps), 7.6 Cards …) |
| [04-8-accessibility.md](design-system/04-8-accessibility.md) | 78 | 8. Accessibility; 9. Component mapping: design → web (React) → Flutter; 10. Next steps and open points (8.1 Web: WCAG 2.1 AA (NFR-11, main flows), 8.2 Flutter (client app)) |
