<!-- Part 5 of 5 of srs-v1.0.md (analysis/srs-v1.0.md). Contents: ../srs-v1.0.md -->
## 9. Audit and history

| ID | Requirement |
|---|---|
| AUD-01 | Every service status change from T-01 on is recorded: service, from status, to status, **who** (user + role used, or "System"), **when** (UTC), reason, and transition id. The DRAFT state writes no row (the first row has an empty from-status). |
| AUD-02 | Every assignment event is recorded: service, **from** freelancer (empty on the first one), **to** freelancer, **who**, **when**, type (admin assignment, hand-over offer, reassignment), and the response (accepted / declined + reason, by freelancer or client, with time). |
| AUD-03 | Automatic actions (T-06, T-07, reminders) are recorded with actor "System" and the event that triggered them (e.g. "design S01 completed"). |
| AUD-04 | History is **append-only**. Nobody, admins included, can edit or delete it. It is removed only by the retention purge, after the period set in `retention_policies` (NFR-22), by a dedicated database role. |
| AUD-05 | History is shown as a timeline on the service page, newest first. Admins see everything. A freelancer sees their own assignment events and the status changes made while they were assigned. The client sees status changes and the current freelancer **once the freelancer has accepted** (DA-05), but **not** other freelancers' offers, declines or decline reasons. |
| AUD-06 | Changes to the catalog, lookups, freelancer work roles / enabled services, retention policies and account status are logged (who, when, old value, new value). |
| AUD-07 | Revision-limit overrides (extra rounds), hidden chat messages and hidden review comments are logged with who, when and reason. |
| AUD-08 | Security events are logged: sign-in success / failure, OTP requests, password resets, account deletion. |

---

## 10. Data and extensibility constraints (high level, for the ERD)

The detailed model is `docs/database/erd.md` (v1.1). This diagram shows only the business shape.

```mermaid
classDiagram
    class User { id; name; email; mobile; language; status }
    class RoleGrant { role: Client|Freelancer|Admin|(later roles) }
    class FreelancerProfile { cities; bio }
    class WorkRole { Designer|Implementer }
    class Organization { (later phase) }
    class Membership { (later phase) }
    class Project { ref; propertyType; location; area; spaces; requirements; styles; budgetFrom/To SAR; expectedDate; status; closedAt }
    class ProjectService { ref; status; revisionsUsed; revisionsAllowed; resumeStatus; awaitingReturnStatus }
    class CatalogService { code; nameAr/En; type; needsDesign; active }
    class Assignment { type; from; to; by; at; response; reason }
    class StatusHistory { from; to; by; role; at; reason; transitionId }
    class InfoRequest { question; answer; attachments; status }
    class Deliverable { round; file|link; title }
    class ChatMessage { text; attachments; at }
    class Rating { stars; comment; hidden }
    class RetentionPolicy { key; period; confirmed }
    User "1" --> "1..*" RoleGrant
    User "1" --> "0..1" FreelancerProfile
    FreelancerProfile "1" --> "1..2" WorkRole
    FreelancerProfile "*" --> "*" CatalogService : enabled for
    User "1" --> "*" Membership
    Organization "1" --> "*" Membership
    User "1" --> "*" Project : client owns
    Project "1" --> "1..*" ProjectService
    ProjectService "*" --> "1" CatalogService
    ProjectService "0..*" --> "0..1" ProjectService : implementation linked to design
    ProjectService "1" --> "*" Assignment
    ProjectService "1" --> "*" StatusHistory
    ProjectService "1" --> "*" InfoRequest
    ProjectService "1" --> "*" Deliverable
    Project "1" --> "*" ChatMessage
    ProjectService "1" --> "0..1" Rating
```

- `RoleGrant` lets one user hold several roles later. In Phase 1, BR-01 limits a client to the Client role only.
- `Organization` and `Membership` are placeholders that Phase 1 does not use (NFR-15).
- Only `StatusHistory` and `Assignment` (and the audit tables) are append-only (AUD-04).
- `InfoRequest` is the question / reply pair of FR-41. It is not a chat message.
- `RetentionPolicy` is configuration (NFR-22).

---

## 11. Glossary
| Term | Meaning |
|---|---|
| Project | A client's property job (one property) with the Chapter 2 fields. Contains one or more services. Statuses DRAFT, ACTIVE, COMPLETED, CANCELLED |
| Project service (service) | One catalog service requested in a project. It is the unit that is assigned, tracked and rated |
| Catalog service | An entry in the admin-managed list of services (D-xx design, I-xx implementation) |
| Freelancer | An independent professional added by an admin, with work role(s) Designer and/or Implementer |
| Work role | The type of work a freelancer may do: Designer (design services), Implementer (implementation services) |
| Offer | A pending assignment that waits for the freelancer to accept or decline (PENDING_ACCEPTANCE). The client does not see who was offered |
| Hand-over offer | An automatic offer of a linked implementation service to the designer who completed the design |
| Double acceptance | For a hand-over offer: the freelancer accepts, then the client approves |
| Linked design | The design service in the same project that an implementation service waits for |
| Delivery / round | One submission of deliverables for client review. For implementation, the site hand-over |
| Revision round | One client request for changes after a delivery (max 3 per service in total unless the admin grants more) |
| Deliverable | A file or link delivered by the freelancer |
| Information request | A question from the freelancer to the client, and the client's reply, both on the service page (not in the chat) |
| Return status | `resume_status` (after ON_HOLD) and `awaiting_return_status` (after AWAITING_CLIENT): where the service goes back to |
| Retention policy | A configured period after which data is purged or anonymized |
| OTP | One-time password sent by SMS for mobile sign-in |
| RTL | Right-to-left layout (Arabic) |
| SAR | Saudi riyal |
| PDPL | Saudi Personal Data Protection Law |

