<!-- Part 4 of 5 of srs-v1.0.md (analysis/srs-v1.0.md). Contents: ../srs-v1.0.md -->
## 6. Service catalog

### 6.1 Initial services (agreed in session 4. Admins can add, edit or stop any of them)
| Code | Service (EN) | Type | Needs a design first? | Work role |
|---|---|---|---|---|
| D-01 | Interior design (concept + layouts + 3D) | Design | n/a | Designer |
| D-02 | Space planning / layout only | Design | n/a | Designer |
| D-03 | 3D visualization / renders | Design | n/a | Designer |
| D-04 | Interior consultation (site visit / advice) | Design | n/a | Designer |
| D-05 | Furniture and décor selection (styling) | Design | n/a | Designer |
| D-06 | Kitchen design | Design | n/a | Designer |
| D-07 | Lighting design | Design | n/a | Designer |
| D-08 | Landscape / outdoor design | Design | n/a | Designer |
| I-01 | Full fit-out (turnkey implementation) | Implementation | **Yes** | Implementer |
| I-02 | Gypsum and ceiling works | Implementation | Optional | Implementer |
| I-03 | Painting and wall finishes | Implementation | Optional | Implementer |
| I-04 | Flooring | Implementation | Optional | Implementer |
| I-05 | Joinery and carpentry (built-in units, doors) | Implementation | Optional | Implementer |
| I-06 | Kitchen supply and installation | Implementation | **Yes** | Implementer |
| I-07 | Furniture installation and setup | Implementation | Optional | Implementer |
| I-08 | Lighting and electrical finishing | Implementation | Optional | Implementer |

Arabic names: the team drafts them and the client approves them before build (OQ-11). They are data, so a wording
change needs no release.

### 6.2 Catalog item fields
Code (unique, cannot be changed), name AR/EN, description AR/EN, type, needs-a-design (implementation only), active
flag, display order, created / updated by and at (AUD-06).

### 6.3 Initial lookups (managed by admins, FR-21)
- **Property types:** apartment, villa, duplex, floor / roof annex, office, retail shop, restaurant / café, clinic, hotel / hospitality, other.
- **Design styles:** modern, contemporary, classic, neo-classic, minimalist, industrial, Scandinavian, Arabic / Islamic, Najdi, Hejazi, bohemian, other.
- **Space types:** living room, majlis (men / women), dining, bedroom, master bedroom, kitchen, bathroom, entrance, office room, maid / driver room, outdoor / garden, other.
- **Cities:** Saudi cities list (Riyadh, Jeddah, Makkah, Madinah, Dammam, Khobar, …).

---

## 7. Notification events

Channels: **IA** = in-app · **EM** = email · **PU** = push (client mobile app only).

| ID | Event | Recipients → channels |
|---|---|---|
| N-01 | Project submitted | Admins → IA, EM |
| N-02 | Service offered to a freelancer (T-03, T-21) | Freelancer → IA, EM. The client is **not** notified (DA-05) |
| N-03 | Freelancer accepted (T-04) | Client → IA, EM, PU (this message may show the name) · Admins → IA |
| N-04 | Freelancer declined (T-05) | Admins → IA, EM. Never the client |
| N-05 | Hand-over offer created (T-06) | Freelancer → IA, EM · Admins → IA |
| N-06 | Freelancer accepted hand-over, so client approval is needed (T-08) | Client → IA, EM, PU |
| N-07 | Client approved / declined the implementer (T-09, T-10) | Freelancer → IA, EM · Admins → IA (EM on decline) |
| N-08 | Design completed, implementation waiting for assignment (T-07) | Admins → IA, EM |
| N-09 | Information requested on the service page (T-11) | Client → IA, EM, PU |
| N-10 | Client replied on the service page (T-12) | Freelancer → IA, EM |
| N-11 | Delivered / re-delivered (T-13, T-15) | Client → IA, EM, PU |
| N-12 | Revision requested (T-14) | Freelancer → IA, EM · Admins → IA |
| N-13 | Revision limit reached | Client → IA · Admins → IA |
| N-14 | Extra revision rounds granted | Client → IA, PU · Freelancer → IA, EM |
| N-15 | Service completed (T-16), with a request to rate | Client → IA, EM, PU · Freelancer → IA, EM · Admins → IA |
| N-16 | Put on hold / resumed (T-17, T-18) | Client → IA, EM, PU · Freelancer → IA, EM |
| N-17 | Service cancelled (T-19, T-20) | Client, freelancer (if any) → IA, EM (+PU client) · Admins → IA |
| N-18 | Reassigned (T-21) | Previous freelancer → IA, EM · Client → IA, PU (text says the freelancer changed, without the new name until acceptance) |
| N-19 | New chat message | Other participants → IA, PU (client). Email digest if unread after 30 min |
| N-20 | **Removed in v1.0.** "Rating received → freelancer" contradicted OQ-5 (ratings are admin-only). The id is not reused. Admins see new ratings on their dashboard and the freelancer detail, not as a notification | n/a |
| N-21 | Reminders: offer pending > 48 h (freelancer, admins); client has not acted for 3 days on DELIVERED, AWAITING_CLIENT or PENDING_CLIENT_APPROVAL (client, admins) | Freelancer / client → IA, EM (+PU client) · Admins → IA |
| N-22 | Account events: freelancer / admin invitation, email verification, password reset, OTP (SMS) | The user → EM or SMS |

