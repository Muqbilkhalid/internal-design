# Build-phase plan (proposal)

Version 1.0 · 2026-12-17 · Tech Lead / Architect. **Proposal for the PM**: the PM turns it into phases for the client's
approval. Durations are rough, in calendar weeks, assuming the current agent team working in parallel (backend, web,
mobile, QA, DevOps, DBA, designer) and client answers within 2 working days. They are not a commitment.

## 1. Principles
- Build **vertical slices** in the order of the core flow, so each phase ends with something the client can try on
  staging.
- Backend first in each slice against the contract in `architecture.md` §11; web and mobile follow on the generated
  clients; QA tests each slice; DevOps keeps staging current.
- The workflow engine and authorization come early: everything else depends on them.
- No production deploy or store upload before an approved release phase (done by the client).

## 2. Proposed phases

| Phase | Name | Content | Depends on | Rough duration |
|---|---|---|---|---|
| **B0** | Foundation | Repos (no CI/CD: client decision 2026-12-18, see note below), dev + staging in the KSA region (after Q-1), DB roles and first migration (full schema from ERD), seed data, auth skeleton (email + password, JWT/refresh), role policies + `IAccessPolicy`, OpenAPI + generated clients, web and Flutter shells with AR/EN + RTL, design-system components, logging/health | Phase 1 approved; Q-1 (cloud) | 3 weeks |
| **B1** | Accounts & catalog | All sign-in methods (OTP, Google, Apple, admin 2FA), invitations, profiles, account deletion, data export; admin: freelancers, admins, clients, catalog, lookups; audit log | B0; Q-3 (SMS/email providers) | 3 weeks |
| **B2** | Projects & workflow core | Project wizard (web + mobile), references and file uploads with scanning, services and design links, submit (T-01/T-02), workflow engine with the full transition table and history, admin queue, assign / accept / decline / reassign / hold / resume / cancel, project status derivation, timelines | B1 | 4 weeks |
| **B3** | Delivery & hand-over | Ask/reply, deliverables and rounds, deliver / review / revision limit / extra rounds, design → implementation hand-over with double acceptance (incl. batch approval), ratings (admin-only view) | B2 | 3 weeks |
| **B4** | Chat, notifications & dashboards | Project chat (SignalR), in-app + email + push notifications for N-01..N-22, reminders and digest jobs, preferences, dashboards for all roles, search and filters | B2 (chat), B3 (events) | 3 weeks |
| **B5** | Hardening & UAT | Performance test (k6, NFR-06/07), security test (OWASP ASVS L2, pen-test by a third party recommended), accessibility audit, backup/restore drill, full regression on web (4 browsers) + Android + iOS, client UAT on staging, production environment ready | B4 | 3 weeks |
| **R1** | Release 1 | Production deploy and store submissions **by the client**, hypercare 2 weeks | B5 + client go-live approval | 1 week + 2 weeks hypercare |

**Total:** about **19 weeks** of build (B0–B5) + release, i.e. roughly **4.5–5 months** to go-live. B3 and B4 can overlap
by about 1 week (chat does not depend on deliverables), which brings it to ~18 weeks.

> **CI/CD postponed (client decision, 2026-12-18):** no CI/CD pipelines before go-live. Builds, tests and deployments
> to dev/staging/production are done manually with documented scripts. CI/CD is set up **after the production
> release**, as its own phase. Release gates that said "CI green" now mean "build and all tests pass when run".

## 3. Milestones inside each phase (template)
For every build phase the PM creates milestones per owner, which the Tech Lead splits into tasks:
1. Backend: endpoints + migrations + unit/integration/authorization tests for the slice.
2. DBA: review migrations and indexes for the slice (B0, B2, B5 mainly).
3. Web: screens for the slice (all roles concerned), AR + EN.
4. Mobile: client screens for the slice (from B1).
5. QA: test cases and execution for the slice on web + Android + iOS; regression of earlier slices.
6. DevOps: environment, pipelines, monitoring for the slice.
7. Tech Lead: code review report (`docs/architecture/reviews/<date>-<topic>.md`).

## 4. Release gates
| Gate | Criteria |
|---|---|
| End of each phase | All milestone tasks done, build + all tests pass (run locally / by script until CI/CD exists), slice demo on staging, no open critical/high bugs in the slice |
| Before UAT (end B4) | All FRs implemented, notification matrix verified, AR/EN complete |
| Go-live (end B5) | Performance and security tests passed, restore drill done, UAT sign-off by the client, store listings ready, privacy policy and terms (AR/EN) approved by the client |

## 5. What the client must provide, and when
| Item | Needed by |
|---|---|
| Q-1 cloud provider + account | Start of B0 |
| Q-2 PDPL decision on external providers | Start of B1 |
| Q-3 SMS provider (with registered sender name) and email provider accounts | Start of B1 |
| Apple Developer + Google Play accounts, Firebase project (client owns, OQ-9) | Start of B1 |
| Approved Arabic content: catalog names, lookups, statuses, notification texts, terms, privacy policy (OQ-11) | End of B3 |
| Domain names and DNS access | Start of B0 |
