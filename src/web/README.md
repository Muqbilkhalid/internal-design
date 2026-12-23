# Web app (React 19 + TypeScript + Vite + React Router)

Scaffolded in p2 M3 by the frontend web developer. One app, route groups `/auth`, `/client`, `/freelancer`,
`/admin` (docs/design/flows.md §2). npm with a committed `package-lock.json`. Required npm scripts (used by
`scripts/build.ps1` / `test.ps1`): `build`, `lint`, `typecheck`, `test` (Vitest, `--run`).

Environment: copy `.env.example` to `.env.local` (ignored). Never commit `.env*` files except `.env.example`.
`VITE_API_BASE_URL` = base URL of the Web API, no trailing slash. No secrets in the frontend.

## Scripts

| Script | What it does |
|---|---|
| `npm run dev` | Vite dev server |
| `npm run build` | `tsc` + production build into `dist/` |
| `npm run lint` | ESLint (also bans physical `ml/mr/pl/pr/left/right/text-left/right` classes) |
| `npm run typecheck` | `tsc --noEmit` (strict) |
| `npm test` | Vitest + Testing Library (`--run`) |

## API client

- `npm run api:gen` generates `src/api/generated/schema.d.ts` from the committed `openapi.json` (openapi-typescript).
  `npm run api:fetch` refreshes `openapi.json` from a running Development API (`API_URL`, default http://localhost:5189).
- `src/api/client.ts`: openapi-fetch client, bearer header, one refresh + retry on 401, `ApiError` (Problem Details).
- Dev: leave `VITE_API_BASE_URL` empty; Vite proxies `/api` to http://localhost:5189 (`API_PROXY_TARGET` overrides), so no CORS.
- Tokens are kept in memory only (a reload signs the user out).

## Structure (coding-standards §3.1)

- `src/app/`: routes (`/auth`, `/client`, `/freelancer`, `/admin`) and layouts.
- `src/features/auth/`: in-memory auth context, `RoleGuard` (UX only), sign-in page (placeholder).
- `src/shared/ui/`: Button, Input, Field, Label, Alert, Spinner, Card, LanguageSwitch. `src/shared/lib/i18n.ts`: i18next.
- `src/styles/theme.css`: Tailwind 4 `@theme` mapped by hand from `docs/design/tokens.json` (light only): keep in sync.
- `src/locales/{ar,en}/common.json`: Arabic default; choice saved in `localStorage` key `masar.lang`; `<html lang dir>`
  follows it; numbers use `ar-SA-u-nu-latn` / `en-SA`.