Channels and recipients are the defaults used in the design. Providers are chosen by the client (OQ-9).

---

## 8. Non-functional requirements

| ID | Category | Requirement |
|---|---|---|
| NFR-01 | Architecture | Web and mobile use one shared ASP.NET Core Web API with PostgreSQL. No business rule lives only in a client app. |
| NFR-02 | Security | Role-based **and** record-level authorization (ownership, assignment) is enforced on the server on every endpoint. |
| NFR-03 | Security | HTTPS only. Short-lived access tokens with refresh tokens. Passwords hashed with a modern algorithm. Account lockout and rate limits on sign-in. |
| NFR-04 | Security (OTP) | OTP: 4–6 digits, valid for 5 minutes, maximum 5 attempts, 60 s between resends, daily cap per number and per IP to limit SMS cost and abuse. |
| NFR-05 | Files | Uploads are checked for type and size and scanned for malware. Up to 100 MB per file. Allowed types: images (JPG, PNG, HEIC, WEBP), PDF, DWG, DXF, SKP, Office files, ZIP, MP4. Files are served only through short-lived signed links to users allowed to see them. Larger files are shared as links. |
| NFR-06 | Performance | 95% of list and detail API calls respond in under 2 s. Chat messages are delivered in under 3 s. |
| NFR-07 | Capacity | Sized for 5,000 clients, 200 freelancers and 1,000 projects per month in the first year (OQ-6). |
| NFR-08 | Availability | 99.5% monthly. Daily backups kept 30 days. Point-in-time recovery for the database. |
| NFR-09 | Platforms | Web: current Chrome, Edge, Safari and Firefox, responsive. Mobile (clients): Flutter for Android 8+ and iOS 15+. Web for all roles, mobile for clients only. |
| NFR-10 | Localization | Arabic (RTL) and English (LTR) across web, mobile, email and push. Dates stored in UTC and shown in Asia/Riyadh. Light theme only in release 1. |
| NFR-11 | Accessibility | The main flows on the web meet WCAG 2.1 AA. The mobile app supports the platform font scaling and screen readers. |
| NFR-12 | Configurability | Catalog and lookups are data, changed without a release. The statuses and transitions in §4 are defined in one table-driven place in the backend. |
| NFR-13 | Privacy | Complies with the Saudi Personal Data Protection Law (PDPL): consent at sign-up, privacy policy and terms (AR/EN), and the right to access and delete (FR-10). Direct contact details are not shared (DA-03). |
| NFR-14 | Data residency | Data and files are hosted in a **Saudi cloud region** (OQ-6). The provider is a pending client decision (Q-1). |
| NFR-15 | Extensibility | The data model separates **identity (user)** from **roles** (many-to-many) and has a place for **organizations** and **memberships** that Phase 1 does not use (§10). |
| NFR-16 | App store compliance | Sign in with Apple on iOS. In-app account deletion. Push permission requested in context. The client owns the Apple and Google developer accounts (OQ-9). |
| NFR-17 | Reliability | Notifications (email, push, SMS) are sent asynchronously with retries (outbox). A failed notification never blocks or rolls back a workflow transition. |
| NFR-18 | Concurrency | Transitions use optimistic concurrency, so two actors cannot move the same service at the same time. The loser gets a clear "status changed, refresh" error. |
| NFR-19 | Observability | Structured logs with a correlation ID, error tracking, and health checks. Security events are logged (AUD-08). |
| NFR-20 | API compatibility | The API is versioned so that older mobile app versions keep working until a forced-update date. |
| NFR-21 | Auditability | History records are append-only (§9). |
| NFR-22 | **Retention (configuration)** | **Retention periods are configuration, not code**: every period is a row in the `retention_policies` table, read by the purge jobs and the database protection triggers. No period is written in code or in a trigger. A change is a data update, with an audit entry. Proposed values (OQ-6 says 5 years): closed project and its tree incl. ratings, history, chat, deliverables and files **5 years** after closure; closed or inactive account 5 years; audit log 5 years; security events 24 months; never-submitted draft 12 months with a 30-day notice; OTP requests 30 days; notifications 12 months; outbox 30 / 90 days; tokens and devices as in ERD §2.13. The values are confirmed by the client and PDPL counsel before go-live (P-8). |
