# Data flow diagrams: level 0 and level 1

Version 1.0 · 2026-12-18 · System Analyst (new file, matches SRS v1.0 and ERD v1.1)

## Change log
| Version | Date | Change |
|---|---|---|
| 1.0 | 2026-12-18 | New. Level 0 (context) and level 1 (9 processes, 9 data stores, external entities). |

## Legend
| Shape | Meaning |
|---|---|
| Rounded box `([ ])` | External entity (person or outside system) |
| Rectangle `[ ]` | Process (numbered P1.., what the system does) |
| Cylinder `[( )]` | Data store (D1.., table group of ERD v1.1) |
| Arrow with text | Data flow, labelled with the data |

## Level 0 (the system as one process)

```mermaid
flowchart LR
    CLI([Client])
    FRL([Freelancer])
    ADM([Platform admin])
    IDP([Google / Apple])
    SMS([SMS provider])
    MAIL([Email service])
    PUSH([Push FCM / APNs])
    STORE([File storage, KSA])
    MAPS([Maps, optional pin])
    P0[["0 Interior Design & Fit-out Platform"]]

    CLI -->|credentials, project, services, replies, review decisions, approvals, ratings, chat| P0
    P0 -->|project / service status, freelancer name after acceptance, deliverables, notifications| CLI
    FRL -->|accept / decline, questions, deliverables, chat| P0
    P0 -->|offers, project details, revision requests, notifications| FRL
    ADM -->|freelancers, catalog, assignments, hold / cancel, extra rounds| P0
    P0 -->|queue, dashboards, ratings, history| ADM
    IDP -->|verified identity| P0
    P0 -->|OTP text| SMS
    P0 -->|emails| MAIL
    P0 -->|push, ids only| PUSH
    P0 <-->|files, signed links| STORE
    MAPS -->|geocode / tiles| P0
```

The level 0 flows are the same as the context diagram ([`context-diagram.md`](context-diagram.md)). Ratings go only to admins.
**Covers:** FR-01..FR-71 as a whole; NFR-01, NFR-14.

## Level 1

```mermaid
flowchart TB
    CLI([Client])
    FRL([Freelancer])
    ADM([Platform admin])
    EXT([Google / Apple / SMS / Email / Push / Storage])

    P1[P1 Identity and access]
    P2[P2 Users, catalog and lookups]
    P3[P3 Projects and services]
    P4[P4 Assignment and hand-over]
    P5[P5 Work, information requests and delivery]
    P6[P6 Chat]
    P7[P7 Ratings]
    P8[P8 Notifications and reminders]
    P9[P9 History, audit and retention]

    D1[(D1 Identity: users, roles, tokens, consents)]
    D2[(D2 Catalog, lookups, freelancer profiles)]
    D3[(D3 Projects, services, references)]
    D4[(D4 Assignments and status history)]
    D5[(D5 Info requests, delivery rounds, deliverables, files)]
    D6[(D6 Conversations and messages)]
    D7[(D7 Ratings)]
    D8[(D8 Outbox, notifications, preferences)]
    D9[(D9 Audit log, security events, retention policies)]

    CLI -->|sign-up / sign-in| P1
    FRL -->|sign-in| P1
    ADM -->|sign-in + 2nd factor| P1
    EXT <-->|identity, OTP, mail| P1
    P1 <--> D1
    P1 -->|security events| D9

    ADM -->|freelancers, roles, services, catalog, lookups| P2
    P2 <--> D2
    P2 -->|new accounts| D1
    P2 -->|changes| D9

    CLI -->|project fields, services, links, own design files, add / cancel service| P3
    D2 -->|active catalog, lookups| P3
    P3 <--> D3
    P3 -->|files| D5
    P3 -->|T-01, T-02, T-19| D4
    CLI -->|view project (freelancer shown only after acceptance)| P3

    ADM -->|assign, reassign, cancel, unlink| P4
    FRL -->|accept / decline offer| P4
    CLI -->|approve / decline implementer| P4
    D2 -->|eligibility| P4
    D3 -->|service status, link| P4
    P4 -->|status + assignment records| D4
    P4 -->|current freelancer, status| D3

    FRL -->|question, deliverables| P5
    CLI -->|reply, accept / request revision| P5
    ADM -->|hold / resume, extra rounds| P5
    P5 <--> D5
    P5 -->|status, rounds used| D3
    P5 -->|status records| D4
    P5 -->|completed design triggers release| P4

    CLI -->|messages| P6
    FRL -->|messages| P6
    ADM -->|messages, hide| P6
    P6 <--> D6

    CLI -->|stars + comment| P7
    P7 --> D7
    D7 -->|ratings, admins only| ADM

    D4 -->|events| P8
    D6 -->|new message| P8
    P8 --> D8
    D8 -->|email, SMS, push| EXT
    D8 -->|in-app list| CLI
    D8 -->|in-app list| FRL
    D8 -->|in-app list| ADM

    D4 -->|history| P9
    D9 -->|retention periods| P9
    P9 -->|purge, anonymize| D3
    P9 -->|timeline| ADM
```

## Explanation
- **P3 → client view:** the client sees the offered freelancer only after acceptance (DA-05); P3 and P4 enforce this when
  they build the client view.
- **P5 → P4:** when the client accepts a design (T-16), P5 hands the completed design to P4. P4 runs the auto hand-over
  (T-06 / T-07), the freelancer's first acceptance (T-08) and the client's second acceptance (T-09).
- **Information requests** (D5) are separate from the chat (D6) (FR-41).
- **Ratings** (D7) flow only to admins (DA-06). The freelancer has no flow from D7.
- **P9** reads `retention_policies` for every purge period (NFR-22) and writes no business data except purge and anonymization.
- All status changes go through the backend processes and write D4 (append-only, AUD-04).

**Covers:** FR-01..FR-71 by process: P1 FR-01..FR-11; P2 FR-12..FR-21; P3 FR-22..FR-34; P4 FR-35..FR-40, FR-48..FR-52;
P5 FR-41..FR-47; P6 FR-53..FR-56; P7 FR-61..FR-64; P8 FR-57..FR-60; P9 AUD-01..AUD-08, NFR-21, NFR-22.
