<!-- Part 1 of 5 of handoff.md (design/handoff.md). Contents: ../handoff.md -->
## 1. Screen → web route → Flutter page → API endpoints

Endpoints are from architecture §11.1 (`docs/architecture/architecture/02-11-api-contract-v1.md`), base `/api/v1`.
**⚠ Gx** = the endpoint the screen needs is missing or its shape is undefined in §11: see [05](05-gaps-and-questions.md#1-contract-gaps).
Flutter page = class name proposed (`<Name>Page`, route `go_router` path mirrors the web route; deep link
`app://projects/{id}/services/{sid}`). Web and Flutter share component names (design-system §9). Mockup ◆ = file in `screens/`.

Shorthand: **svc** = `GET /services/{sid}` · **hist** = `GET /services/{sid}/history` · **act(x)** = `POST /services/{sid}/actions/x` ·
**me** = `GET/PATCH /me` · **up** = upload flow `POST /files/upload-sessions` → PUT → `POST /files/{id}/complete` · **url** = `GET /files/{id}/url`.

### 1.1 Auth and shared (web + Flutter, same screens)
| ID | Web route | Flutter page | Endpoints |
|---|---|---|---|
| AU-01 Sign in | `/auth/sign-in` | `SignInPage` | `POST /auth/login/email`, `/auth/external/google`, `/auth/external/apple`; `/auth/refresh`, `/auth/logout` |
| AU-02 Create account | `/auth/sign-up` | `SignUpPage` | none (chooser) |
| AU-03 Email sign-up | `/auth/sign-up/email` | `SignUpEmailPage` | `POST /auth/register/email` |
| AU-04 Mobile number | `/auth/otp` | `OtpRequestPage` | `POST /auth/otp/request` |
| AU-05 Enter code | `/auth/otp/verify` | `OtpVerifyPage` | `POST /auth/otp/verify` (resend = `otp/request`) |
| AU-06 Complete profile | `/auth/complete-profile` | `CompleteProfilePage` | `PATCH /me` (name, language, consent) ⚠ G8 (consent field) |
| AU-07 Verify email | `/auth/verify-email` | `VerifyEmailPage` | `POST /auth/verify-email`; resend ⚠ **G3** |
| AU-08 Admin 2FA | `/auth/mfa` | — (admin is web only) | `POST /auth/mfa/verify`; choose channel / send code ⚠ **G3** |
| AU-09 Forgot password | `/auth/forgot-password` | `ForgotPasswordPage` | `POST /auth/password/forgot` |
| AU-10 Reset password | `/auth/reset-password?token=` | `ResetPasswordPage` (universal link) | `POST /auth/password/reset` |
| AU-11 Invitation | `/auth/invitation?token=` | — (freelancer/admin web only) | `POST /auth/invitations/accept` |
| AU-12 Terms / Privacy | `/legal/terms`, `/legal/privacy` | `LegalPage` (in-app webview or bundled text) | none (static AR/EN) |
| SH-01 403/404/error | `/403`, `/404`, `/error` | `ErrorState` widget | none |
| SH-02 Notifications | `/{role}/notifications` + bell panel | CM-13 `NotificationsPage` | `GET /notifications` (unread count ⚠ G10), `POST /notifications/{id}/read`, `POST /notifications/read-all`; hub `notificationCreated` |
| CM-00 Launch | — | `SplashPage`, `ForceUpdatePage`, offline `Banner` | any call returning 426 `update_required`; header `X-App-Version` |
| CM-01 Onboarding | — | `OnboardingPage` | none (local flag) |
| CM-16 Push pre-prompt | — | `PushPrePromptSheet` | `POST /me/devices` (on allow), `DELETE /me/devices` (sign-out / toggle off) |

### 1.2 Client web (CW) and Flutter (CM)
| ID (web / app) | Web route | Flutter page | Endpoints |
|---|---|---|---|
| CW-01 / CM-02 Home | `/client` | `HomePage` | `GET /dashboard/client` ⚠ G12 (DTO undefined: needs-action list, drafts, ratings to give); `GET /projects?status=ACTIVE` |
| CW-02 / CM-03 Projects | `/client/projects` | `ProjectsPage` | `GET /projects` (filters, paging, `sort`), `DELETE /projects/{id}` (draft, DLG-05) |
| CW-03 / CM-04 Wizard | `/client/projects/:projectId/wizard/:step` (`/new` first) | `ProjectWizardPage` (one `WizardStep` per screen) | `POST /projects`, `GET/PUT /projects/{id}` (autosave per step), `GET /catalog/services`, `GET /lookups/{type}`, `POST /projects/{id}/services`, `DELETE /projects/{id}/services/{sid}` (draft), `POST/DELETE /projects/{id}/references`, **up**, `POST /projects/{id}/submit`; link/attach-design body ⚠ **G8** |
| CW-04 / CM-05 Project page | `/client/projects/:projectId` | `ProjectPage` (segments Services/Details/References/Chat) | `GET /projects/{id}`; hub `serviceChanged` |
| CW-05 Details | `.../details` | segment of `ProjectPage` | `GET/PUT /projects/{id}` (read-only once a service is IN_PROGRESS, FR-26) |
| CW-06 References | `.../references` | segment of `ProjectPage` | `POST/DELETE /projects/{id}/references`, **up**, **url** |
| CW-07 / CM-12 Project chat | `.../chat` | `ChatPage` | `GET /projects/{id}/messages?before=`, `POST .../messages`, `POST .../messages/read`, **up**; hub `messageCreated` |
| CW-08 / CM-06 Add services | `.../services/add` | `AddServicesPage` | `GET /catalog/services`, `POST /projects/{id}/services` ⚠ G8, **up** |
| CW-09 / CM-07 Service page | `.../services/:serviceId` | `ServicePage` | **svc**, **hist**, `GET /services/{sid}/deliveries`, act(`cancel`, `reply`); ⚠ G6 (own rating), G14 (`rate` flag) |
| CW-10 / CM-08 Review delivery | `.../deliveries/:round` | `DeliveryReviewPage` | `GET /services/{sid}/deliveries`, **url**, act(`accept-delivery`, `request-revision`) |
| CW-11 / CM-09 Approve implementers | `.../handover` | `HandoverPage` | `GET /projects/{id}` (services in PENDING_CLIENT_APPROVAL), `POST /projects/{id}/handover-approvals` ⚠ G8 (body); single card may use act(`approve-implementer` / `decline-implementer`) |
| CW-12 / CM-10 Rate | `.../services/:serviceId/rate` | `RateSheet` | `POST /services/{sid}/rating`; read-back ⚠ **G6** |
| CW-13 / CM-11 Messages inbox | `/client/messages` | `MessagesPage` | ⚠ **G2** (no inbox endpoint; `GET /projects` with unread + last message) |
| CW-14 / CM-14 Account | `/client/account` | `AccountPage` | **me** (profile, language, notification prefs), `POST /me/logins/{provider}`, `DELETE /me/logins/{id}`, `GET /me/data-export`, `POST/DELETE /me/devices` (app) |
| CW-15 / CM-15 Delete account | `/client/account/delete` | `DeleteAccountPage` | `DELETE /me` (422 `account_has_active_work`); re-auth body ⚠ **G9** |

### 1.3 Freelancer web (FW)
| ID | Route | Endpoints |
|---|---|---|
| FW-01 Home | `/freelancer` | `GET /dashboard/freelancer` ⚠ G12 (no rating field, OQ-5) |
| FW-02 Offers | `/freelancer/offers` | list of own PENDING_ACCEPTANCE services ⚠ **G1** |
| FW-03 Offer detail | `/freelancer/offers/:serviceId` | **svc**, `GET /projects/{id}` (freelancer-shaped: city + district, no address/contacts), **url**, act(`accept`, `decline`) |
| FW-04 My work | `/freelancer/work` | list of own services by status ⚠ **G1** |
| FW-05 Workspace | `/freelancer/work/:serviceId` | **svc**, **hist**, `GET /services/{sid}/deliveries`, `POST/DELETE /services/{sid}/deliverables[/{id}]`, **up**, **url**, act(`deliver`, `ask-client`) |
| FW-06 Project brief | `/freelancer/projects/:projectId` | `GET /projects/{id}` |
| FW-07 Chat | `/freelancer/projects/:projectId/chat` | as CW-07 (read-only when 403 after reassignment, DA-02) |
| FW-08 Messages inbox | `/freelancer/messages` | ⚠ **G2** |
| FW-09 Account | `/freelancer/account` | **me** (bio, language, prefs), `POST/DELETE /me/logins`, `GET /me/data-export`. No delete. Roles/services/cities read-only from **me** |

### 1.4 Admin web (AW), every route needs `amr=mfa`
| ID | Route | Endpoints |
|---|---|---|
| AW-01 Dashboard | `/admin` | `GET /admin/dashboard` ⚠ G12 |
| AW-02 Queue | `/admin/queue` | `GET /admin/queue` |
| AW-03 Projects | `/admin/projects` | `GET /projects` (A = all, filters); global search ⚠ **G7** |
| AW-04 Project (admin) | `/admin/projects/:projectId` | `GET /projects/{id}`, chat tab, history ⚠ **G4** (only per-service `hist`) |
| AW-05 Choose freelancer | `/admin/services/:serviceId/assign` | `GET /admin/services/{sid}/candidates`, act(`assign` / `reassign`) |
| AW-06 Services | `/admin/services` | all-services list with filters ⚠ **G1** |
| AW-07 Service admin page | `/admin/services/:serviceId` | **svc**, **hist**, `GET /services/{sid}/deliveries`, act(`hold`, `resume`, `cancel`, `reassign`, `unlink-design`), `POST /admin/services/{sid}/extra-revisions` ⚠ G14 |
| AW-08 Chat (admin) | `/admin/projects/:projectId/chat` | messages endpoints + `POST /admin/messages/{mid}/hide` |
| AW-09 Messages inbox | `/admin/messages` | ⚠ **G2** |
| AW-10 Freelancers | `/admin/freelancers` | `GET /admin/freelancers`; resend invite ⚠ **G5** |
| AW-11 Create freelancer | `/admin/freelancers/new` | `POST /admin/freelancers`, `GET /catalog/services`, `GET /lookups/cities` |
| AW-12 Freelancer profile | `/admin/freelancers/:id` | `GET/PUT /admin/freelancers/{id}`, `POST .../deactivate`, `POST .../reactivate`, `GET /admin/freelancers/{id}/ratings`, history ⚠ **G4** |
| AW-13 Ratings | `/admin/ratings` | `GET /admin/ratings`, `POST /admin/ratings/{id}/hide-comment` |
| AW-14 Clients | `/admin/clients`, `/:id` | `GET /admin/clients`, `POST .../deactivate`, `POST .../reactivate`; detail ⚠ **G4** |
| AW-15 Admins | `/admin/admins`, `/new` | `GET/POST /admin/admins`, `POST .../{id}/deactivate`; reactivate ⚠ **G5** |
| AW-16 Catalog | `/admin/catalog`, `/new`, `/:id` | `GET/POST/PUT /admin/catalog/services[/{id}]`, `POST .../{id}/stop`, `.../reactivate` |
| AW-17 Lookups | `/admin/lookups/:type` | `GET/POST/PUT /admin/lookups/{type}[/{id}]` |
| AW-18 Audit log | `/admin/audit-log` | `GET /admin/audit-log` |
| AW-19 Account | `/admin/account` | **me**, `POST/DELETE /me/logins`, 2FA method ⚠ G3 |

### 1.5 Dialogs
| ID | Host | Action / endpoint | Fields (validation) |
|---|---|---|---|
| DLG-01 Reply | CW-09, CM-07 | act(`reply`) | text required, files optional |
| DLG-02 Request changes | CW-10, CM-08 | act(`request-revision`) | `reason` required; 422 `revision_limit_reached` |
| DLG-03 Cancel service (client) | CW-09, CM-07 | act(`cancel`) `linkedAction: cancel` | `reason` required; lists linked services (BR-19) |
| DLG-04 Decline implementer | CW-11, CM-09 | act(`decline-implementer`) / handover-approvals | `reason` required per card |
| DLG-05 Delete draft | CW-02, CM-03 | `DELETE /projects/{id}` | confirm |
| DLG-06 Discard changes | CW-03, CM-04 | none (local) | confirm |
| DLG-07 Decline offer | FW-03 | act(`decline`) | `reason` required |
| DLG-08 Ask client | FW-05 | act(`ask-client`) | `reason` = question required, files optional |
| DLG-09 Deliver | FW-05 | act(`deliver`) | `note`; 422 `no_new_deliverable` |
| DLG-10 Reassign | AW-07 → AW-05 | act(`reassign`) | `reason` + `freelancerId` |
| DLG-11 Hold | AW-07 | act(`hold`) | `reason` required |
| DLG-12 Cancel + BR-19 choice | AW-07 | act(`cancel`) `linkedAction: cancel/unlink` | `reason`, choice when linked services wait |
| DLG-13 Unlink design | AW-07 | act(`unlink-design`) | `reason` required |
| DLG-14 Extra rounds | AW-07 | `POST /admin/services/{sid}/extra-revisions` | number ≥ 1, `reason` |
| DLG-15 Hide message / comment | AW-08, AW-13 | `POST /admin/messages/{mid}/hide`, `POST /admin/ratings/{id}/hide-comment` | `reason` required |
| DLG-16 Deactivate user | AW-10/12/14/15 | `POST .../deactivate`; 422 BR-22 shows blocking services | confirm |

All reason fields: 10–1,000 characters (Q-DS-6). `version` (xmin) from **svc** is sent with every `act(...)`.
