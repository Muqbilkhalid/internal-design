\set ON_ERROR_STOP on
set role dsr_owner;
create table app.users(id uuid primary key default gen_random_uuid(), email text);
create table app.audit_log(id bigint generated always as identity primary key, entity_type text not null, constraint ck_audit_log__entity_type check (entity_type in ('USER','FREELANCER_PROFILE','ROLE_GRANT','CATALOG_SERVICE','PROPERTY_TYPE','DESIGN_STYLE','SPACE_TYPE','CITY','PROJECT','PROJECT_SERVICE','CHAT_MESSAGE','RATING','RETENTION_POLICY')));
create table app.refresh_tokens(id uuid primary key default gen_random_uuid(), revoked_reason text, constraint ck_refresh_tokens__revoked_reason check (revoked_reason is null or revoked_reason in ('ROTATED','LOGOUT','REUSE_DETECTED','PASSWORD_CHANGED','DEACTIVATED','ACCOUNT_DELETED','ADMIN')));
create table app.user_action_tokens(id uuid primary key default gen_random_uuid());
insert into app.users(email) select 'u'||g||'@x.com' from generate_series(1,200000) g;
\timing on
-- ===== UP 1 =====
CREATE TABLE app.platform_settings (
 id smallint NOT NULL DEFAULT 1, sms_provider text NOT NULL DEFAULT 'Dev', sms_sender_name text NOT NULL DEFAULT '',
 otp_template_ar text NOT NULL, otp_template_en text NOT NULL, otp_code_length integer NOT NULL DEFAULT 6,
 wrong_tries_per_code integer NOT NULL DEFAULT 3, failed_codes_before_lock integer NOT NULL DEFAULT 3, lock_minutes integer NOT NULL DEFAULT 1440,
 support_email text NOT NULL DEFAULT 'support@masar-tech.io', updated_at timestamptz NOT NULL DEFAULT now(), updated_by uuid NULL,
 CONSTRAINT pk_platform_settings PRIMARY KEY (id),
 CONSTRAINT fk_platform_settings__updated_by FOREIGN KEY (updated_by) REFERENCES app.users (id),
 CONSTRAINT ck_platform_settings__single_row CHECK (id = 1),
 CONSTRAINT ck_platform_settings__provider CHECK (sms_provider IN ('Msegat', 'Dev')),
 CONSTRAINT ck_platform_settings__sender CHECK (char_length(sms_sender_name) <= 30),
 CONSTRAINT ck_platform_settings__template_ar CHECK (char_length(otp_template_ar) <= 500 AND position('{code}' in otp_template_ar) > 0),
 CONSTRAINT ck_platform_settings__template_en CHECK (char_length(otp_template_en) <= 500 AND position('{code}' in otp_template_en) > 0),
 CONSTRAINT ck_platform_settings__code_length CHECK (otp_code_length BETWEEN 4 AND 8),
 CONSTRAINT ck_platform_settings__wrong_tries CHECK (wrong_tries_per_code BETWEEN 1 AND 10),
 CONSTRAINT ck_platform_settings__failed_codes CHECK (failed_codes_before_lock BETWEEN 1 AND 10),
 CONSTRAINT ck_platform_settings__lock_minutes CHECK (lock_minutes BETWEEN 1 AND 43200),
 CONSTRAINT ck_platform_settings__support_email CHECK (char_length(support_email) <= 254 AND position('@' in support_email) > 1));
GRANT SELECT, INSERT, UPDATE ON app.platform_settings TO dsr_app;
GRANT SELECT ON app.platform_settings TO dsr_retention;
ALTER TABLE app.users ADD COLUMN consecutive_failed_codes integer NOT NULL DEFAULT 0, ADD COLUMN locked_until timestamptz NULL, ADD COLUMN lock_reason text NULL, ADD COLUMN locked_at timestamptz NULL,
 ADD CONSTRAINT ck_users__failed_codes CHECK (consecutive_failed_codes >= 0), ADD CONSTRAINT ck_users__lock_reason CHECK (lock_reason IS NULL OR char_length(lock_reason) <= 100),
 ADD CONSTRAINT ck_users__lock_together CHECK ((locked_until IS NULL) = (locked_at IS NULL));
