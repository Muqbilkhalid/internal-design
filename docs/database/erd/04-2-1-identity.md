<!-- Part 4 of 9 of erd.md (database/erd.md). Contents: ../erd.md -->
### 2.1 Identity

#### `users` [A] · xmin
ASP.NET Core Identity user (`AppUser : IdentityUser<Guid>`), mapped to `users`. Roles are **not** Identity roles: the
context derives from `IdentityUserContext<AppUser, Guid, IdentityUserClaim<Guid>, AppExternalLogin,
IdentityUserToken<Guid>>` (no `AspNetRoles`/`AspNetUserRoles`); roles come from `role_grants` through a custom
`IUserClaimsPrincipalFactory`.

| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app v7 | PK |
| user_name | varchar(256) | NN | | Identity requires it. Set to `id` as text (sign-in is never by user name) |
| normalized_user_name | varchar(256) | NN | | Identity, unique |
| full_name | varchar(200) | NN | | "Deleted user" after anonymization |
| email | varchar(256) | null | | Null for mobile-only clients and after anonymization |
| normalized_email | varchar(256) | null | | Identity upper-invariant |
| email_confirmed | boolean | NN | false | FR-01 |
| mobile_e164 | varchar(16) | null | | Identity `PhoneNumber` mapped here. E.164 CHECK |
| mobile_confirmed | boolean | NN | false | Identity `PhoneNumberConfirmed` |
| password_hash | text | null | | Identity PBKDF2 hash. Null = no password (OTP/Google/Apple only, or invited not yet set) |
| security_stamp | text | null | | Identity; changed on password change / deactivate → invalidates tokens |
| concurrency_stamp | text | null | | Identity (ignored; `xmin` is our token) |
| two_factor_enabled | boolean | NN | false | Forced `true` for admins (FR-08) |
| lockout_enabled | boolean | NN | true | Identity |
| lockout_end | timestamptz | null | | Identity lockout (NFR-03) |
| access_failed_count | integer | NN | 0 | Identity |
| preferred_language | text | NN | 'AR' | `CHECK IN ('AR','EN')` (FR-11, FR-60) |
| status | text | NN | 'ACTIVE' | `CHECK IN ('ACTIVE','DEACTIVATED','DELETED')` (FR-10, FR-13..FR-16) |
| status_changed_at | timestamptz | null | | |
| status_changed_by | uuid | null | | FK users |
| status_reason | text | null | | ≤ 500 |
| invited_at | timestamptz | null | | Freelancer/admin invitation sent (FR-06) |
| last_sign_in_at | timestamptz | null | | Kept here (DBA-7 accepted): the 5-year inactivity rule (§3.6) needs it beyond the 24-month `security_events` window. A rare admin-edit 409 caused by a concurrent sign-in is accepted |
| anonymized_at | timestamptz | null | | Set by FR-10 deletion (§3.4) |
| full_name_search | text | NN | generated | `GENERATED ALWAYS AS (app.normalize_search(full_name)) STORED` (DBA-5, §3.8) |

- PK `pk_users (id)`.
- `uq_users__normalized_user_name (normalized_user_name)`.
- `uq_users__normalized_email (normalized_email) WHERE normalized_email IS NOT NULL`: one account per email (FR-04, BR-01).
- `uq_users__mobile_e164 (mobile_e164) WHERE mobile_e164 IS NOT NULL`: one account per mobile (FR-04, BR-01).
- `ck_users__mobile_format`: `mobile_e164 IS NULL OR mobile_e164 ~ '^\+[1-9][0-9]{7,14}$'`.
- `ck_users__deleted_anonymized`: `(status = 'DELETED') = (anonymized_at IS NOT NULL)`.
- `ck_users__deleted_no_contact`: `status <> 'DELETED' OR (email IS NULL AND mobile_e164 IS NULL AND password_hash IS NULL)`.
- ~~`ix_users__status`~~ dropped in v1.1 (DBA-9: 3 values; lists filter by role first via `ix_role_grants__role`).
- `ix_users__full_name_search_trgm` GIN (`full_name_search gin_trgm_ops`): admin search by name, Arabic-normalized (DBA-5).

Because email and mobile are unique across **all** users, a client can never sign up with an email or mobile of a
freelancer/admin (BR-01, FR-05): the insert fails, and the API returns `identity_in_use` with a neutral message.

