\set ON_ERROR_STOP on
set role dsr_owner;
CREATE TABLE app.platform_settings (
 id smallint NOT NULL DEFAULT 1, sms_provider text NOT NULL DEFAULT 'Dev', sms_sender_name text NOT NULL DEFAULT '',
 otp_template_ar text NOT NULL, otp_template_en text NOT NULL, otp_code_length integer NOT NULL DEFAULT 6,
 wrong_tries_per_code integer NOT NULL DEFAULT 3, failed_codes_before_lock integer NOT NULL DEFAULT 3, lock_minutes integer NOT NULL DEFAULT 1440,
 support_email text NOT NULL DEFAULT 'support@masar-tech.io', updated_at timestamptz NOT NULL DEFAULT now(), updated_by uuid NULL,
 CONSTRAINT pk_platform_settings PRIMARY KEY (id), CONSTRAINT ck_platform_settings__single_row CHECK (id = 1));
GRANT SELECT, INSERT, UPDATE ON app.platform_settings TO dsr_app;
GRANT SELECT ON app.platform_settings TO dsr_retention;
reset role;
\echo ---- check-grants (as admin; connection limit finding is the local role limit 120, not p11)
\i C:/Users/khaled/Desktop/internal design/infra/db/check-grants.sql
-- simulate missing grant
set role dsr_owner;
revoke insert on app.platform_settings from dsr_app;
reset role;
\i C:/Users/khaled/Desktop/internal design/infra/db/check-grants.sql
