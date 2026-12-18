<!-- Part 2 of 3 of flows.md (design/flows.md). Contents: ../flows.md -->
## 3. Flows

### FL-01 Client sign-up (4 methods): UC-01
```mermaid
flowchart TD
    S([Client opens AU-02 Create account]) --> M{"Method"}
    M -->|Email| E1["AU-03 name, email, password,<br/>language, accept terms"]
    M -->|Mobile| O1["AU-04 enter +966 5x number"]
    M -->|Google| G1["Google consent popup / sheet"]
    M -->|Apple| A1["Apple sign-in sheet"]

    E1 --> CHK{"Email or mobile used by a<br/>freelancer / admin? BR-01"}
    O1 --> O2{"Saudi mobile format?"}
    O2 -->|No| O1E["Inline error: Saudi numbers only"] --> O1
    O2 -->|Yes| O3["SMS sent → AU-05 enter code<br/>60 s resend, 5 attempts"]
    O3 --> O4{"Code valid?"}
    O4 -->|"Wrong, attempts left"| O3
    O4 -->|"Too many / expired"| O5["Locked: try again later<br/>with countdown"]
    O4 -->|Yes| CHK
    G1 --> CHK
    A1 --> CHK

    CHK -->|Yes| REF["Neutral message:<br/>This account cannot be used here"]
    CHK -->|"Already a client"| LNK["Offer sign-in / link method FR-04<br/>→ signed in"]
    CHK -->|New| NEW{"Profile complete?"}
    NEW -->|"Email method: yes"| CR["Account created"]
    NEW -->|"OTP / Google / Apple: no"| CP["AU-06 name, language,<br/>accept terms + privacy"] --> CR
    CR --> VE{"Email method?"}
    VE -->|Yes| V1["AU-07 verify email code sent<br/>(can skip: needed before submit)"] --> H
    VE -->|No| H([CW-01 / CM-02 Home, empty state:<br/>Create your first project])
```
Error and empty states: the network error has a retry; an expired OTP shows "Send a new code"; a cancelled Google or Apple popup returns to the chooser silently. On iOS, Apple appears above Google (NFR-16).

### FL-02 Sign-in, all roles, including admin 2FA, invitations and password reset: UC-02
```mermaid
flowchart TD
    S([AU-01 Sign in]) --> M{"Method"}
    M -->|"Email + password"| P["Enter email + password"]
    M -->|Mobile OTP| O["AU-04 → AU-05"]
    M -->|Google / Apple| X["Provider sheet"]
    M -->|"Forgot password"| FP["AU-09 email → link sent<br/>(same message if unknown)"] --> RP["AU-10 new password"] --> S

    P --> R{"API result"}
    O --> R
    X --> R
    R -->|"Wrong credentials"| E1["Error, attempts left"] --> S
    R -->|"Locked 15 min / rate limited"| E2["Locked message with time"]
    R -->|Deactivated| E3["Account deactivated:<br/>contact support"]
    R -->|"No account (OTP/Google/Apple)"| SU["Continue as new client → FL-01 AU-06"]
    R -->|"mfaRequired (admin)"| MF["AU-08 choose SMS or email → code"]
    MF -->|Valid| ADM([/admin dashboard])
    MF -->|Invalid| MF
    R -->|"OK client"| CL([/client or app Home])
    R -->|"OK freelancer"| FR([/freelancer])

    INV([Invitation email]) --> I1["AU-11 /auth/invitation?token"]
    I1 -->|"Token expired / used"| I2["Expired: ask the admin<br/>for a new invitation"]
    I1 -->|Valid| I3["Set password"] --> S
```
A deep link opened while signed out returns to the intended route after sign-in.

