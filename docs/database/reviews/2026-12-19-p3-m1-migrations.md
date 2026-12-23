# DBA review: p3 M1 migrations (t4), 2026-12-19

Reviewer: DBA. Scope: `AuthFoundation`, `OtpFirstFactor`, `AccountSelfService` (after `InitialSchema`), checked against
`dsr_dev` with read-only `psql` (as `claudelocal_admin`). Nothing was changed.

## Verdict: **Approved with minors**

No Blocker, no Major. The database matches the migration files, the M2-2..M2-5 fixes are in place, and the new lookups
are indexed. Five Minor findings (P3M1-1..5); none must be fixed before M1 closes. P3M1-1 and P3M1-3 should be done in B1.

## What was checked, and the result

| Area | Result |
|---|---|
| Event-type CHECK (hand-patched on dsr_dev) | `ck_security_events__event_type` on dsr_dev has the same 22 values as the end of `AccountSelfService` (19 original + `EMAIL_VERIFICATION_REQUESTED`, `EMAIL_VERIFICATION_FAILED`, `DATA_EXPORTED`); validated. No drift. |
| Other CHECKs | `ck_consents__document_type` = TERMS, PRIVACY, MARKETING; `ck_otp_requests__purpose` = SIGN_IN, MFA, VERIFY_MOBILE, REAUTH; `first_factor` and `client_type` CHECKs present (NULL allowed); all validated. |
| Lookup indexes | Refresh token: unique `uq_refresh_tokens__token_hash`, plus user, family, expiry. Action token: unique `uq_user_action_tokens__token_hash`, plus `(user_id, purpose) WHERE consumed_at IS NULL`, expiry. OTP: `(user_id, purpose, created_at DESC) WHERE user_id IS NOT NULL` (new), `(destination, created_at DESC)`, `(requested_ip, created_at DESC)`, `created_at` (purge). All real queries are covered. |
| Email and mobile uniqueness | `uq_users__normalized_email` (partial, NOT NULL) and `uq_users__mobile_e164` (partial). Case-insensitivity depends on the app storing `normalized_email` upper-cased (Identity). See P3M1-2. `uq_users__normalized_user_name` is unique; `user_name` is the user id (no PII). |
| External logins | PK `(login_provider, provider_key)`: one provider account can belong to only one user. FK to users `ON DELETE CASCADE`, index on `user_id`. See P3M1-4. |
| FK / ON DELETE for anonymization | Users are never physically deleted: 45 FKs point to `users`; credentials tables are CASCADE (`external_logins`, `refresh_tokens`, `user_action_tokens`, `user_claims`, `user_devices`, `user_tokens`, `notifications`, `notification_preferences`, `chat_read_markers`), `otp_requests.user_id` is SET NULL, everything else NO ACTION (projects, ratings, history, consents, security_events). This fits anonymize-in-place: the row stays and the history keeps its FKs. |
| PII after `DeleteAccountAsync` | Cleared: name, email, normalized email, mobile, password hash, lockout, 2FA, security stamp. Deleted: external logins, action tokens, OTP rows (by user, mobile and email), devices, notification preferences, notifications, claims, user tokens. Refresh tokens are revoked, not deleted. Kept on purpose: projects, chat, ratings, history (retention policy), security events. Left over: see P3M1-3. |
| Grants | `dsr_app`: S/I/U/D on the identity tables; `security_events` S+I only (append-only, plus trigger). `dsr_retention`: S+D on `otp_requests`, `user_action_tokens`, `refresh_tokens`, `external_logins`; S on `users`, `consents`, `role_grants`; S/I/D on `security_events`. `dsr_migrator` has full DML. Least privilege holds. See P3M1-5. |
| REVOKE EXECUTE FROM PUBLIC (M2-4) | 0 PUBLIC entries in the ACL of the 11 functions in `app`; `dsr_app`, `dsr_retention` and the owner have `X`. Default ACLs for new functions: `dsr_app` and `dsr_retention` only (schema 17828) and owner only (global). Fixed. |
| M2-2 | `purge_project` contains `v_closed >= now() - v_keep - interval '30 days'`. Fixed. The integration test (rating newer than `closed_at`) is still open; it was noted as not done in the M2 reply. |
| M2-3 | `retention_delete_allowed` uses `pg_has_role(SESSION_USER, 'dsr_retention', 'USAGE')`. Fixed. |
| M2-5 | `dsr_retention`: `statement_timeout=5min, lock_timeout=10s, idle_in_transaction_session_timeout=2min`. Fixed. `dsr_app`: 15s / 5s / 30s. `dsr_migrator`: `role=dsr_owner, lock_timeout=5s`. Also in `00-roles-and-database.sql` and `DbTool` (per the M2 reply; the SQL files were not re-read here). |
| Down migrations | `AccountSelfService.Down` re-adds the event CHECK as `NOT VALID` (append-only table), good. `AuthFoundation.Down` deletes MARKETING consents, acceptable before release. |

