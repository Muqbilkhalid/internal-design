# Phase 1 (first release) — scope draft for client agreement

Version 0.2 · 2026-12-17 · PM / Product Owner
Source: `docs/analysis/client-brief.md` (story + session 3 answers). Items marked **[PROPOSAL]** are PM
recommendations the client has not confirmed yet. The System Analyst turns this into the SRS (v0.2).

## 1. Goal
A client creates a project in Saudi Arabia and requests one or more design and implementation services. A platform
admin assigns each service to a freelancer, and the work is tracked through design and then implementation to completion.

## 2. Users and roles
| User | What they do | App |
|---|---|---|
| Client | Creates projects, requests services, chats, reviews and accepts work, rates freelancers. Is only a client. | Web + mobile (Flutter) |
| Freelancer | Added by the admin. Has one or more work roles: **Designer**, **Implementer**. Accepts or declines assignments, does the work, delivers. Cannot be a client. | Web |
| Platform admin | Platform team (several). Manages freelancers, the service catalog, and assignments; follows every project. | Web |

## 3. In scope
- Sign-up / sign-in: email + password, mobile + OTP (SMS), Google, Apple.
- Admin creates freelancer accounts and sets their work roles and services.
- Client project with all Chapter 2 fields: property type and location, dimensions and spaces, requirements, design
  styles, budget (SAR), expected completion date, reference images and documents, required services.
- Several services per project, each tracked separately.
- Service catalog managed by admin (add, edit, stop).
- Admin assigns; freelancer accepts or declines.
- Design → implementation hand-over: when the design is accepted, the implementation is assigned (to the same
  freelancer if they also hold the Implementer role).
- Status tracking with full history of every status change and assignment (who, when, from, to).
- Deliverables as uploaded files and links; revisions.
- Chat between client, freelancer and admin, per project.
- Notifications (in-app, email, mobile push for clients).
- Rating and review of the freelancer after completion.
- Arabic and English with right-to-left layout; KSA; currency SAR.

## 4. Out of scope (later phases)
Organizations and workspaces, freelancer self-registration, marketplace and portfolios, products and purchasing,
quotations, contracts, payments and financial records, other stakeholder roles (consultant, supplier, manufacturer,
logistics, maintenance), warranty and maintenance, mobile app for freelancers and admins.

## 5. Initial service catalog — [PROPOSAL] (admin can add, edit or stop any of these)
| Code | Service | Type | Needs a design first? |
|---|---|---|---|
| D-01 | Interior design (concept + layouts + 3D) | Design | — |
| D-02 | Space planning / layout only | Design | — |
| D-03 | 3D visualization / renders | Design | — |
| D-04 | Interior consultation (site visit / advice) | Design | — |
| D-05 | Furniture and décor selection (styling) | Design | — |
| D-06 | Kitchen design | Design | — |
| D-07 | Lighting design | Design | — |
| D-08 | Landscape / outdoor design | Design | — |
| I-01 | Full fit-out (turnkey implementation) | Implementation | Yes |
| I-02 | Gypsum and ceiling works | Implementation | Optional |
| I-03 | Painting and wall finishes | Implementation | Optional |
| I-04 | Flooring | Implementation | Optional |
| I-05 | Joinery and carpentry (built-in units, doors) | Implementation | Optional |
| I-06 | Kitchen supply and installation | Implementation | Yes |
| I-07 | Furniture installation and setup | Implementation | Optional |
| I-08 | Lighting and electrical finishing | Implementation | Optional |

## 6. Recommended workflow per service — [PROPOSAL]
```mermaid
stateDiagram-v2
    direction LR
    [*] --> SUBMITTED : Client submits project
    SUBMITTED --> PENDING_ACCEPTANCE : Admin assigns freelancer
    PENDING_ACCEPTANCE --> SUBMITTED : Freelancer declines (reason)
    PENDING_ACCEPTANCE --> IN_PROGRESS : Freelancer accepts
    IN_PROGRESS --> AWAITING_CLIENT : Freelancer needs info
    AWAITING_CLIENT --> IN_PROGRESS : Client replies
    IN_PROGRESS --> DELIVERED : Freelancer delivers (files/links)
    DELIVERED --> REVISION : Client asks for changes
    REVISION --> DELIVERED : Freelancer re-delivers
    DELIVERED --> COMPLETED : Client accepts
    COMPLETED --> [*]
    SUBMITTED --> CANCELLED : Client/Admin
    IN_PROGRESS --> ON_HOLD : Admin
    ON_HOLD --> IN_PROGRESS : Admin
```
- **Confirmed by client (session 4):**
  - A client can request design only, implementation only, or both, in one project.
  - The client must accept the final design before any linked implementation can start.
  - **Auto hand-over:** when the design is completed and the designer also holds the Implementer role, the
    implementation is offered to the same freelancer automatically. The freelancer accepts first, then the client
    accepts. If either declines, it goes back to the admin, who chooses the implementer.
  - The 16 services and the 3-revision limit are agreed.
  - Mobile number + OTP (Saudi SMS provider) and Apple sign-in are agreed, including their costs.
- The same flow is used for design services and implementation services.
- For implementation, "Delivered" means the site hand-over; the client accepts it on site / in the app.
- An implementation service that needs a design waits in **WAITING_FOR_DESIGN** until the linked design service is
  **Completed**, then goes back to the admin for assignment.
- Revisions: up to **3 rounds** per delivery; the admin can allow more.
- Admin can reassign or cancel at any non-final step (with a reason). Everything is written to history.
- Rating is asked when a service is completed.