### FL-03 Create and submit a project (wizard): UC-04, UC-05
```mermaid
flowchart TD
    S([New project on CW-01 / CW-02 / CM-02]) --> D["Draft created PRJ ref"]
    D --> W1["1 Property: title, type, city,<br/>district, address, map pin optional"]
    W1 --> W2["2 Spaces: total m², floors,<br/>spaces list type × count × area"]
    W2 --> W3["3 Needs: requirements text,<br/>styles multi-select + notes, products notes"]
    W3 --> W4["4 Budget SAR from–to,<br/>expected completion date future"]
    W4 --> W5["5 References: upload files ≤100 MB,<br/>add links; scan status per file"]
    W5 --> W6["6 Services: pick from active catalog<br/>Design / Implementation groups"]
    W6 --> IMPL{"Any implementation<br/>service chosen?"}
    IMPL -->|No| W7
    IMPL -->|Yes| ND{"Needs design first?"}
    ND -->|Yes| L1{"Design service in<br/>this project?"}
    L1 -->|Yes| L2["Link to design service<br/>dropdown, default = only design"]
    L1 -->|No| L3["Choose: add a design service<br/>OR attach my own design files"]
    L3 -->|"Add design"| W6
    L3 -->|"Attach files"| L4["Upload design files<br/>required ≥1"]
    ND -->|Optional| L5["Optional: link to a design<br/>or leave unlinked"]
    L2 --> NOTE
    L4 --> NOTE
    L5 --> NOTE
    NOTE["Optional note per service"] --> W7
    W7["7 Review: summary per step with Edit links,<br/>shows which services will wait for design"] --> V{"Valid? FR-23, BR-05, BR-08"}
    V -->|No| VE["Jump to first step with errors,<br/>field messages, data kept"] --> W1
    V -->|Yes| EV{"Email method and<br/>email not verified?"}
    EV -->|Yes| EVB["Block: verify email inline<br/>code + resend"] --> W7
    EV -->|No| SUB["Submit"]
    SUB --> R(["Success: project ACTIVE<br/>each service SUBMITTED or WAITING_FOR_DESIGN<br/>→ CW-04 project page"])
    R --> PU{"Mobile, push not asked yet?"}
    PU -->|Yes| PP["CM-16 push pre-prompt → OS prompt"]

    W1 & W2 & W3 & W4 & W5 & W6 -.->|"Save & exit any time"| DR(["Draft in Projects › Drafts<br/>resume at last step / delete DLG-05"])
```
Notes
- Autosave runs on each step change (`PUT /projects/{id}`). Leaving with unsaved field edits opens DLG-06.
- Mandatory fields are marked on their step: title, property type, city, total area, requirements, and ≥1 service. Everything else is optional.
- On the services step, stopped catalog services are not shown. A service already in the project cannot be chosen again (BR-05).
- An upload that is still `PENDING_SCAN` shows "Checking file…". An `INFECTED` upload is removed with an error. Submit waits until no file is still uploading.

### FL-04 Edit project, add a service, cancel a service (client): UC-06
```mermaid
flowchart TD
    S([CW-04 Project page]) --> A{"Action"}
    A -->|"Edit details / references"| E{"Any service reached<br/>IN_PROGRESS?"}
    E -->|No| E1["CW-05 / CW-06 edit + save"]
    E -->|Yes| E2["Read-only + hint:<br/>Request changes in the chat"] --> CH([FL-11 chat])
    A -->|"Add service"| AD{"Project ACTIVE?"}
    AD -->|"COMPLETED / CANCELLED"| AD1["Hidden; hint: start a new project"]
    AD -->|Yes| AD2["CW-08 services step<br/>same linking rules as FL-03"] --> AD3["Service starts SUBMITTED<br/>or WAITING_FOR_DESIGN"]
    A -->|"Cancel service<br/>(shown only if in allowedActions)"| C1["DLG-03 reason required"]
    C1 --> C2{"Design with linked implementation<br/>services WAITING_FOR_DESIGN?"}
    C2 -->|No| C4
    C2 -->|Yes| C3["Dialog lists linked services:<br/>they will be cancelled too.<br/>Link: Ask the admin to unlink instead → chat"]
    C3 --> C4["Confirm → CANCELLED T-19<br/>project status recalculated"]
```
[ASSUMPTION-UX] BR-19 says only the admin can unlink, so the client's only BR-19 option is "cancel them too". The dialog points to the chat if the client wants to keep the implementation services.

### FL-05 Admin assign and reassign: UC-07
```mermaid
flowchart TD
    S([AW-02 Queue, oldest first]) --> P["Select service → AW-05 Choose freelancer"]
    S2([AW-07 Service page: Reassign]) --> RR["DLG-10 reason required"] --> P
    P --> L["Eligible candidates only BR-04:<br/>roles, enabled services, cities,<br/>workload, avg rating, past declines here"]
    L --> E{"List empty?"}
    E -->|Yes| E1["Empty state: no eligible freelancer<br/>→ link to Freelancers to enable one"]
    E -->|No| C["Select candidate"]
    C --> W{"Project city outside<br/>freelancer coverage?"}
    W -->|Yes| W1["Warning, admin may continue"] --> CF
    W -->|No| CF["Confirm"]
    CF --> R{"API"}
    R -->|"409 status_changed"| RF["Banner: refresh"] --> S
    R -->|"422 not eligible"| P
    R -->|OK| OK(["PENDING_ACCEPTANCE<br/>freelancer notified N-02;<br/>reassign: old freelancer N-18, loses write access"])
```