CREATE INDEX ix_users__locked_until ON app.users (locked_until) WHERE locked_until IS NOT NULL;
-- ===== UP 2 =====
ALTER TABLE app.audit_log DROP CONSTRAINT ck_audit_log__entity_type;
ALTER TABLE app.audit_log ADD CONSTRAINT ck_audit_log__entity_type CHECK (entity_type IN ('USER','FREELANCER_PROFILE','ROLE_GRANT','CATALOG_SERVICE','PROPERTY_TYPE','DESIGN_STYLE','SPACE_TYPE','CITY','PROJECT','PROJECT_SERVICE','CHAT_MESSAGE','RATING','RETENTION_POLICY','PLATFORM_SETTINGS'));
-- ===== UP 3 =====
ALTER TABLE app.user_action_tokens ADD COLUMN max_attempts smallint NOT NULL DEFAULT 3, ADD CONSTRAINT ck_user_action_tokens__max_attempts CHECK (max_attempts BETWEEN 1 AND 10);
-- ===== UP 4 =====
ALTER TABLE app.refresh_tokens DROP CONSTRAINT ck_refresh_tokens__revoked_reason;
ALTER TABLE app.refresh_tokens ADD CONSTRAINT ck_refresh_tokens__revoked_reason CHECK (revoked_reason IS NULL OR revoked_reason IN ('ROTATED','LOGOUT','REUSE_DETECTED','PASSWORD_CHANGED','DEACTIVATED','ACCOUNT_DELETED','ADMIN','LOCKED'));
\timing off
reset role;
-- ===== constraint probes (each must fail except the last) =====
set role dsr_owner;
\set ON_ERROR_STOP off
insert into app.platform_settings(id,otp_template_ar,otp_template_en) values (2,'{code}','{code}');
insert into app.platform_settings(otp_template_ar,otp_template_en,otp_code_length) values ('{code}','{code}',3);
insert into app.platform_settings(otp_template_ar,otp_template_en,otp_code_length) values ('{code}','{code}',9);
insert into app.platform_settings(otp_template_ar,otp_template_en,wrong_tries_per_code) values ('{code}','{code}',0);
insert into app.platform_settings(otp_template_ar,otp_template_en,wrong_tries_per_code) values ('{code}','{code}',11);
insert into app.platform_settings(otp_template_ar,otp_template_en,lock_minutes) values ('{code}','{code}',43201);
insert into app.platform_settings(otp_template_ar,otp_template_en,failed_codes_before_lock) values ('{code}','{code}',0);
insert into app.platform_settings(otp_template_ar,otp_template_en,support_email) values ('{code}','{code}','@x');
insert into app.platform_settings(otp_template_ar,otp_template_en) values ('no placeholder','{code}');
update app.users set locked_until=now() where email='u1@x.com';
\echo ---- valid row follows (must succeed)
insert into app.platform_settings(otp_template_ar,otp_template_en) values ('رمزك {code}','Code {code}');
insert into app.platform_settings(otp_template_ar,otp_template_en) values ('{code}','{code}');
\echo ---- planner check
set enable_seqscan=off;
explain select id from app.users where locked_until is not null and locked_until > now();
explain select id from app.users where locked_until > now() order by locked_until limit 20;
explain select id from app.users where lock_reason is not null;
reset enable_seqscan;
-- ===== grants =====
\echo ---- grants
select grantee, string_agg(privilege_type, ',' order by privilege_type) from information_schema.table_privileges where table_schema='app' and table_name='platform_settings' and grantee like 'dsr_%' group by 1;
-- ===== DOWN 4..1 =====
\set ON_ERROR_STOP on
UPDATE app.refresh_tokens SET revoked_reason = 'ADMIN' WHERE revoked_reason = 'LOCKED';
ALTER TABLE app.refresh_tokens DROP CONSTRAINT ck_refresh_tokens__revoked_reason;
ALTER TABLE app.refresh_tokens ADD CONSTRAINT ck_refresh_tokens__revoked_reason CHECK (revoked_reason IS NULL OR revoked_reason IN ('ROTATED','LOGOUT','REUSE_DETECTED','PASSWORD_CHANGED','DEACTIVATED','ACCOUNT_DELETED','ADMIN'));
ALTER TABLE app.user_action_tokens DROP CONSTRAINT ck_user_action_tokens__max_attempts, DROP COLUMN max_attempts;
ALTER TABLE app.audit_log DROP CONSTRAINT ck_audit_log__entity_type;
ALTER TABLE app.audit_log ADD CONSTRAINT ck_audit_log__entity_type CHECK (entity_type IN ('USER','FREELANCER_PROFILE','ROLE_GRANT','CATALOG_SERVICE','PROPERTY_TYPE','DESIGN_STYLE','SPACE_TYPE','CITY','PROJECT','PROJECT_SERVICE','CHAT_MESSAGE','RATING','RETENTION_POLICY'));
DROP INDEX app.ix_users__locked_until;
ALTER TABLE app.users DROP CONSTRAINT ck_users__lock_together, DROP CONSTRAINT ck_users__lock_reason, DROP CONSTRAINT ck_users__failed_codes, DROP COLUMN locked_at, DROP COLUMN lock_reason, DROP COLUMN locked_until, DROP COLUMN consecutive_failed_codes;
DROP TABLE app.platform_settings;
\echo ---- DOWN OK
select count(*) as leftover from information_schema.columns where table_schema='app' and (column_name in ('locked_until','max_attempts'));
