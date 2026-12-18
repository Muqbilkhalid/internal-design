# Class diagram (high level)

Version 1.0 · 2026-12-18 · System Analyst (new file, matches SRS v1.0 and ERD v1.1)

## Change log
| Version | Date | Change |
|---|---|---|
| 1.0 | 2026-12-18 | New. Business objects only, named after the ERD v1.1 tables. No technical classes. |

Each class maps to ERD v1.1 tables (shown in the table below the diagram). Attributes are the key ones only.

```mermaid
classDiagram
    class User { name; email; mobile; language; status }
    class RoleGrant { role: CLIENT|FREELANCER|ADMIN }
    class FreelancerProfile { bio; cities; status }
    class Organization { reserved, not used in Phase 1 }
    class Membership { reserved, not used in Phase 1 }
    class CatalogService { code; nameAr; nameEn; type: DESIGN|IMPLEMENTATION; needsDesign; active }
    class Project { reference; title; propertyType; city; area; requirements; budgetFrom; budgetTo; expectedDate; status: DRAFT|ACTIVE|COMPLETED|CANCELLED; closedAt }
    class ProjectSpace { spaceType; count; area }
    class ProjectReference { purpose: GENERAL|CLIENT_DESIGN; kind: FILE|LINK }
    class ProjectService { reference; status; resumeStatus; awaitingReturnStatus; revisionsUsed; revisionsAllowed; isHandoverOffer }
    class ServiceAssignment { type: ADMIN_ASSIGNMENT|HANDOVER_OFFER|REASSIGNMENT; state; offeredAt; respondedAt }
    class AssignmentHistory { event; from; to; by; at; reason }
    class StatusHistory { transition T-01..T-22; from; to; actor; role; at; reason }
    class InfoRequest { question; answer; status: OPEN|ANSWERED|CLOSED }
    class DeliveryRound { roundNo; status; deliveredAt; revisionComment }
    class Deliverable { kind: FILE|LINK; title; note }
    class File { name; size; scanStatus }
    class Conversation { one per project }
    class ChatMessage { text; sentAt; hidden }
    class Rating { stars 1..5; comment; hidden }
    class Notification { event; channel; read }
    class RetentionPolicy { key; period; confirmed }

    User "1" --> "1..*" RoleGrant
    User "1" --> "0..1" FreelancerProfile
    FreelancerProfile "*" --> "*" CatalogService : enabled for
    User "1" --> "*" Membership
    Organization "1" --> "*" Membership
    User "1" --> "*" Project : client owns
    Project "1" --> "1..*" ProjectService
    Project "1" --> "*" ProjectSpace
    Project "1" --> "*" ProjectReference
    ProjectService "*" --> "1" CatalogService
    ProjectService "*" --> "0..1" ProjectService : implementation linked to design
    ProjectService "1" --> "*" ServiceAssignment
    ServiceAssignment "*" --> "1" FreelancerProfile : offered to
    ServiceAssignment "1" --> "*" AssignmentHistory
    ProjectService "0..1" --> "0..1" ServiceAssignment : current
    ProjectService "1" --> "*" StatusHistory
    ProjectService "1" --> "*" InfoRequest
    ProjectService "1" --> "*" DeliveryRound
    DeliveryRound "1" --> "*" Deliverable
    Deliverable "*" --> "0..1" File
    InfoRequest "1" --> "*" File : reply attachments
    Project "1" --> "0..1" Conversation
    Conversation "1" --> "*" ChatMessage
    ProjectService "1" --> "0..1" Rating
    User "1" --> "*" Notification
```

## Class to ERD table
| Class | ERD table(s) |
|---|---|
| User, RoleGrant | `users`, `role_grants` |
| FreelancerProfile | `freelancer_profiles`, `freelancer_work_roles`, `freelancer_services`, `freelancer_cities` |
| Organization, Membership | `organizations`, `memberships` (reserved) |
| CatalogService | `catalog_services` |
| Project, ProjectSpace, ProjectReference | `projects`, `project_spaces`, `project_references` (plus `project_styles`) |
| ProjectService | `project_services` (`linked_design_service_id`, `current_assignment_id`, `resume_status`, `awaiting_return_status`) |
| ServiceAssignment, AssignmentHistory | `service_assignments`, `assignment_history` |
| StatusHistory | `service_status_history` |
| InfoRequest | `service_info_requests`, `info_request_attachments` |
| DeliveryRound, Deliverable, File | `delivery_rounds`, `deliverables`, `files` |
| Conversation, ChatMessage | `conversations`, `chat_messages` |
| Rating | `ratings` |
| Notification | `notifications`, `notification_dispatches` |
| RetentionPolicy | `retention_policies` |

## Explanation
- A **Project** has one or more **ProjectServices**. Each service is the unit that is assigned, tracked and rated.
- An implementation service points to at most one design service (`linked_design_service_id`). The hand-over and double
  acceptance are carried by `ServiceAssignment` (type HANDOVER_OFFER, state OFFERED → AWAITING_CLIENT_APPROVAL → ACTIVE, or
  DECLINED / CLIENT_DECLINED).
- Only one assignment is current per service (BR-06). Older ones stay as history.
- `StatusHistory` and `AssignmentHistory` are append-only (AUD-04). `ProjectService.status` includes DRAFT, which writes no history row.
- `InfoRequest` is separate from `ChatMessage` (FR-41). `Rating` is read by admins only (DA-06).
- A client has only the Client role (BR-01). `Organization` and `Membership` are reserved (NFR-15).

**Covers:** FR-12..FR-34, FR-41..FR-64; BR-01..BR-06, BR-20; NFR-15, NFR-21, NFR-22.
