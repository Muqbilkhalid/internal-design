# Context diagram: Interior Design & Fit-out Platform (Phase 1)

Version 1.0 · 2026-12-18 · System Analyst

## Change log
| Version | Date | Change |
|---|---|---|
| 1.0 | 2026-12-18 | Matches SRS v1.0. File storage is a Saudi cloud region (OQ-6), maps is optional and the client chooses the provider (OQ-9): ASSUMPTION labels removed. Information requests go through the service page (not chat). Ratings flow to admins only. The client sees the freelancer's name only after acceptance. Affects: backend, design. |
| 0.2 | 2026-12-17 | Rewritten for the new product. Actors are now Client / Freelancer / Platform admin. Company SSO removed. Added Google and Apple sign-in, Saudi SMS (OTP) and maps. Push is now in Phase 1 (client app). Affects: backend integrations, DevOps. |

```mermaid
flowchart LR
    CLI(["Client<br/>(web + Flutter mobile)"])
    FRL(["Freelancer<br/>Designer / Implementer<br/>(web)"])
    ADM(["Platform admin<br/>(web)"])

    SYS[["Interior Design & Fit-out Platform<br/>Phase 1<br/>(ASP.NET Core Web API + PostgreSQL,<br/>React web app, Flutter client app)"]]

    GOO[/"Google sign-in"/]
    APL[/"Sign in with Apple"/]
    SMS[/"Saudi SMS provider (OTP)"/]
    MAIL[/"Email service"/]
    PUSH[/"Push service (FCM / APNs)"/]
    STORE[/"File storage, Saudi cloud region"/]
    MAPS[/"Maps (optional location pin)"/]

    CLI -- "sign-up / sign-in, project + Chapter 2 fields,<br/>services, own design files, replies to information requests,<br/>accept / revision, hand-over approval,<br/>chat, ratings, cancel (before work starts)" --> SYS
    SYS -- "project and service status, history,<br/>freelancer name only after acceptance,<br/>deliverables, chat, notifications" --> CLI

    FRL -- "accept / decline offers, questions (service page),<br/>deliverables (files, links), chat" --> SYS
    SYS -- "offers, project details and files (no client contact),<br/>revision requests, chat, notifications" --> FRL

    ADM -- "freelancers (roles, services), catalog, lookups,<br/>assign / reassign, hold / resume / cancel,<br/>extra revision rounds, retention settings, chat" --> SYS
    SYS -- "assignment queue, workload, ratings (admins only),<br/>dashboards, history, notifications" --> ADM

    SYS <-- "OAuth / ID token" --> GOO
    SYS <-- "OAuth / ID token" --> APL
    SYS -- "OTP text" --> SMS
    SMS -- "delivery status" --> SYS
    SYS -- "notification and account emails" --> MAIL
    SYS -- "push messages (client app)" --> PUSH
    SYS <-- "store / read files (signed links)" --> STORE
    SYS <-- "map tiles / geocoding" --> MAPS
```

## Explanation
- The whole product (web app, Flutter client app, Web API, database) is **one box**. The apps are channels to the same
  API, which enforces every rule and transition.
- **People:** Client (web + mobile), Freelancer (web only, Designer and/or Implementer), Platform admin (web, several).
- **External systems:** Google and Apple sign-in, a Saudi SMS provider for OTP, an email service and push (FCM / APNs)
  are confirmed. File storage is in a Saudi cloud region (OQ-6, provider pending: SRS §12 Q-1). The map pin is optional.
  The client chooses the SMS, email and maps vendors (OQ-9, SRS §12 Q-3).
- **Not sent outside:** push carries ids only, with no personal data (FR-57). Freelancers never receive client contact
  details (DA-03). The freelancer receives no rating information (DA-06).
- **Not in Phase 1:** payment gateway, marketplace, organizations, e-invoicing / accounting.

**Covers:** FR-01..FR-11, FR-22, FR-42..FR-44, FR-53..FR-60, FR-63; DA-03, DA-05, DA-06; NFR-01, NFR-02, NFR-05, NFR-09, NFR-14, NFR-16.