### FL-06 Freelancer responds to an offer (normal or hand-over): UC-08
```mermaid
flowchart TD
    N([N-02 / N-05 notification or FW-02 Offers]) --> O["FW-03 Offer detail:<br/>brief, city + district, references,<br/>service note; hand-over badge + design link"]
    O --> D{"Decision"}
    D -->|Decline| R["DLG-07 reason required"] --> SB(["Back to SUBMITTED T-05<br/>admins notified N-04;<br/>offer leaves the list"])
    D -->|Accept| H{"Hand-over offer?"}
    H -->|No| IP(["IN_PROGRESS T-04<br/>→ FW-05 workspace, full address shown"])
    H -->|Yes| PCA(["PENDING_CLIENT_APPROVAL T-08<br/>banner: waiting for client approval"])
    PCA --> CA{"Client decision FL-09"}
    CA -->|Approved| IP
    CA -->|Declined| GONE(["Service leaves My work,<br/>notification N-07"])
    O -.->|"No response 48 h"| REM["Reminder N-21 to freelancer + admins<br/>offer stays open"]
```

### FL-07 Ask the client for information and reply: UC-09, UC-10
```mermaid
flowchart TD
    F([FW-05 workspace, IN_PROGRESS or REVISION]) --> Q["DLG-08 Ask client: question required,<br/>attachments optional"]
    Q --> AC(["AWAITING_CLIENT T-11<br/>client notified N-09 IA/EM/PU"])
    AC --> C1([Client: Home 'Question for you' / push])
    C1 --> C2["CW-09 / CM-07 service page:<br/>question card on top"]
    C2 --> C3["DLG-01 Reply: text required,<br/>attachments optional"]
    C3 --> BK(["Back to previous state T-12<br/>freelancer notified N-10"])
    C2 -.->|"3 days no reply"| RM["Reminder N-21"]
    BK --> F
```
Questions and replies also appear as a thread in the service timeline. They are separate from the project chat, because they change the status.

### FL-08 Deliver, review, revision (limit 3) and extra rounds: UC-11, UC-12, UC-13
```mermaid
flowchart TD
    W([FW-05 workspace]) --> U["Draft round N: upload files / add links<br/>title + note each; remove draft items"]
    U --> DV{"Deliver: ≥1 new item? BR-16"}
    DV -->|No| DV1["Deliver disabled + hint"]
    DV -->|Yes| DC["DLG-09 confirm round + note<br/>impl: site hand-over photos/docs"]
    DC --> DL(["DELIVERED T-13 / T-15<br/>round frozen; client N-11"])
    DL --> CR["Client CW-10 / CM-08 review:<br/>files, previews, links, note,<br/>counter: 'Revisions used 1 of 3'"]
    CR --> CD{"Decision"}
    CD -->|Accept| ACC["Confirm: design → 'accept final design'<br/>impl → 'accept site hand-over'"]
    ACC --> CO(["COMPLETED T-16 → FL-12 rating prompt;<br/>design: FL-09 release of linked impl."])
    CD -->|"Request changes"| RL{"Rounds left?"}
    RL -->|Yes| RC["DLG-02 change comments required<br/>impl: snag list"] --> RV(["REVISION T-14, freelancer N-12"]) --> W
    RL -->|No| LIM["Request changes disabled:<br/>'You used all 3 revisions.<br/>Accept or ask the admin in chat'"]
    LIM --> CHAT["Chat FL-11"] --> ADM["Admin AW-07: Grant extra rounds<br/>DLG-14 number + reason"]
    ADM --> GR(["Counter updated, N-14 to client + freelancer"]) --> CR
    CR -.->|"3 days no action"| RM["Reminder N-21, no auto-accept"]
```

