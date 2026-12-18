# Open questions: Phase 1 (Interior Design & Fit-out Platform)

Version 0.2 · 2026-12-17 · System Analyst

## Change log
| Version | Date | Change |
|---|---|---|
| 0.2 | 2026-12-17 | Rewritten. v0.1's Q-1..Q-38 (internal tool) were answered by the client in sessions 2–4 (catalog, workflow, sign-in, roles, languages, platforms, ratings, payments) or are obsolete (company SSO, departments, managers, chargeback). Only questions still open for Phase 1 remain. |

Each question has a **suggested answer**, which is what SRS v0.2 currently assumes. If the client agrees, the
**[ASSUMPTION]** label is removed. References point to [`srs-v0.2.md`](srs-v0.2.md).

**Top 3 (affect the workflow or architecture):** OQ-1, OQ-2, OQ-6.

| # | Question | Suggested answer (current assumption) | SRS refs |
|---|---|---|---|
| OQ-1 | **Client does not respond.** If the client does not accept a delivery, approve a hand-over implementer or reply to a question, what happens? Can an admin accept or approve on the client's behalf (e.g. after an on-site hand-over)? | Reminders after 3 days. There is no auto-accept, and the admin cannot accept for the client. The admin can put the service on hold or cancel it. | BR-25, N-21, T-16 |
| OQ-2 | **Implementation-only projects.** For I-01 Full fit-out and I-06 Kitchen supply ("needs a design first = Yes"), if the client has no design service in the project, may they attach their own existing design instead? | Yes. The client attaches the design files, and the admin checks them when assigning. | FR-30, BR-08 |
| OQ-3 | **Revision counting.** Is the limit 3 revision rounds **per service** in total, or 3 per delivery? | 3 per service in total. The admin can add more. | BR-12, FR-45 |
| OQ-4 | **Contact privacy.** May freelancers see the client's mobile and email (and the client see the freelancer's), or must all contact go through the platform chat? | Hidden. All contact goes through the chat. The implementer sees the site address once they accept. | DA-03, NFR-13 |
| OQ-5 | **Ratings.** Scale and visibility? Does the freelancer rate the client too? | 1–5 stars plus a comment, visible to the freelancer and admins only. No client rating in Phase 1. | FR-61..FR-64 |
| OQ-6 | **Hosting, data residency and volumes.** Must data and files stay in KSA? Which cloud? How long is data kept? Expected numbers of clients, freelancers and projects per month? | Saudi cloud region, data kept 5 years. Year 1: 5,000 clients, 200 freelancers, 1,000 projects per month. | NFR-05, NFR-07, NFR-14, AUD-04 |
| OQ-7 | **Cancelled design with linked implementation.** If a design service is cancelled while implementation services wait for it, should they be cancelled too, or released to the admin? | The actor chooses: cancel them too, or (admin only) unlink them and send them to the admin queue. | BR-19, T-22 |
| OQ-8 | **Offer response time.** Must a freelancer answer an offer within a time limit, after which it is withdrawn automatically? | No auto-withdrawal. Reminder to the freelancer and admins after 48 h, and the admin reassigns manually. | FR-40, N-21 |
| OQ-9 | **Vendors.** Which Saudi SMS provider, email service and maps provider (if a map pin is wanted)? Who owns the Apple / Google developer accounts? | The client chooses the providers. A map pin is optional in Phase 1. The client owns the store and developer accounts. | Context diagram, FR-02, FR-22 |
| OQ-10 | **Client powers after work starts.** Can the client cancel a service once a freelancer has accepted it, or add services to an active project? | Cancel only before work starts (the admin can cancel at any time). Adding services is allowed while the project is ACTIVE. | T-19, FR-27 |
| OQ-11 | **Arabic content.** Who writes and approves the Arabic names of the 16 services, the lookups, the terms and the privacy policy? | The client provides or approves them. The team drafts the first version. | §6, NFR-13 |

## Client answers — session 5 (2026-12-17)
- **OQ-1..OQ-4, OQ-6..OQ-8:** the suggested answers are **accepted** as written above. Remove the [ASSUMPTION] labels.
- **OQ-5 (changed):** ratings are 1–5 stars plus a comment, visible to **admins only**. The freelancer does not see
  their ratings. No client rating in Phase 1.
- **OQ-9, OQ-10, OQ-11:** suggested answers **accepted** (session 6). **No open questions remain for Phase 1.**

## Closed since v0.1 (for reference)
Service catalog (16 services agreed) · lifecycle and transitions (scope draft §6 + session 4) · sign-in methods
(email, OTP, Google, Apple) · roles (Client / Freelancer / Admin) · several services per project · accept / decline ·
deliverables (files + links) · chat · notifications channels · ratings (yes) · payments (outside) · platforms (web for all, mobile for clients) ·
languages (AR + EN, RTL) · market (KSA, SAR) · revision limit (3, admin can extend) · client must accept the final
design · auto hand-over with double acceptance.
