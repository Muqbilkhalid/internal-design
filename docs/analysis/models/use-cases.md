# Use cases: Interior Design & Fit-out Platform (Phase 1)

Version 1.0 · 2026-12-18 · System Analyst

## Change log
| Version | Date | Change |
|---|---|---|
| 1.0 | 2026-12-18 | Matches SRS v1.0. Projects and added services start as DRAFT (T-01 / T-02 leave it). UC-09 / UC-10: question and reply are on the service page, not the chat. UC-08 / UC-15: the client does not see the offered freelancer until acceptance, and the approval card shows no rating. UC-18: ratings are visible to admins only (N-20 removed). Client cancel only before work starts. UC-12: nobody accepts for the client. UC-24 reminders. ASSUMPTION labels removed. Affects: design, backend, tests. |
| 0.2 | 2026-12-17 | Rewritten for the new product: actors Client / Freelancer / Admin / System. Added projects with several services, accept / decline, auto hand-over, double acceptance, chat and ratings. Removed request rejection, auto-accept and reports / export. Affects: design (screens), backend, tests. |

The actors and the flows are confirmed and follow SRS v1.0.

## Use case diagram

```mermaid
flowchart LR
    CLI([Client])
    FRL([Freelancer])
    ADM([Platform admin])
    SYSA([System])

    subgraph SYS["Interior Design & Fit-out Platform - Phase 1"]
        UC01(UC-01 Sign up)
        UC02(UC-02 Sign in)
        UC03(UC-03 Manage profile / delete account)
        UC04(UC-04 Create and submit project)
        UC05(UC-05 Choose services and link to design)
        UC06(UC-06 Edit project / add or cancel service)
        UC07(UC-07 Assign / reassign freelancer)
        UC08(UC-08 Respond to offer)
        UC09(UC-09 Ask client for information)
        UC10(UC-10 Reply to information request)
        UC11(UC-11 Deliver work)
        UC12(UC-12 Review delivery)
        UC13(UC-13 Grant extra revision rounds)
        UC14(UC-14 Release implementation after design)
        UC15(UC-15 Approve hand-over implementer)
        UC16(UC-16 Hold / resume / cancel service)
        UC17(UC-17 Chat on project)
        UC18(UC-18 Rate freelancer)
        UC19(UC-19 Manage freelancers)
        UC20(UC-20 Manage catalog and lookups)
        UC21(UC-21 Manage admins and clients)
        UC22(UC-22 Track projects and dashboards)
        UC23(UC-23 Receive notifications)
        UC24(UC-24 Send reminders)
        UC25(UC-25 Record history)
    end

    CLI --- UC01 & UC02 & UC03 & UC04 & UC06 & UC10 & UC12 & UC15 & UC17 & UC18 & UC22 & UC23
    FRL --- UC02 & UC03 & UC08 & UC09 & UC11 & UC17 & UC22 & UC23
    ADM --- UC02 & UC07 & UC13 & UC16 & UC17 & UC19 & UC20 & UC21 & UC22 & UC23
    SYSA --- UC14 & UC24

    UC04 -.->|include| UC05
    UC07 -.->|include| UC25
    UC08 -.->|include| UC25
    UC11 -.->|include| UC25
    UC12 -.->|include| UC25
    UC14 -.->|include| UC25
    UC15 -.->|include| UC25
    UC16 -.->|include| UC25
    UC13 -.->|extend| UC12
    UC18 -.->|extend| UC12
    UC15 -.->|extend| UC08
    UC12 -.->|"triggers on accept"| UC14
```

`include` = always part of the base use case. `extend` = optional or conditional continuation. UC-25 is included by
every use case that changes a status or an assignment. Only the main ones are drawn.

## Actors
| Actor | Description |
|---|---|
| Client | Signs up alone, creates projects, follows the work. Web + mobile |
| Freelancer | Added by an admin. Work roles Designer and/or Implementer. Web only |
| Platform admin | Platform team (several). Assigns work, manages freelancers and the catalog |
| System | Automatic actions: hand-over / release after design, reminders |

