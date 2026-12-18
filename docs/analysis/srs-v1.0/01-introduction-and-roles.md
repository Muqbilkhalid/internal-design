<!-- Part 1 of 5 of srs-v1.0.md (analysis/srs-v1.0.md). Contents: ../srs-v1.0.md -->
## 1. Introduction

### 1.1 Purpose
This SRS defines what Phase 1 of the platform must do. It is the baseline for UX design, API and database design,
development and testing.

### 1.2 Product vision (long term)
One digital ecosystem for the interior design and fit-out industry. It connects clients, designers, design
companies, consultants, contractors, suppliers, manufacturers, logistics and maintenance providers, and covers the
project lifecycle from the first requirements to delivery, warranty and maintenance. One user may hold several roles
and belong to several organizations. The platform does not replace design software (AutoCAD, Revit, SketchUp,
3ds Max): it links design outputs to the business process.

### 1.3 Phase 1 goal
A **client** in Saudi Arabia creates a **project** and requests one or more **design** and/or **implementation**
services. A **platform admin** assigns each service to a **freelancer**, who accepts or declines. Each service is
tracked through its workflow until completion. Implementation that depends on a design starts only after the client
accepts the final design.

### 1.4 Product overview
- Web app: React + TypeScript + Vite, client-side routes. Used by all roles.
- Mobile app: Flutter (Android + iOS). **Clients only.**
- Backend: one ASP.NET Core Web API (modular monolith) shared by web and mobile, with a PostgreSQL database.
- All business rules, status transitions and authorization are enforced in the backend.

### 1.5 In scope (Phase 1)
| # | Item |
|---|---|
| S-01 | Client sign-up and sign-in: email + password, mobile + OTP (Saudi SMS provider), Google, Apple |
| S-02 | Admin creates freelancer accounts and sets their work roles (Designer / Implementer) and the services they may do |
| S-03 | Client project with all Chapter 2 fields |
| S-04 | Several services per project (design only, implementation only, or both), each tracked separately |
| S-05 | Service catalog managed by admins (add, edit, stop). Starts with 16 services (§6) |
| S-06 | Admin assigns each service. The freelancer accepts or declines |
| S-07 | Design → implementation hand-over, including the auto hand-over and double acceptance |
| S-08 | Per-service status workflow, with a full append-only history of status changes and assignments |
| S-09 | Deliverables (uploaded files and links). Up to 3 revision rounds per service, and the admin can allow more |
| S-10 | Chat per project (client, freelancer(s), admin). Questions to the client are **not** chat: they live on the service page (FR-41) |
| S-11 | Notifications: in-app, email, and push for the client mobile app |
| S-12 | Client rates the freelancer after a service is completed. Ratings are visible to admins only |
| S-13 | Arabic and English with RTL. KSA market. Currency SAR |

### 1.6 Out of scope (later phases)
The order of the later phases is planned by the PM.
- Organizations and their workspaces (employees, departments, branches, customers, permissions).
- Freelancer self-registration and verification.
- Marketplace, public business profiles and portfolios (so no public ratings).
- Products, purchasing, suppliers, manufacturers and logistics.
- Quotations, contracts, payments, invoices and financial records (in Phase 1, payments happen outside the platform).
- Other stakeholder roles: consultant, contractor company, supplier, manufacturer, logistics, maintenance.
- Warranty and maintenance.
- Mobile app for freelancers and admins.
- Self-service reports and exports beyond the Phase 1 dashboards.

**Design constraint:** Phase 1 must not block the later model. The data model must allow one user to hold several
roles, organizations with several business activities, and users belonging to several organizations (§10, NFR-15).

---

## 2. Users, roles and permissions

### 2.1 Roles
| Role | Who | Channels | Created by |
|---|---|---|---|
| **Client** | A person who wants to design, renovate, furnish or fit out a property. Is **only** a client. | Web + Flutter mobile | Self sign-up |
| **Freelancer** | An independent professional with one or more **work roles**: **Designer** and/or **Implementer**. Cannot be a client. | Web only | Platform admin |
| **Platform admin** | Member of the platform team. There are several, all with equal rights (BR-26). Manages freelancers, the catalog and assignments, and follows every project. | Web only | Another platform admin. The first admin is created at deployment |
| *System* | Automatic actions: auto hand-over, release after design, reminders, retention jobs. | n/a | n/a |