### FL-09 Release after design and hand-over double acceptance (with batch approval): UC-14, UC-15
```mermaid
flowchart TD
    D([Design service COMPLETED T-16]) --> LS{"For each linked implementation<br/>service in WAITING_FOR_DESIGN"}
    LS --> EL{"Designer active, holds Implementer,<br/>enabled for this service?"}
    EL -->|No| SUB(["SUBMITTED T-07 → admin queue N-08 → FL-05"])
    EL -->|Yes| OF(["Hand-over offer PENDING_ACCEPTANCE T-06<br/>N-05 to freelancer"])
    OF --> FA{"Freelancer FL-06"}
    FA -->|Declines| SUB
    FA -->|Accepts| PCA(["PENDING_CLIENT_APPROVAL T-08<br/>N-06 client IA/EM/PU"])
    PCA --> CL["Client: Home 'Approve implementer'<br/>→ CW-11 / CM-09 batch screen"]
    CL --> LST["One card per pending service:<br/>freelancer name, the design they delivered,<br/>Approve ✓ / Decline ✗ toggle each"]
    LST --> DEC{"Any declined?"}
    DEC -->|Yes| RS["Reason required per declined card"] --> SEND
    DEC -->|No| SEND["Submit all in one call"]
    SEND --> RES{"Result per service"}
    RES -->|Approved| IP(["IN_PROGRESS T-09, N-07"])
    RES -->|Declined| SUB2(["SUBMITTED T-10 → admin chooses, N-07"])
    RES -->|"409 on one card"| PART["Show which cards failed,<br/>refresh, retry the rest"]
    PCA -.->|"3 days"| RM["Reminder N-21"]
```
With one pending service, the same screen shows one card. The client never sees star ratings (OQ-5): the card shows the name and the completed design only, so the client approves the freelancer they already know from the design.

### FL-10 Admin hold, resume, cancel and unlink (including the BR-19 choice): UC-16
```mermaid
flowchart TD
    S([AW-07 Service admin page; buttons from allowedActions]) --> A{"Action"}
    A -->|Hold| H["DLG-11 reason"] --> H1(["ON_HOLD T-17, N-16"])
    A -->|Resume| R1(["Back to previous state T-18, N-16"])
    A -->|"Unlink design<br/>WAITING_FOR_DESIGN only"| U["DLG-13 reason"] --> U1(["SUBMITTED T-22 → queue"])
    A -->|Cancel| C["DLG-12 reason"]
    C --> L{"Design with linked impl. in<br/>WAITING_FOR_DESIGN?"}
    L -->|No| CC(["CANCELLED T-20, N-17"])
    L -->|Yes| CH["Choose for all linked services:<br/>○ Cancel them too<br/>○ Unlink → send to queue"]
    CH --> CC2(["Design CANCELLED +<br/>linked CANCELLED or SUBMITTED"])
    A -->|"Reassign"| RA([FL-05])
    A -->|"Grant extra rounds"| GE([FL-08])
```
Final states (COMPLETED, CANCELLED) show no action buttons. A note explains that the service is closed and that further work needs a new service or project.

### FL-11 Project chat: UC-17
```mermaid
flowchart TD
    E([Entry: Messages tab / inbox, project Chat tab,<br/>N-19 push or bell]) --> T["Chat thread: messages with sender,<br/>role badge Client / Designer / Implementer / Admin, time"]
    T --> ACC{"Can write? DA-02"}
    ACC -->|"Freelancer reassigned away"| RO["Read-only notice; new messages hidden"]
    ACC -->|Yes| C["Composer: text + attachments<br/>(same file rules)"]
    C --> SND{"Send"}
    SND -->|OK| LIVE["Appears for all within seconds,<br/>unread counters update"]
    SND -->|Fails| RT["Message marked 'Not sent – retry'"]
    T -->|Admin only| HD["Hide message DLG-15 reason<br/>→ 'Message hidden by admin'"]
```
Empty state: "No messages yet. Ask your question here; the admin team can see this chat." Contact details are not shown in profiles, and the chat is the only channel (DA-03).

### FL-12 Rating (client submits, admins see): UC-18
```mermaid
flowchart TD
    C([Service COMPLETED: N-15 or<br/>'Rate your freelancer' card on Home / service page]) --> R["CW-12 / CM-10: 1–5 stars required,<br/>comment optional; 'Only the platform team sees this'"]
    R --> L{"Later?"}
    L -->|"Skip"| K(["Card stays on Home until rated"])
    L -->|Submit| S(["Saved once, read-only 'You rated 4★'<br/>N-20 to admins only"])
    S --> AD["Admin: AW-12 Ratings tab, AW-13 list,<br/>avg rating used in AW-05"]
    AD --> HC["Hide comment DLG-15 reason; stars stay"]
```
The freelancer has no rating screen, tile or notification (OQ-5).

### FL-13 Notifications and reminders: UC-23, UC-24
```mermaid
flowchart TD
    EV([Workflow event / reminder job]) --> CH{"Channels per §7"}
    CH --> IA["In-app: bell counter + SH-02 / CM-13 list"]
    CH --> EM["Email in user's language"]
    CH --> PU["Push (client app only)"]
    IA --> O["Tap item → mark read → deep link<br/>to project / service / chat"]
    PU --> AP{"App state"}
    AP -->|"Signed out"| SI["Sign in → then deep link"]
    AP -->|"Signed in"| O
    O --> NF{"Record still visible?"}
    NF -->|No| NF1["Not found: e.g. offer reassigned"]
    NF -->|Yes| SCR([Target screen with fresh allowedActions])
    IA --> MA["Mark all as read"]
    PREF([Account › Notifications]) --> P1["Toggle email for chat + reminders;<br/>workflow emails locked on; push toggle (app)"]
```