## Use case list
| ID | Name | Actors | Requirements |
|---|---|---|---|
| UC-01 | Sign up | Client | FR-01..FR-05, BR-01, BR-23 |
| UC-02 | Sign in | All | FR-01..FR-09 |
| UC-03 | Manage profile / delete account | Client, Freelancer | FR-10, FR-11 |
| UC-04 | Create and submit project | Client | FR-22..FR-25, T-01, T-02 |
| UC-05 | Choose services and link to design | (included) | FR-29..FR-34, BR-05, BR-08 |
| UC-06 | Edit project / add or cancel service | Client | FR-26, FR-27, T-19, BR-19 |
| UC-07 | Assign / reassign freelancer | Admin | FR-35..FR-39, T-03, T-21, BR-04 |
| UC-08 | Respond to offer (accept / decline) | Freelancer | FR-37, FR-50, T-04, T-05, T-08 |
| UC-09 | Ask client for information (service page) | Freelancer | FR-41, T-11 |
| UC-10 | Reply to information request (service page) | Client | FR-41, T-12 |
| UC-11 | Deliver work | Freelancer | FR-42, FR-43, T-13, T-15, BR-16 |
| UC-12 | Review delivery (accept / request revision) | Client | FR-44, FR-45, T-14, T-16, BR-12, BR-25 |
| UC-13 | Grant extra revision rounds | Admin | FR-46, AUD-07 |
| UC-14 | Release implementation after design | System | FR-48, FR-49, FR-52, T-06, T-07, BR-10 |
| UC-15 | Approve hand-over implementer | Client | FR-50, FR-51, T-09, T-10, BR-11 |
| UC-16 | Hold / resume / cancel service | Admin | T-17, T-18, T-20, T-22, BR-19 |
| UC-17 | Chat on project | All | FR-53..FR-56, DA-02, DA-03 |
| UC-18 | Rate freelancer | Client | FR-61..FR-64, BR-20 |
| UC-19 | Manage freelancers | Admin | FR-12, FR-13, FR-16, FR-17, BR-02, BR-03, BR-22 |
| UC-20 | Manage catalog and lookups | Admin | FR-18..FR-21, BR-07 |
| UC-21 | Manage admins and clients | Admin | FR-14, FR-15 |
| UC-22 | Track projects and dashboards | All | FR-28, FR-65..FR-68, AUD-05, DA-05, DA-06 |
| UC-23 | Receive notifications | All | FR-57..FR-60, §7 |
| UC-24 | Send reminders | System | FR-40, N-21, BR-25, BR-30 |
| UC-25 | Record history | (included) | AUD-01..AUD-04 |

---

## Use case descriptions (main use cases)

### UC-01 Sign up (Client)
- **Preconditions:** the person is not signed in.
- **Main flow:**
  1. The client chooses a method: email + password, mobile + OTP, Google or Apple.
  2. Email: the client enters name, email and password. The system sends a verification link or code.
     Mobile: the client enters a Saudi mobile number. The system sends an OTP by SMS and the client enters it.
     Google / Apple: the client signs in with the provider, and the system receives the verified identity.
  3. The system checks that the email or mobile is not used by a freelancer or admin account (BR-01).
  4. The client accepts the terms and privacy policy (NFR-13) and chooses a language.
  5. The system creates a Client account and signs the client in.
- **Alternative / error flows:** 3a. The identity belongs to a freelancer or admin: sign-up is refused with a neutral
  message. 3b. The identity already belongs to a client: the system offers sign-in or links the method (FR-04).
  2a. Wrong or expired OTP: retry within the limits in NFR-04, then block for a while.
- **Postconditions:** an active Client account exists. A security event is logged (AUD-08).

### UC-04 Create and submit project (Client)
- **Preconditions:** the client is signed in.
- **Main flow:**
  1. The client starts a new project and fills in the Chapter 2 fields (FR-22).
  2. The client uploads reference images and documents or adds links.
  3. The client chooses services (UC-05). For each implementation service, the client links it to a design service in
     the project, or attaches an existing design (needs-design = Yes), or leaves it unlinked (Optional).
  4. The client reviews and submits. The system validates the mandatory fields (FR-23) and BR-05 / BR-08.
  5. The system gives references (FR-25) and moves each service out of DRAFT: T-01 to SUBMITTED, or T-02 to WAITING_FOR_DESIGN.
  6. The system notifies the admins (N-01) and records history (UC-25).