---

## 12. Pending client decisions

> **2026-12-18: the client accepted every recommended answer in §12.1–§12.3.** They are now confirmed
> requirements; set `retention_policies.confirmed = true` at build time.

None of these blocks the start of development: each has a **recommended answer that the design already follows**, and
each can be changed later by configuration or a small change. The client confirms them; the owner column says who
asks. Answers are recorded in `open-questions.md`.

### 12.1 Data and hosting
| # | Decision | Recommended answer | Needed by |
|---|---|---|---|
| P-8 | Confirm the retention values in `retention_policies` (NFR-22): 5 years after closure, security events 24 months, OTP 30 days, drafts 12 months + 30-day notice | Accept the proposed values; have PDPL counsel review them. Changing a value is a data update | Go-live |
| P-17 | Must ratings survive the 5-year project purge? | **No: purge them with the project** (ratings are admin-only and not public, so they have no value after the project data is gone). Revisit if the platform later publishes freelancer ratings | Before the purge job is built |
| Q-1 | Which Saudi cloud provider and region? | Google Cloud `me-central2` (Dammam) or another KSA region offering managed PostgreSQL, S3-compatible storage and Kubernetes. Ask for two quotes | Before the staging environment |
| Q-2 | Is it acceptable under PDPL that Google / Apple sign-in, push (FCM / APNs) and possibly email pass through providers outside KSA, with no personal data in push and minimal data in email? | Accept, with data minimisation. Prefer an email provider with a KSA / Middle East presence | Before build of notifications |
| Q-3 | Which Saudi SMS provider and email provider (the client chooses, OQ-9)? | Shortlist two SMS providers with registered sender names, and one transactional email provider with good Arabic deliverability. Staging accounts are needed at the start of the build | Start of build |
| Q-4 | Should the chat mask phone numbers and emails typed in messages? (not asked in the brief; for information) | Not in Phase 1. Admins can hide messages. Revisit if abuse is seen | Not blocking |

### 12.2 UX decisions
| # | Decision | Recommended answer |
|---|---|---|
| Q-UX-1 | Remove N-20 "Rating received → freelancer"? | **Yes. Applied in this version.** |
| Q-UX-2 | May the client see the offered freelancer's name before acceptance? | **No. Applied (DA-05, BR-28).** The name appears at hand-over approval and from IN_PROGRESS |
| Q-UX-3 | What does the client see on the hand-over approval card? | Name, short bio, "Designed your project", **no rating** (applied in FR-50) |
| Q-UX-4 | Deep-link shape `app://projects/{id}/services/{sid}` plus universal links that mirror the web routes, ids only in push payloads? | Yes. The mobile developer confirms in the first sprint |
| Q-UX-5 | Admin global search over references and client / freelancer names? | Yes (applied in FR-67). Needs one search endpoint |

### 12.3 Design-system assumptions
| # | Decision | Recommended answer |
|---|---|---|
| Q-DS-1 | Western digits (0–9) in Arabic too? | Yes (applied in FR-70) |
| Q-DS-2 | Arabic as the default language? | Yes, with a language choice at first launch on mobile (FR-11) |
| Q-DS-3 | Hijri calendar? | Off in Phase 1. Gregorian only (FR-70) |
| Q-DS-4 | Arabic labels in wireframes are the team's draft | The client reviews one table of labels before build. Strings live in i18n files, so changes are free (OQ-11) |
| Q-DS-5 | Light theme only in release 1? | Yes. Dark theme later (NFR-10) |
| Q-DS-6 | Reasons are 10–1,000 characters? | Yes, one shared rule, also enforced on the server (BR-14) |
| Q-DS-7 | Timelines newest first? | Yes. The chat keeps the oldest at the top (FR-66, AUD-05) |
| Q-DS-8 | Radix UI or React Aria for web components? | Radix UI (tech-stack decision). Internal choice, no client impact |

---

## 13. Related documents
- [`open-questions.md`](../open-questions.md): OQ-1..OQ-11 and the client answers (all closed)
- [`models/context-diagram.md`](../models/context-diagram.md) · [`models/use-cases.md`](../models/use-cases.md) · [`models/service-state.md`](../models/service-state.md) · [`models/activity-project-lifecycle.md`](../models/activity-project-lifecycle.md): models to be aligned with v1.0 (task m1/t2): DRAFT status, `awaiting_return_status`, information requests on the service page, hidden offered freelancer, no N-20
- [`../database/erd.md`](../../database/erd.md) (v1.1) · [`../architecture/architecture.md`](../../architecture/architecture.md) · [`../design/handoff.md`](../../design/handoff.md)
- [`../plan/phase-1-scope-draft.md`](../../plan/phase-1-scope-draft.md)