### FL-14 Profile, sign-in methods and account deletion: UC-03
```mermaid
flowchart TD
    S([CW-14 / CM-14 / FW-09 / AW-19 Account]) --> A{"Section"}
    A -->|Profile| P["Name, bio (freelancer); work roles read-only"]
    A -->|Language| LG["AR / EN → UI flips RTL/LTR instantly;<br/>emails + push follow"]
    A -->|"Sign-in methods"| SM["Link Google / Apple / mobile / password;<br/>unlink if another method remains"]
    A -->|"My data"| DX["Download my data PDPL"]
    A -->|"Delete account (client only)"| D1["CW-15 / CM-15: what is deleted and kept"]
    D1 --> D2{"Any service IN_PROGRESS,<br/>AWAITING_CLIENT, DELIVERED, REVISION?"}
    D2 -->|Yes| D3["Blocked: list of those services<br/>with links; ask admin to cancel"]
    D2 -->|No| D4["Re-auth (password / OTP / provider)<br/>+ type confirmation"]
    D4 --> D5(["Anonymized, signed out → goodbye screen"])
```

### FL-15 Admin manages freelancers: UC-19
```mermaid
flowchart TD
    L([AW-10 Freelancers list]) --> N["AW-11 New: name, email, mobile,<br/>cities, bio, work roles ≥1, enabled services"]
    N --> V{"Email / mobile used by a client? BR-01"}
    V -->|Yes| VE["Error on field"]
    V -->|No| INV(["Created, invitation sent N-22<br/>status 'Invited' until password set; Resend invite"])
    L --> P["AW-12 profile"]
    P --> ED["Edit roles / services / cities<br/>services filtered by roles"]
    P --> DA{"Deactivate"}
    DA --> BR{"Active assignments? BR-22"}
    BR -->|Yes| BL["DLG-16 blocked: list services<br/>→ reassign / cancel links"]
    BR -->|No| OK(["Deactivated; can reactivate"])
```

### FL-16 Admin manages the catalog and lookups: UC-20
```mermaid
flowchart TD
    C([AW-16 Catalog list: code, names, type, needs design, active, order]) --> A{"Action"}
    A -->|Add| AD["Form: code unique, name AR/EN,<br/>description AR/EN, type, needs design Yes/Optional (impl.), order"]
    A -->|Edit| ED["Same form; code locked;<br/>type locked once used"]
    A -->|"Stop / Reactivate"| ST["Confirm: 'Hidden from new requests;<br/>existing ones continue'"]
    LK([AW-17 Lookups: tabs property types, styles,<br/>space types, cities]) --> LE["Add / edit AR+EN, order, active"]
```

### FL-17 Admin manages admins and clients: UC-21
```mermaid
flowchart TD
    AA([AW-15 Admins]) --> I["Invite admin: name, email, mobile → invitation → AU-11 → 2FA"]
    AA --> D["Deactivate admin (not self)"]
    CL([AW-14 Clients]) --> CD["Client detail: projects, status"]
    CD --> X{"Deactivate / reactivate"}
    X --> X1(["Client cannot sign in; data kept FR-16"])
```

### FL-18 Track work, the service page and history: UC-22, UC-25
```mermaid
flowchart TD
    H([Role home / dashboard]) --> LST["Role-filtered list: search + filters"]
    LST --> SP["Service page CW-09 / CM-07 / FW-05 / AW-07"]
    SP --> GET["GET service → status, allowedActions, version"]
    GET --> BTN["Render primary action first, secondary in menu;<br/>none → 'Nothing to do now' + who is next"]
    SP --> TL["Timeline: status changes + assignment events<br/>who, role, when, reason"]
    TL --> V{"Viewer"}
    V -->|Client| TC["Status changes + current freelancer;<br/>no other freelancers' declines"]
    V -->|Freelancer| TF["Own assignment events + changes while assigned"]
    V -->|Admin| TA["Everything incl. System actor + trigger"]
    BTN --> ACT["Action → API"]
    ACT -->|"409"| RF["Banner 'This service changed' → reload"]
    ACT -->|"422"| BR["Business message e.g. revision limit"]
    ACT -->|OK| GET
```
Lists have three states: loading (skeleton rows), empty (a message plus the next action, for example "No offers right now"), and error (retry). Dashboards show zero tiles, not blank areas.

---