- **Alternative flows:** 1a. Save as draft (project and services are DRAFT, visible only to the client) and come back later (FR-24). Unused drafts are purged after the configured period (NFR-22). 3a. For an implementation service with needs-design = Yes and no design service, the client attaches their own design files (OQ-2, FR-30). 4a. Validation error: show the field
  messages and keep the data.
- **Postconditions:** project ACTIVE. Each service is in SUBMITTED or WAITING_FOR_DESIGN.
- **Business rules:** BR-05, BR-07, BR-08, BR-21.

### UC-07 Assign / reassign freelancer (Admin)
- **Preconditions:** the service is SUBMITTED (assign), or in a non-final state after assignment (reassign).
- **Main flow:**
  1. The admin opens the queue (FR-35) and selects a service.
  2. The system lists the eligible freelancers (BR-04) with roles, services, cities, workload and rating (FR-38).
  3. The admin chooses a freelancer and confirms.
  4. The system moves the service to PENDING_ACCEPTANCE (T-03), writes an assignment record (AUD-02) and notifies the
     freelancer (N-02). The client is not told who was offered: the client sees "Waiting for confirmation" (DA-05).
- **Alternative flows:** 1a. **Reassign:** the admin chooses "Reassign" on an assigned service, gives a reason, and picks a
  new freelancer. Then T-21: the previous freelancer is notified and loses write access (BR-18), and the deliverables
  and revision counter are kept (BR-27). 2a. The project's city is outside the freelancer's coverage: show a warning,
  and the admin may continue.
- **Postconditions:** the service is offered to exactly one freelancer.

### UC-08 Respond to offer (Freelancer)
- **Preconditions:** the service is PENDING_ACCEPTANCE and offered to this freelancer.
- **Main flow:**
  1. The freelancer opens the offer and sees the project details, references and service note (no client email or mobile, DA-03).
  2. The freelancer accepts.
  3. Normal offer: the service goes to IN_PROGRESS (T-04), and the client and admins are notified (N-03).
- **Alternative flows:**
  - 3a. **Hand-over offer:** the service goes to PENDING_CLIENT_APPROVAL (T-08), and the client is asked to approve
    (UC-15, N-06).
  - 2a. **Decline:** the freelancer enters a reason. The service goes back to SUBMITTED (T-05), and the admins are
    notified (N-04).
  - 1a. No response in 48 h: reminder to the freelancer and admins (UC-24). The offer does not expire. The admin reassigns manually (OQ-8, BR-30).
- **Postconditions:** an assignment response is recorded (AUD-02).

### UC-11 Deliver work (Freelancer)
- **Preconditions:** the service is IN_PROGRESS or REVISION and assigned to this freelancer.
- **Main flow:**
  1. The freelancer uploads files and/or adds links for this round (FR-42).
  2. The freelancer adds a delivery note and submits the delivery.
  3. The system checks that there is at least one new deliverable (BR-16) and moves the service to DELIVERED (T-13 / T-15).
  4. The client is notified (N-11).
- **Alternative flows:** for implementation services, the delivery is the **site hand-over**, with photos and
  documents. 3a. No deliverable: the action is refused.
- **Postconditions:** the delivery round is frozen. Its deliverables can no longer be deleted (FR-47).

### UC-12 Review delivery (Client)
- **Preconditions:** the service is DELIVERED and belongs to the client's project.
- **Main flow:**
  1. The client opens the delivery and reviews the files and links.
  2. The client accepts. The service goes to COMPLETED (T-16).
  3. The system asks for a rating (UC-18, N-15).
  4. If the service is a design with linked implementation services waiting, the system runs UC-14.
- **Alternative flows:**
  - 2a. **Request revision:** the client enters change comments. If revision rounds are left, the service goes to
    REVISION (T-14) and the freelancer is notified (N-12).
  - 2b. **Limit reached:** the revision option is disabled with a message. The client can accept, or ask the admin in the
    chat. The admin may grant more rounds (UC-13, N-14).
  - 1a. The client does not act for 3 days: reminder (UC-24). There is no auto-accept (BR-25).