#### `user_claims`, `user_tokens` (framework, unused)
Identity's `IdentityUserClaim<Guid>` and `IdentityUserToken<Guid>` mapped to `user_claims (id serial PK, user_id FK
CASCADE, claim_type, claim_value)` and `user_tokens (user_id, login_provider, name, value; PK on all three but value)`.
Phase 1 writes nothing to them (our tokens are in `user_action_tokens`/`refresh_tokens`, claims come from
`role_grants`). Kept to stay on the supported Identity store. **[TL?]**

#### `external_logins`
Identity `IdentityUserLogin<Guid>` subclass `AppExternalLogin` (FR-03, FR-04).

| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| login_provider | varchar(32) | NN | | `CHECK IN ('GOOGLE','APPLE')` |
| provider_key | varchar(256) | NN | | Google/Apple `sub` |
| provider_display_name | varchar(64) | null | | Identity |
| user_id | uuid | NN | | FK users `ON DELETE CASCADE` (only reached by anonymization, which deletes rows explicitly) |
| provider_email | varchar(256) | null | | Email in the ID token (may be an Apple relay address). Nulled on anonymization |
| provider_email_verified | boolean | NN | false | Linking only on verified email (FR-04) |
| created_at | timestamptz | NN | now() | |
| last_used_at | timestamptz | null | | |

- PK `(login_provider, provider_key)` (Identity). Apple "Hide my email" is matched by this key only (FR-04).
- `ix_external_logins__user_id (user_id)`: list/unlink a user's logins.

#### `role_grants` [A]
Identity separated from roles (NFR-15). One row per role the user holds; organization-scoped grants later.

| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| user_id | uuid | NN | | FK users RESTRICT |
| role | text | NN | | `CHECK IN ('CLIENT','FREELANCER','ADMIN')`. Later roles (CONSULTANT, CONTRACTOR, SUPPLIER, ...) extend the CHECK |
| organization_id | uuid | null | | FK organizations RESTRICT. Always NULL in Phase 1 (platform-level role) |
| granted_at | timestamptz | NN | now() | |
| granted_by | uuid | null | | FK users. Null = self sign-up / deployment bootstrap |
| revoked_at | timestamptz | null | | Grants are revoked, not deleted |
| revoked_by | uuid | null | | FK users |

- `uq_role_grants__active`: `CREATE UNIQUE INDEX ... ON app.role_grants (user_id, role, organization_id) NULLS NOT DISTINCT
  WHERE revoked_at IS NULL` (no duplicate active grant; PG 15+, Npgsql `.AreNullsDistinct(false)`; DBA-15).
- `ck_role_grants__revoked`: `revoked_by IS NULL OR revoked_at IS NOT NULL` (a revoker implies a revoke time; `revoked_by` may stay NULL when the System revokes).
- `ix_role_grants__user_id (user_id) WHERE revoked_at IS NULL`: claims at sign-in (FR-09).
- `ix_role_grants__role (role) WHERE revoked_at IS NULL`: "all admins" for notifications (N-01 etc.).
- **BR-01 exclusivity:** constraint trigger `trg_role_grants_client_exclusive` (`AFTER INSERT OR UPDATE`, deferrable
  initially deferred): raises if the user would hold an active `CLIENT` grant together with any other active platform
  grant. Also checked in code (Identity module). Kept by ER-11. **Write skew (DBA-11):** the trigger function starts
  with `PERFORM 1 FROM app.users WHERE id = NEW.user_id FOR UPDATE;`, so concurrent grant changes for one user are
  serialized under READ COMMITTED.

#### `organizations` [A] (reserved, NFR-15)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| name_ar | varchar(200) | NN | | |
| name_en | varchar(200) | NN | | |
| commercial_registration_no | varchar(20) | null | | CR number (KSA), later phases |
| status | text | NN | 'ACTIVE' | `CHECK IN ('ACTIVE','SUSPENDED','CLOSED')` |

- `uq_organizations__cr (commercial_registration_no) WHERE commercial_registration_no IS NOT NULL`.
- No rows in Phase 1. Business activities, branches and departments are later tables hanging off this one.

#### `memberships` [A] (reserved, NFR-15)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| organization_id | uuid | NN | | FK organizations RESTRICT |
| user_id | uuid | NN | | FK users RESTRICT |
| status | text | NN | 'ACTIVE' | `CHECK IN ('INVITED','ACTIVE','LEFT','REMOVED')` |
| joined_at | timestamptz | null | | |
| left_at | timestamptz | null | | |

- `uq_memberships__org_user (organization_id, user_id)`; `ix_memberships__user_id (user_id)`.
- Org-scoped roles use `role_grants.organization_id`; a user can belong to several organizations (SRS §1.2).

#### `refresh_tokens`
Opaque refresh token, stored hashed, rotated on every use; reuse of a rotated token revokes the family (architecture §2).

| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| user_id | uuid | NN | | FK users CASCADE |
| family_id | uuid | NN | | Same for all rotations of one sign-in |
| token_hash | bytea | NN | | SHA-256 of the token (32 bytes) |
| client_type | text | NN | | `CHECK IN ('WEB','MOBILE')` |
| device_id | uuid | null | | FK user_devices SET NULL |
| auth_methods | text[] | NN | '{}' | `amr` values carried into the next access token (incl. `mfa`) |
| created_at | timestamptz | NN | now() | |
| expires_at | timestamptz | NN | | created + 30 days |
| revoked_at | timestamptz | null | | |
| revoked_reason | text | null | | `CHECK IN ('ROTATED','LOGOUT','REUSE_DETECTED','PASSWORD_CHANGED','DEACTIVATED','ACCOUNT_DELETED','ADMIN')` |
| replaced_by_id | uuid | null | | FK refresh_tokens SET NULL |
| created_ip | inet | null | | |

- `uq_refresh_tokens__token_hash (token_hash)`: lookup on `/auth/refresh`.
- `ix_refresh_tokens__family_id (family_id)`: revoke the whole family on reuse.
- `ix_refresh_tokens__user (user_id)` (full, v1.1 replaces the partial `..._user_active`; DBA-3): revoke all on
  deactivate/password change (FR-16) and delete **all** of a user's tokens on anonymization.
- `ix_refresh_tokens__replaced_by (replaced_by_id) WHERE replaced_by_id IS NOT NULL` (DBA-3): self-FK SET NULL on purge.
- `ix_refresh_tokens__device (device_id) WHERE device_id IS NOT NULL` (DBA-3): FK SET NULL on device delete.
- `ix_refresh_tokens__expires_at (expires_at)`: purge job (expired + `REFRESH_TOKENS` period).
- Storage: `autovacuum_vacuum_scale_factor = 0.05` (DBA-17, high churn).
- `ck_refresh_tokens__hash_len`: `octet_length(token_hash) = 32`.

#### `otp_requests`
Issued OTPs (NFR-04). Counters for rate limits live in Redis; this table is the durable record and the daily-cap
fallback.

| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| user_id | uuid | null | | FK users SET NULL. Null when the mobile is not registered yet (sign-up by OTP) |
| purpose | text | NN | | `CHECK IN ('SIGN_IN','MFA','VERIFY_MOBILE','REAUTH')` (`REAUTH` = code to the confirmed mobile before deleting an account without a password; B1 M1 t3) |
| channel | text | NN | | `CHECK IN ('SMS','EMAIL')` (email only for admin MFA) |
| destination | varchar(256) | NN | | E.164 mobile or email |
| code_hash | bytea | NN | | HMAC-SHA-256(code, server pepper) |
| attempts | smallint | NN | 0 | `CHECK (attempts BETWEEN 0 AND max_attempts)` |
| max_attempts | smallint | NN | 5 | |
| expires_at | timestamptz | NN | | created + 5 min |
| consumed_at | timestamptz | null | | |
| requested_ip | inet | null | | |
| provider_message_id | varchar(128) | null | | SMS provider id |
| created_at | timestamptz | NN | now() | |
| first_factor | text | null | | **B1 M1 t2.** MFA rows only: the first factor already passed, `CHECK IN ('pwd','otp','google','apple')`; goes into the token `amr` |
| client_type | text | null | | **B1 M1 t2.** MFA rows only: `CHECK IN ('WEB','MOBILE')`, so the refresh token is shaped like the first step |

Index added in t2: `ix_otp_requests__user_purpose_created (user_id, purpose, created_at DESC) WHERE user_id IS NOT NULL` (resend gap and daily cap per user).

- `ix_otp_requests__destination_created (destination, created_at DESC)`: latest valid code, 60 s resend gap, daily cap per number.
- `ix_otp_requests__ip_created (requested_ip, created_at DESC)`: daily cap per IP.
- `ix_otp_requests__created (created_at)` (DBA-10): purge.
- Retention: rows deleted after the `OTP_REQUESTS` period, **30 days** (v1.1, DBA-12; was 90). The daily cap needs
  24 h; issuance is also in `security_events` (AUD-08).

#### `user_action_tokens`
Single-use, hashed tokens for email verification (FR-01), password reset (FR-07) and invitations (FR-06, 48 h).

| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| user_id | uuid | NN | | FK users CASCADE |
| purpose | text | NN | | `CHECK IN ('EMAIL_VERIFICATION','PASSWORD_RESET','INVITATION')` |
| token_hash | bytea | NN | | SHA-256 of link token; the 6-digit email code is hashed into `code_hash` |
| code_hash | bytea | null | | For EMAIL_VERIFICATION by code |
| attempts | smallint | NN | 0 | Code attempts (max 5). `CHECK (attempts >= 0)` (DBA-15) |
| expires_at | timestamptz | NN | | |
| consumed_at | timestamptz | null | | |
| created_at | timestamptz | NN | now() | |
| created_by | uuid | null | | FK users (admin who invited) |

- `uq_user_action_tokens__token_hash (token_hash)`.
- `ix_user_action_tokens__user_purpose (user_id, purpose) WHERE consumed_at IS NULL`: invalidate older open tokens when a new one is issued.
- `ix_user_action_tokens__expires (expires_at)` (DBA-10): purge (consumed or expired + `USER_ACTION_TOKENS` period, 30 days; DBA-14).
- `ix_user_action_tokens__user (user_id)` (full, v1.1): anonymization deletes **all** of a user's tokens, including
  consumed ones, which the partial index above does not cover.

#### `user_devices`
Push tokens (FCM; iOS via APNs through FCM). Clients only in Phase 1.

| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| user_id | uuid | NN | | FK users CASCADE |
| platform | text | NN | | `CHECK IN ('ANDROID','IOS','WEB')` (WEB reserved) |
| push_token | varchar(512) | NN | | |
| app_version | varchar(32) | null | | For forced update (NFR-20) |
| language | text | null | | Device UI language hint |
| created_at | timestamptz | NN | now() | |
| last_seen_at | timestamptz | NN | now() | |
| disabled_at | timestamptz | null | | FCM reported the token invalid |

- `uq_user_devices__push_token (push_token)`: a token moves to the last user who registered it.
- `ix_user_devices__user_active (user_id) WHERE disabled_at IS NULL`: push fan-out.
- Retention (DBA-14): deleted when `disabled_at` + `USER_DEVICES_DISABLED` (30 days) or `last_seen_at` older than
  `USER_DEVICES_UNSEEN` (180 days). Small table (≤ 50k rows), no extra index. `refresh_tokens.device_id` is SET NULL
  (indexed, DBA-3).

#### `consents`
PDPL consent record (NFR-13). **Append-only, no deletion date (client decision 2026-12-21, B1-11):** the only allowed change
is clearing `ip` (account deletion); `UPDATE`/`DELETE` are revoked from `dsr_app`, triggers refuse other updates and `TRUNCATE`
(migration `20261220030000_ConsentsAppendOnly`). There is **no `CONSENTS` row in `retention_policies`**, no retention job touches
the table, and since migration `20261221010000_CatalogDescriptionsDraft` the DELETE trigger (`tg_consents_never_delete`)
refuses even the retention role, so adding a policy later cannot purge consents. Test:
`SchemaProtectionTests.No_retention_policy_covers_consents_and_their_delete_trigger_never_allows_a_purge`.

| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| user_id | uuid | NN | | FK users RESTRICT |
| document_type | text | NN | | `CHECK IN ('TERMS','PRIVACY')` |
| document_version | varchar(20) | NN | | e.g. `2026-12` |
| language | text | NN | | `CHECK IN ('AR','EN')` |
| channel | text | NN | | `CHECK IN ('WEB','MOBILE')` |
| accepted_at | timestamptz | NN | now() | |
| ip | inet | null | | Nulled on anonymization |

- `ix_consents__user (user_id, document_type, accepted_at DESC)`: current accepted version.

#### `security_events` (append-only, AUD-08)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| occurred_at | timestamptz | NN | now() | |
| event_type | text | NN | | CHECK IN (`SIGN_IN_SUCCEEDED`, `SIGN_IN_FAILED`, `MFA_SUCCEEDED`, `MFA_FAILED`, `OTP_REQUESTED`, `OTP_VERIFIED`, `OTP_FAILED`, `OTP_RATE_LIMITED`, `ACCOUNT_LOCKED`, `PASSWORD_RESET_REQUESTED`, `PASSWORD_RESET_COMPLETED`, `PASSWORD_CHANGED`, `EMAIL_VERIFIED`, `INVITATION_ACCEPTED`, `LOGIN_LINKED`, `LOGIN_UNLINKED`, `REFRESH_TOKEN_REUSE`, `SIGNED_OUT`, `ACCOUNT_DELETED`) |
| outcome | text | NN | | `CHECK IN ('SUCCESS','FAILURE')` |
| user_id | uuid | null | | FK users RESTRICT. Null when the identifier is unknown |
| method | text | null | | `CHECK IN ('PASSWORD','OTP','GOOGLE','APPLE','MFA_SMS','MFA_EMAIL','REFRESH')` |
| identifier_hash | bytea | null | | HMAC of the typed email/mobile: lets us correlate attacks without storing raw personal data |
| failure_reason | varchar(64) | null | | e.g. `bad_password`, `locked`, `deactivated` |
| ip | inet | null | | |
| user_agent | varchar(512) | null | | |
| correlation_id | varchar(64) | null | | |

- Event types added in B1 M1: `EMAIL_VERIFICATION_REQUESTED`, `EMAIL_VERIFICATION_FAILED` (t1) and `DATA_EXPORTED` (t3,
  PDPL export). `ACCOUNT_DELETED` is written on success and on refusal (`failure_reason = active_services`).
- `ix_security_events__user_time (user_id, occurred_at DESC)`: admin view of a user's security history.
- `ix_security_events__time_brin` **BRIN** `(occurred_at)` (v1.1 replaces the btree; DBA-10): retention purge and
  the admin security log, which always has a date range (default: last 7 days).
- Retention: `SECURITY_EVENTS` period, **24 months** (v1.1, DBA-12; was 5 years) **[client / PDPL counsel to confirm]**.
  Purge through the trigger exception (§3.6).
- `ix_security_events__identifier_time (identifier_hash, occurred_at DESC) WHERE outcome = 'FAILURE'`: brute-force analysis.

### 2.1a Code lock and platform settings (v1.4, p11 CR-2/CR-3)
**`users`: lock columns.** `consecutive_failed_codes int NOT NULL DEFAULT 0` (≥ 0), `locked_until timestamptz null`,
`locked_at timestamptz null`, `lock_reason varchar(100) null` (`too_many_wrong_codes`).
- **CHECKs:**
  - `ck_users__lock_together`: locked_until and locked_at are both set or both null
  - `ck_users__lock_reason_with_lock`: a reason exactly when there is a lock
  - `ck_users__lock_times_order`: `locked_until >= locked_at`
- **Index:** `ix_users__locked_until (locked_until) WHERE locked_until IS NOT NULL` serves the admin `locked=true` filter.
- **Lifecycle:** a lock is cleared on the next check after `locked_until`, by an admin unlock, or by account anonymization.

**`platform_settings`** (one row, `id smallint PK CHECK (id = 1)`, `xmin` = concurrency version):

| Column | Type | Rule / default |
|---|---|---|
| sms_provider | varchar | `Msegat` or `Dev` (Production refuses `Dev` in the app) |
| sms_sender_name | varchar(30) | |
| otp_template_ar, otp_template_en | varchar(500) | must contain `{code}` |
| otp_code_length | smallint | 4–8 (Production 6–8 in the app) |
| wrong_tries_per_code | smallint | 1–10, default 3 |
| failed_codes_before_lock | smallint | 1–10, default 3 |
| lock_minutes | int | 1–43200, default 1440 |
| support_email | varchar(254) | default `support@masar-tech.io` |
| updated_at, updated_by | timestamptz, uuid FK users | |

- **Credentials:** never stored.
- **Seeding:** the row is created by the app on first read, from configuration.
- **Grants:** `dsr_app` SELECT, INSERT, UPDATE (no DELETE); `dsr_retention` none.

**`user_action_tokens.max_attempts`** (smallint, default 3, 1–10) and `otp_requests.max_attempts` are copied from the
setting when the code is made.