## Findings

| ID | Severity | Object | Finding | Fix |
|---|---|---|---|---|
| P3M1-1 | Minor | `app.consents` | The migration comment calls consent "insert-only", but `dsr_app` has UPDATE and DELETE and the table has no trigger (only `security_events` has `trg_*_append_only`). A bug could rewrite proof of consent (PDPL). | Next migration: `REVOKE UPDATE, DELETE ON app.consents FROM dsr_app;` (keep `dsr_retention` DELETE only if retention needs it; today it has S only, so purge goes through the `dsr_owner`/policy path: confirm) and add a `tg_append_only` trigger like `security_events`. |
| P3M1-2 | Minor | `users.normalized_email` | Uniqueness is case-insensitive only if every writer stores the upper-cased value. The database does not enforce it; a path that sets `email` without `normalized_email` (or the reverse) would pass. | `CHECK (normalized_email IS NULL OR normalized_email = upper(normalized_email))` and `CHECK ((email IS NULL) = (normalized_email IS NULL))`. Add an integration test: sign up `A@x.com`, then `a@X.com` must return 409. Optionally a `CHECK (mobile_e164 ~ '^\+[1-9][0-9]{7,14}$')`. |
| P3M1-3 | Minor | Residual PII after deletion | (a) `notification_dispatches.last_error` (free text from the provider) can contain the recipient's address or number and is not cleared. (b) `refresh_tokens.created_ip` and `consents.ip` stay for the revoked tokens and consent rows. (c) `security_events.ip` / `user_agent` stay (legitimate: the 12-month security log, `identifier_hash` is hashed). (d) Files the client uploaded and chat text stay by retention policy. | Anonymize in `DeleteAccountAsync`: `UPDATE app.notification_dispatches SET last_error = NULL WHERE recipient_user_id = :id`, `UPDATE app.refresh_tokens SET created_ip = NULL WHERE user_id = :id`, `UPDATE app.consents SET ip = NULL ...` (needs P3M1-1 to allow only this column, or accept keeping the IP as consent evidence). Document (c) and (d) in the privacy notice and the export. Never write raw destinations into `last_error`. |
| P3M1-4 | Minor | `external_logins` | Nothing prevents one user from linking two different accounts of the same provider (two Google accounts). Fine if intended (FR-04 says "link"), but it is not stated. | Decide: if one per provider, `CREATE UNIQUE INDEX uq_external_logins__user_provider ON app.external_logins (user_id, login_provider);` Otherwise record that several are allowed. |
| P3M1-5 | Minor | Indexes, grants | (a) `ix_otp_requests__user` is a prefix of `ix_otp_requests__user_purpose_created`: redundant (the FK is still covered); drop it. (b) `dsr_app` has DELETE on `users` while users are never deleted (FKs make it fail anyway). (c) `dsr_migrator` has UPDATE/DELETE on `security_events`; the trigger still blocks it. | (a) `DROP INDEX app.ix_otp_requests__user;` in the next migration. (b) `REVOKE DELETE ON app.users FROM dsr_app;` (c) Leave: the migrator needs it for `Down`; the trigger protects. |

## Notes (no action)

- The EF history table is `app.__ef_migrations_history`; the admin role has no USAGE on schema `app`, so the migration list was not read. The three migrations were confirmed through their effects (constraints, columns, index, function text, ACLs).
- `otp_requests.destination` stores the email or mobile in clear text (needed to rate-limit by destination). Purging rows after 24 hours (existing retention) keeps the exposure short; `DeleteAccountAsync` also removes them.
- The `pg_get_functiondef` rewrite approach in `AccountSelfService` is safe: it fails with an exception if the expected text is missing, and dsr_dev shows the expected result.
