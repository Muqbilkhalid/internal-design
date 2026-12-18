# Activity: project lifecycle (creation → design → hand-over → implementation → rating)

Version 1.0 · 2026-12-18 · System Analyst

## Change log
| Version | Date | Change |
|---|---|---|
| 1.0 | 2026-12-18 | Matches SRS v1.0. Services start in DRAFT and leave it by T-01 / T-02. The information request is a question and reply on the service page (not chat). The client sees no offered freelancer until acceptance. The rating goes to admins only. Reminders added to the client waits (no acceptance on the client's behalf). ASSUMPTION labels removed. |
| 0.2 | 2026-12-17 | New. The full flow for a project with a design service and a linked implementation service. |

Example project: **D-01 Interior design** + **I-01 Full fit-out** (I-01 linked to D-01). Hold, reassign and cancel
are left out for readability (see [`service-state.md`](service-state.md)).

```mermaid
flowchart TD
    A([Client starts project]) --> B[Fill Chapter 2 fields, references,<br/>choose services, link I-01 to D-01]
    B --> C{Submit now?}
    C -- No --> C1[Save: project and services are DRAFT,<br/>visible only to the client] --> B
    C -- Yes --> D[System validates and creates references]
    D --> E[[Fork: one lifecycle per service.<br/>T-01 / T-02 leave DRAFT]]

    E --> D0[D-01: SUBMITTED]
    E --> I0[I-01: WAITING_FOR_DESIGN]

    %% ---------- Design service ----------
    subgraph DESIGN["Design service D-01"]
        D0 --> D1[Admin assigns eligible Designer.<br/>Client sees 'Waiting for confirmation', no name]
        D1 --> D2{Freelancer accepts?}
        D2 -- No, with reason --> D0
        D2 -- Yes --> D3[IN_PROGRESS: client now sees the name]
        D3 --> D4{Needs info from client?}
        D4 -- Yes --> D5[AWAITING_CLIENT: question on the service page;<br/>client replies there; back to awaiting_return_status<br/>3-day reminder if no reply] --> D3
        D4 -- No --> D6[Deliver files / links: DELIVERED]
        D6 --> D7{Client accepts final design?}
        D7 -- No, requests changes --> D8{Revision rounds left?<br/>3 + admin extra}
        D8 -- Yes --> D9[REVISION: rework] --> D6
        D8 -- No --> D10[Client asks admin in chat;<br/>admin may grant rounds] --> D7
        D7 -- Yes --> D11[D-01 COMPLETED]
        D6 -. no action for 3 days .-> D12[Reminder to client;<br/>no auto-accept, admin cannot accept for the client] -.-> D7
    end

    D11 --> R1[Client rates designer: visible to admins only]
    D11 --> H0{Designer also holds Implementer<br/>role and is eligible?}

    %% ---------- Hand-over ----------
    subgraph HANDOVER["Release of I-01 after design"]
        I0 -. waits for D-01 COMPLETED .-> H0
        H0 -- Yes --> H1[Hand-over offer to same freelancer:<br/>PENDING_ACCEPTANCE]
        H1 --> H2{Freelancer accepts? 1st}
        H2 -- Yes --> H3[PENDING_CLIENT_APPROVAL:<br/>card shows name, bio, 'Designed your project', no rating]
        H3 --> H4{Client approves? 2nd}
        H0 -- No --> S1[I-01: SUBMITTED]
        H2 -- No, with reason --> S1
        H4 -- No, with reason --> S1
        S1 --> S2[Admin chooses Implementer]
        S2 --> S3{Freelancer accepts?}
        S3 -- No, with reason --> S1
    end

    %% ---------- Implementation service ----------
    subgraph IMPL["Implementation service I-01"]
        H4 -- Yes --> M1[IN_PROGRESS on site]
        S3 -- Yes --> M1
        M1 --> M2[Site hand-over with photos / docs:<br/>DELIVERED]
        M2 --> M3{Client accepts hand-over?}
        M3 -- No, snag list --> M4{Revision rounds left?}
        M4 -- Yes --> M5[REVISION: fix snags] --> M2
        M4 -- No --> M6[Admin may grant rounds] --> M3
        M3 -- Yes --> M7[I-01 COMPLETED]
    end

    M7 --> R2[Client rates implementer: visible to admins only]
    R1 --> Z{All services final?}
    R2 --> Z
    Z -- Yes --> Z1([Project COMPLETED])
    Z -- No --> Z2([Project stays ACTIVE])
```

## Explanation
- On submission, each service starts its own lifecycle (the fork). D-01 goes to the admin queue. I-01 waits because it
  is linked to D-01 (BR-09).
- **Design loop:** offer → accept / decline → work → optional information request → delivery → review. Up to 3 revision
  rounds, and the admin can allow more (BR-12).
- The client **must accept the final design** (D-01 COMPLETED) before anything happens on I-01 (BR-25).
- **Hand-over:** if the designer also holds Implementer, the system offers I-01 to them. The freelancer accepts first,
  then the client approves. Any decline sends I-01 to the admin, who picks an implementer (BR-10, BR-11).
- **Implementation:** the same loop. "Delivered" is the site hand-over, and a revision is a snag-fix round.
- A rating is requested after **each** completed service (FR-61). The project completes when all its services are
  final (BR-24). Ratings are seen by admins only (DA-06); the freelancer is not notified.
- Until a freelancer accepts, the client sees "Waiting for confirmation" without a name (DA-05). For the hand-over, the
  name appears on the approval card after the first acceptance.
- The client may add a service to the ACTIVE project at any time (FR-27). It starts its own lifecycle from DRAFT.
- Not drawn: hold / resume, reassign, cancel (any non-final state, admin) and reminders. See `service-state.md`.

**Covers:** FR-22..FR-52, FR-61; BR-05, BR-08..BR-12, BR-24, BR-25; T-01..T-16; UC-04, UC-07, UC-08, UC-11, UC-12,
UC-14, UC-15, UC-18.
