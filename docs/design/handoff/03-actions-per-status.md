<!-- Part 3 of 5 of handoff.md (design/handoff.md). Contents: ../handoff.md -->
## 3. Actions per service status and role (from `allowedActions`)

Rule: the UI renders **only** what `allowedActions` contains, in this order: ★ primary as a filled button, the rest
as secondary/danger or in the `⋯` menu. The client never re-implements transition rules. After any action: reload **svc**
(new `version`, new `allowedActions`). Source: architecture §4.1 and §11.2, `flows/03-4-…`.

### 3.1 Action name → transition → button and dialog
| `allowedActions` name | Transition | Role | Button label (EN / AR draft) | Dialog / screen | Body |
|---|---|---|---|---|---|
| `assign` | T-03 | A | Assign / إسناد | AW-05 (page) | `freelancerId` |
| `reassign` | T-21 | A | Reassign / إعادة إسناد | DLG-10 → AW-05 | `freelancerId`, `reason` |
| `accept` | T-04 (normal) · T-08 (hand-over) | F | Accept / قبول | confirm only; hand-over shows "waiting for client approval" after | — |
| `decline` | T-05 | F | Decline / اعتذار | DLG-07 | `reason` |
| `approve-implementer` | T-09 | C | Approve / موافقة | CW-11 / CM-09 | — |
| `decline-implementer` | T-10 | C | Decline / رفض | DLG-04 | `reason` |
| `ask-client` | T-11 | F | Ask client / سؤال العميل | DLG-08 | `reason` (question) |
| `reply` | T-12 | C | Reply / ردّ | DLG-01 | `text`, `fileIds?` |
| `deliver` | T-13 (IN_PROGRESS) · T-15 (REVISION) | F | Deliver / تسليم · Re-deliver / إعادة التسليم | DLG-09 | `note` |
| `request-revision` | T-14 | C | Request changes / طلب تعديلات | DLG-02 | `reason` |
| `accept-delivery` | T-16 (+ T-06 / T-07 on linked) | C | Accept / اعتماد | confirm: "accept final design" (design) or "accept site hand-over" (implementation) | — |
| `hold` | T-17 | A | Put on hold / إيقاف مؤقت | DLG-11 | `reason` |
| `resume` | T-18 | A | Resume / استئناف | confirm | — |
| `cancel` | T-19 (C) · T-20 (A) | C / A | Cancel service / إلغاء الخدمة | DLG-03 (C) · DLG-12 (A) | `reason`, `linkedAction` |
| `unlink-design` | T-22 | A | Unlink design / فك الارتباط بالتصميم | DLG-13 | `reason` |
| *(not an action)* Grant rounds | none | A | Grant extra rounds / منح جولات إضافية | DLG-14 | `POST /admin/services/{sid}/extra-revisions` |
| *(not an action)* Rate | none | C | Rate / تقييم | CW-12 / CM-10 | `POST /services/{sid}/rating` |

Grant rounds and Rate are separate endpoints, so show them from `status` + `revisionsUsed ≥ revisionsAllowed` /
a `canRate` flag: see **G14** (ask the backend to include them in `allowedActions`).

### 3.2 Per status (★ = primary)
| Status | Client | Freelancer | Admin |
|---|---|---|---|
| WAITING_FOR_DESIGN | `cancel` | none | `cancel`, `unlink-design` |
| SUBMITTED | `cancel` | none | ★ `assign`, `cancel` |
| PENDING_ACCEPTANCE | `cancel` | ★ `accept`, `decline` | `reassign`, `cancel` |
| PENDING_CLIENT_APPROVAL | ★ `approve-implementer`, `decline-implementer`, `cancel` | none (banner "waiting for client approval") | `reassign`, `cancel` |
| IN_PROGRESS | none | ★ `deliver`, `ask-client` | `hold`, `reassign`, `cancel` |
| AWAITING_CLIENT | ★ `reply` | none | `hold`, `reassign`, `cancel` |
| DELIVERED | ★ `accept-delivery`, `request-revision` (disabled with message at 3 of 3) | none | `hold`, `reassign`, `cancel`, Grant rounds |
| REVISION | none | ★ `deliver`, `ask-client` | `hold`, `reassign`, `cancel`, Grant rounds |
| ON_HOLD | none | none | ★ `resume`, `reassign`, `cancel` |
| COMPLETED | ★ Rate (if not rated) | none | none |
| CANCELLED | none | none | none |

### 3.3 Display rules
- **Client labels** are the friendly ones (flows §2.6); freelancer and admin see the technical names.
- `currentFreelancer` is **absent** for the client in PENDING_ACCEPTANCE (flows decision 2) and present from PENDING_CLIENT_APPROVAL on. The hand-over card shows name + bio + "Designed your project", never a rating (Q-UX-3, OQ-5).
- Freelancer sees the full address only from IN_PROGRESS, never contacts (DA-03). Reassigned-away freelancers lose write access (BR-18) but keep read-only history of their own events.
- CANCELLED and COMPLETED show "This service is closed" and no buttons (rate excepted).
- Project-level actions (not service transitions): edit (`PUT /projects/{id}`, locked once a service is IN_PROGRESS), add service (`POST …/services`, project ACTIVE only), delete draft. Hide them when the project status or role forbids; on 403/422 show the server message.
- Hub event `serviceChanged` → refetch **svc** and show the banner if a dialog is open.