### 2.2 Work roles (freelancer)
| Work role | May be assigned to | Notes |
|---|---|---|
| Designer | Services of type **Design** (D-xx) | |
| Implementer | Services of type **Implementation** (I-xx) | Delivery = site hand-over |

A freelancer has at least one work role and may have both. The admin also enables the **specific catalog services**
each freelancer may be assigned to.

### 2.3 Permissions matrix
Legend: ✔ allowed · **Own** = own projects only · **Asg** = only services currently assigned to them (including a
pending offer) · ✖ not allowed. Every cell is enforced by the API.

| Action | Client | Freelancer | Admin |
|---|---|---|---|
| Sign up (self) | ✔ | ✖ (created by admin) | ✖ |
| Sign in, manage own profile and language | ✔ | ✔ | ✔ |
| Delete own account | ✔ | ✖ (admin deactivates) | ✖ |
| Create / edit / submit project | Own | ✖ | ✖ |
| Add a service to an active project | Own | ✖ | ✖ |
| View project details | Own | Projects with an Asg service | ✔ all |
| Cancel a service | Own, **only before work starts** (T-19) | ✖ | ✔ any non-final state (T-20) |
| Assign / reassign freelancer | ✖ | ✖ | ✔ |
| Accept / decline an assignment or hand-over offer | ✖ | Asg | ✖ |
| Approve / decline the hand-over implementer | Own | ✖ | ✖ |
| Ask client for information (service page) | ✖ | Asg | ✖ |
| Reply to an information request | Own | ✖ | ✖ |
| Upload deliverables and deliver | ✖ | Asg | ✖ |
| Accept delivery / request revision | Own | ✖ | **✖ (no acceptance on the client's behalf, BR-25)** |
| Grant extra revision rounds | ✖ | ✖ | ✔ |
| Put on hold / resume | ✖ | ✖ | ✔ |
| Chat in a project | Own | Projects with an Asg service | ✔ all |
| Rate a freelancer | Own, completed services | ✖ | ✖ |
| View ratings and reviews | ✖ (own rating only, read-only) | **✖** | ✔ all; can hide a comment |
| View status and assignment history | Own (client view, AUD-05) | Asg (own assignments) | ✔ full |
| Manage freelancers (create, roles, services, deactivate) | ✖ | ✖ | ✔ |
| Manage service catalog and lookups | ✖ | ✖ | ✔ |
| Manage admin accounts | ✖ | ✖ | ✔ |
| Deactivate a client account | ✖ | ✖ | ✔ |
| Dashboards | Own projects | Own work (no ratings) | ✔ platform-wide |

### 2.4 Data access rules
- **DA-01** A client sees only their own projects.
- **DA-02** A freelancer sees a project (fields, reference files, chat) only while they have a pending offer or a
  current assignment on at least one of its services. After reassignment they keep read-only access to their own past
  deliverables and history, but not to new chat messages.
- **DA-03** Contact privacy (OQ-4): a freelancer does not see the client's email or mobile number, and the client does
  not see the freelancer's. All contact goes through the platform chat. The implementer sees the site address once they
  accept the service.
- **DA-04** Admins see everything.
- **DA-05** **Offered freelancer stays anonymous to the client.** While a service is PENDING_ACCEPTANCE (normal
  assignment or hand-over offer, including after a reassignment), the client sees "Waiting for confirmation" and **no
  name, bio or rating** of the offered freelancer. The name appears (a) on the hand-over approval card at
  PENDING_CLIENT_APPROVAL, and (b) from IN_PROGRESS on. A freelancer who declines is never shown to the client.
- **DA-06** Ratings and review comments are visible to admins only. A freelancer never sees them, not even their
  own average. The client sees only their own rating of a service, read-only.