- **Postconditions:** the service is COMPLETED or REVISION. The history is recorded.

### UC-14 Release implementation after design (System)
- **Trigger:** a design service reaches COMPLETED.
- **Main flow (for each linked implementation service in WAITING_FOR_DESIGN):**
  1. The system checks whether the designer holds the Implementer role and is eligible for this service (BR-10).
  2. If yes: it creates a **hand-over offer** to the same freelancer and sets the service to PENDING_ACCEPTANCE (T-06).
     The freelancer and admins are notified (N-05).
  3. If no: it sets the service to SUBMITTED (T-07) and notifies the admins (N-08).
- **Postconditions:** no linked service is left in WAITING_FOR_DESIGN for this design. Actor "System" in the history (AUD-03).

### UC-15 Approve hand-over implementer (Client)
- **Preconditions:** the service is PENDING_CLIENT_APPROVAL (the freelancer has accepted the hand-over offer).
- **Main flow:**
  1. The client sees the proposed implementer: name, short bio and "Designed your project". **No rating** (DA-05, DA-06).
  2. The client approves. The service goes to IN_PROGRESS (T-09), and the freelancer and admins are notified (N-07).
- **Alternative flows:** 2a. **Decline:** the client gives a reason. The service goes to SUBMITTED (T-10), and the
  admins choose another implementer (UC-07). 1a. No response in 3 days: reminder (N-21). Nobody approves on the client's behalf (BR-25).
- **Business rules:** BR-11.

### UC-16 Hold / resume / cancel service (Admin)
- **Main flow (hold):** the admin selects "Put on hold" and enters a reason. The service goes to ON_HOLD (T-17), and
  the client and freelancer are notified (N-16). `resume_status` is stored. **Resume:** the service returns to `resume_status` (T-18); an AWAITING_CLIENT service keeps its `awaiting_return_status`.
- **Cancel:** the admin enters a reason. The service goes to CANCELLED (T-20), and the parties are notified (N-17). If it
  is a design with waiting linked implementation services, the admin also chooses to cancel them or unlink them
  (T-22, BR-19).
- **Postconditions:** the history is recorded. The project status is recalculated (BR-24).

### Other use cases (short)
- **UC-02 Sign in:** with any linked method. Admins use a second factor (FR-08). Deactivated users are refused.
- **UC-03 Manage profile / delete account:** edit name, language and notification settings. A client can delete their
  account (FR-10), unless they have a service in active work.
- **UC-06 Edit project / add or cancel service:** edit fields until the first service is IN_PROGRESS (FR-26). Add a
  service while the project is ACTIVE (FR-27). Cancel a service only before work starts (T-19, reason; OQ-10). If it is
  a design with waiting implementation services, the client chooses to cancel them too (BR-19).
- **UC-09 / UC-10 Ask / reply information:** the freelancer asks a question on the **service page** (T-11, one open
  question at a time). The client replies there with text and optional files (T-12), and the service returns to
  `awaiting_return_status` (IN_PROGRESS or REVISION). Not a chat message (FR-41).
- **UC-13 Grant extra revision rounds:** the admin sets the extra rounds and a reason. No state change. Logged (AUD-07).
- **UC-17 Chat:** one chat per project. Text plus attachments. Unread counters. The admin can hide abusive messages.
- **UC-18 Rate freelancer:** 1–5 stars plus an optional comment, once per completed service. Visible to admins only
  (DA-06). The freelancer is not notified (N-20 removed). The admin can hide a comment (FR-64).
- **UC-19 Manage freelancers:** create (with an invitation email), set work roles, enabled services and cities, then
  deactivate or reactivate.
- **UC-20 Manage catalog and lookups:** add, edit and stop services. Edit property types, styles, spaces and cities.
- **UC-21 Manage admins and clients:** create or deactivate admins. Deactivate or reactivate clients.
- **UC-22 Track:** role-filtered lists, service page with timeline, dashboards.
- **UC-23 / UC-24 Notifications and reminders:** events in SRS §7.
- **UC-25 Record history:** one append-only record per status change or assignment event (AUD-01..AUD-04).
