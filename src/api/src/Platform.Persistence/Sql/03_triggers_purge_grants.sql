-- ERD v1.1 part 08 (3.1) and part 10 (3.6): triggers, purge procedure, grants. Role mapping:
--   platform_owner -> dsr_owner, platform_migrator -> dsr_migrator, platform_app -> dsr_app, platform_retention -> dsr_retention.

-- The retention exception shared by every protection trigger (DBA-1). All four conditions must hold:
-- DELETE, session user is a member of dsr_retention, the purge set the flag, the row is older than the policy period.
-- A missing policy row means refuse (fail closed).
CREATE FUNCTION app.retention_delete_allowed(p_ts timestamptz, p_policy text) RETURNS boolean
LANGUAGE sql STABLE
RETURN pg_has_role(session_user, 'dsr_retention', 'MEMBER')
   AND coalesce(current_setting('app.retention_purge', true), '') = 'on'
   AND coalesce(p_ts < now() - (SELECT retain_for FROM app.retention_policies WHERE policy_key = p_policy), false);

-- ===== Append-only (AUD-04, NFR-21) =====
-- TG_ARGV[0] = time column, TG_ARGV[1] = policy_key
CREATE FUNCTION app.tg_append_only() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'DELETE' AND app.retention_delete_allowed((to_jsonb(OLD) ->> TG_ARGV[0])::timestamptz, TG_ARGV[1]) THEN
        RETURN OLD;
    END IF;
    RAISE EXCEPTION 'app.%: % is not allowed on an append-only table', TG_TABLE_NAME, TG_OP
        USING ERRCODE = '42501';
END $$;

CREATE TRIGGER trg_service_status_history_append_only BEFORE UPDATE OR DELETE ON app.service_status_history
    FOR EACH ROW EXECUTE FUNCTION app.tg_append_only('occurred_at', 'PROJECT_CLOSED');
CREATE TRIGGER trg_assignment_history_append_only BEFORE UPDATE OR DELETE ON app.assignment_history
    FOR EACH ROW EXECUTE FUNCTION app.tg_append_only('occurred_at', 'PROJECT_CLOSED');
CREATE TRIGGER trg_audit_log_append_only BEFORE UPDATE OR DELETE ON app.audit_log
    FOR EACH ROW EXECUTE FUNCTION app.tg_append_only('occurred_at', 'AUDIT_LOG');
CREATE TRIGGER trg_security_events_append_only BEFORE UPDATE OR DELETE ON app.security_events
    FOR EACH ROW EXECUTE FUNCTION app.tg_append_only('occurred_at', 'SECURITY_EVENTS');

CREATE TRIGGER trg_service_status_history_no_truncate BEFORE TRUNCATE ON app.service_status_history
    FOR EACH STATEMENT EXECUTE FUNCTION app.tg_append_only();
CREATE TRIGGER trg_assignment_history_no_truncate BEFORE TRUNCATE ON app.assignment_history
    FOR EACH STATEMENT EXECUTE FUNCTION app.tg_append_only();
CREATE TRIGGER trg_audit_log_no_truncate BEFORE TRUNCATE ON app.audit_log
    FOR EACH STATEMENT EXECUTE FUNCTION app.tg_append_only();
CREATE TRIGGER trg_security_events_no_truncate BEFORE TRUNCATE ON app.security_events
    FOR EACH STATEMENT EXECUTE FUNCTION app.tg_append_only();

-- ===== Guarded immutability =====
CREATE FUNCTION app.tg_chat_messages_immutable() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        IF app.retention_delete_allowed(OLD.created_at, 'PROJECT_CLOSED') THEN
            RETURN OLD;
        END IF;
        RAISE EXCEPTION 'app.chat_messages: DELETE is not allowed' USING ERRCODE = '42501';
    END IF;
    -- UPDATE: only the hide columns, once, from visible to hidden
    IF (NEW.id, NEW.conversation_id, NEW.seq, NEW.sender_user_id, NEW.sender_role, NEW.body, NEW.created_at)
       IS DISTINCT FROM (OLD.id, OLD.conversation_id, OLD.seq, OLD.sender_user_id, OLD.sender_role, OLD.body, OLD.created_at)
       OR OLD.is_hidden OR NOT NEW.is_hidden THEN
        RAISE EXCEPTION 'app.chat_messages: only hiding a visible message is allowed' USING ERRCODE = '42501';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER trg_chat_messages_immutable BEFORE UPDATE OR DELETE ON app.chat_messages
    FOR EACH ROW EXECUTE FUNCTION app.tg_chat_messages_immutable();

CREATE FUNCTION app.tg_ratings_immutable() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        IF app.retention_delete_allowed(OLD.created_at, 'PROJECT_CLOSED') THEN
            RETURN OLD;
        END IF;
        RAISE EXCEPTION 'app.ratings: DELETE is not allowed' USING ERRCODE = '42501';
    END IF;
    IF (NEW.id, NEW.project_service_id, NEW.project_id, NEW.freelancer_id, NEW.client_id, NEW.stars, NEW.comment, NEW.created_at)
       IS DISTINCT FROM (OLD.id, OLD.project_service_id, OLD.project_id, OLD.freelancer_id, OLD.client_id, OLD.stars, OLD.comment, OLD.created_at)
       OR OLD.comment_hidden OR NOT NEW.comment_hidden THEN
        RAISE EXCEPTION 'app.ratings: only hiding a visible comment is allowed' USING ERRCODE = '42501';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER trg_ratings_immutable BEFORE UPDATE OR DELETE ON app.ratings
    FOR EACH ROW EXECUTE FUNCTION app.tg_ratings_immutable();

-- Nothing added, changed or removed once the round is not DRAFT (FR-47, DBA-11)
CREATE FUNCTION app.tg_deliverables_frozen() RETURNS trigger
LANGUAGE plpgsql AS $$
DECLARE v_status text;
BEGIN
    IF TG_OP = 'DELETE' AND app.retention_delete_allowed(OLD.created_at, 'PROJECT_CLOSED') THEN
        RETURN OLD;
    END IF;
    IF TG_OP IN ('UPDATE', 'DELETE') THEN
        SELECT status INTO v_status FROM app.delivery_rounds WHERE id = OLD.delivery_round_id;
        IF v_status IS DISTINCT FROM 'DRAFT' THEN
            RAISE EXCEPTION 'app.deliverables: the delivery round is not a draft' USING ERRCODE = '42501';
        END IF;
    END IF;
    IF TG_OP IN ('INSERT', 'UPDATE') THEN
        SELECT status INTO v_status FROM app.delivery_rounds WHERE id = NEW.delivery_round_id;
        IF v_status IS DISTINCT FROM 'DRAFT' THEN
            RAISE EXCEPTION 'app.deliverables: the delivery round is not a draft' USING ERRCODE = '42501';
        END IF;
    END IF;
    RETURN CASE WHEN TG_OP = 'DELETE' THEN OLD ELSE NEW END;
END $$;
CREATE TRIGGER trg_deliverables_frozen BEFORE INSERT OR UPDATE OR DELETE ON app.deliverables
    FOR EACH ROW EXECUTE FUNCTION app.tg_deliverables_frozen();

-- Catalog: code immutable; service_type immutable while used (FR-19)
CREATE FUNCTION app.tg_catalog_services_guard() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.code IS DISTINCT FROM OLD.code THEN
        RAISE EXCEPTION 'app.catalog_services: code is immutable' USING ERRCODE = '23514';
    END IF;
    IF NEW.service_type IS DISTINCT FROM OLD.service_type
       AND EXISTS (SELECT 1 FROM app.project_services WHERE catalog_service_id = OLD.id) THEN
        RAISE EXCEPTION 'app.catalog_services: service_type cannot change once the service is used' USING ERRCODE = '23514';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER trg_catalog_services_guard BEFORE UPDATE ON app.catalog_services
    FOR EACH ROW EXECUTE FUNCTION app.tg_catalog_services_guard();

CREATE FUNCTION app.tg_code_immutable() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.code IS DISTINCT FROM OLD.code THEN
        RAISE EXCEPTION 'app.%: code is immutable', TG_TABLE_NAME USING ERRCODE = '23514';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER trg_property_types_code_guard BEFORE UPDATE ON app.property_types FOR EACH ROW EXECUTE FUNCTION app.tg_code_immutable();
CREATE TRIGGER trg_design_styles_code_guard  BEFORE UPDATE ON app.design_styles  FOR EACH ROW EXECUTE FUNCTION app.tg_code_immutable();
CREATE TRIGGER trg_space_types_code_guard    BEFORE UPDATE ON app.space_types    FOR EACH ROW EXECUTE FUNCTION app.tg_code_immutable();
CREATE TRIGGER trg_cities_code_guard         BEFORE UPDATE ON app.cities         FOR EACH ROW EXECUTE FUNCTION app.tg_code_immutable();

-- ===== BR-01: a CLIENT never holds another active platform role (deferred, serialised per user) =====
CREATE FUNCTION app.tg_role_grants_client_exclusive() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    PERFORM 1 FROM app.users WHERE id = NEW.user_id FOR UPDATE;
    IF NEW.revoked_at IS NULL AND NEW.organization_id IS NULL AND EXISTS (
        SELECT 1 FROM app.role_grants g
        WHERE g.user_id = NEW.user_id AND g.revoked_at IS NULL AND g.organization_id IS NULL
          AND (g.role = 'CLIENT') <> (NEW.role = 'CLIENT')) THEN
        RAISE EXCEPTION 'BR-01: a client cannot hold another platform role' USING ERRCODE = '23514';
    END IF;
    RETURN NULL;
END $$;
CREATE CONSTRAINT TRIGGER trg_role_grants_client_exclusive AFTER INSERT OR UPDATE ON app.role_grants
    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION app.tg_role_grants_client_exclusive();

-- ===== BR-03: a freelancer keeps at least one work role (deferred, serialised per freelancer) =====
CREATE FUNCTION app.tg_freelancer_work_roles_min_one() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    PERFORM 1 FROM app.freelancer_profiles WHERE user_id = OLD.freelancer_id FOR UPDATE;
    IF FOUND AND NOT EXISTS (SELECT 1 FROM app.freelancer_work_roles WHERE freelancer_id = OLD.freelancer_id) THEN
        RAISE EXCEPTION 'BR-03: a freelancer needs at least one work role' USING ERRCODE = '23514';
    END IF;
    RETURN NULL;
END $$;
CREATE CONSTRAINT TRIGGER trg_freelancer_work_roles_min_one AFTER DELETE ON app.freelancer_work_roles
    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION app.tg_freelancer_work_roles_min_one();

-- ===== Project purge (ERD 3.6). SECURITY INVOKER: only dsr_retention can succeed. =====
CREATE FUNCTION app.purge_project(p_project_id uuid) RETURNS void
LANGUAGE plpgsql SECURITY INVOKER AS $$
DECLARE
    v_closed timestamptz;
    v_status text;
    v_keep interval;
BEGIN
    SELECT retain_for INTO v_keep FROM app.retention_policies WHERE policy_key = 'PROJECT_CLOSED';
    SELECT closed_at, status INTO v_closed, v_status FROM app.projects WHERE id = p_project_id;
    IF v_keep IS NULL OR v_closed IS NULL OR v_status NOT IN ('COMPLETED','CANCELLED') OR v_closed >= now() - v_keep THEN
        RAISE EXCEPTION 'purge_project: project % is not purgeable', p_project_id USING ERRCODE = '42501';
    END IF;
    PERFORM set_config('app.retention_purge', 'on', true);   -- SET LOCAL

    DELETE FROM app.notifications WHERE project_id = p_project_id
        OR project_service_id IN (SELECT id FROM app.project_services WHERE project_id = p_project_id);
    DELETE FROM app.ratings WHERE project_id = p_project_id;
    DELETE FROM app.chat_message_attachments WHERE message_id IN
        (SELECT m.id FROM app.chat_messages m JOIN app.conversations c ON c.id = m.conversation_id WHERE c.project_id = p_project_id);
    DELETE FROM app.chat_read_markers WHERE conversation_id IN (SELECT id FROM app.conversations WHERE project_id = p_project_id);
    DELETE FROM app.chat_messages WHERE conversation_id IN (SELECT id FROM app.conversations WHERE project_id = p_project_id);
    DELETE FROM app.conversations WHERE project_id = p_project_id;
    DELETE FROM app.deliverables WHERE project_service_id IN (SELECT id FROM app.project_services WHERE project_id = p_project_id);
    DELETE FROM app.delivery_rounds WHERE project_service_id IN (SELECT id FROM app.project_services WHERE project_id = p_project_id);
    DELETE FROM app.info_request_attachments WHERE info_request_id IN
        (SELECT r.id FROM app.service_info_requests r JOIN app.project_services s ON s.id = r.project_service_id WHERE s.project_id = p_project_id);
    DELETE FROM app.service_info_requests WHERE project_service_id IN (SELECT id FROM app.project_services WHERE project_id = p_project_id);
    DELETE FROM app.service_reminders WHERE project_service_id IN (SELECT id FROM app.project_services WHERE project_id = p_project_id);
    DELETE FROM app.assignment_history WHERE project_id = p_project_id;
    UPDATE app.project_services SET current_assignment_id = NULL, current_freelancer_id = NULL, linked_design_service_id = NULL
        WHERE project_id = p_project_id;
    DELETE FROM app.service_status_history WHERE project_id = p_project_id;
    DELETE FROM app.service_assignments WHERE project_id = p_project_id;
    DELETE FROM app.project_references WHERE project_id = p_project_id;
    DELETE FROM app.project_spaces WHERE project_id = p_project_id;
    DELETE FROM app.project_styles WHERE project_id = p_project_id;
    DELETE FROM app.audit_log WHERE project_id = p_project_id;
    DELETE FROM app.project_services WHERE project_id = p_project_id;
    DELETE FROM app.files WHERE project_id = p_project_id;
    DELETE FROM app.projects WHERE id = p_project_id;
END $$;

-- ===== Grants (ERD 3.1(c)) =====
REVOKE UPDATE, DELETE, TRUNCATE ON app.service_status_history, app.assignment_history, app.audit_log, app.security_events FROM dsr_app;
REVOKE INSERT, UPDATE, DELETE ON app.retention_policies FROM dsr_app;

GRANT SELECT ON ALL TABLES IN SCHEMA app TO dsr_retention;   -- repeat in every migration that adds a table
GRANT DELETE ON
    app.projects, app.project_spaces, app.project_styles, app.project_references, app.project_services,
    app.draft_purge_notices, app.service_reminders, app.service_status_history, app.service_info_requests,
    app.info_request_attachments, app.service_assignments, app.assignment_history, app.delivery_rounds,
    app.deliverables, app.files, app.conversations, app.chat_messages, app.chat_message_attachments,
    app.chat_read_markers, app.ratings, app.notifications, app.audit_log, app.security_events,
    app.otp_requests, app.refresh_tokens, app.user_action_tokens, app.user_devices, app.external_logins,
    app.notification_preferences, app.outbox_messages, app.notification_dispatches
    TO dsr_retention;
GRANT UPDATE (current_assignment_id, current_freelancer_id, linked_design_service_id) ON app.project_services TO dsr_retention;
GRANT UPDATE (full_name, user_name, normalized_user_name, email, normalized_email, mobile_e164,
              password_hash, security_stamp, status, status_changed_at, anonymized_at) ON app.users TO dsr_retention;
GRANT UPDATE (district, address_text, location_lat, location_lng) ON app.projects TO dsr_retention;
GRANT UPDATE (ip) ON app.consents TO dsr_retention;
GRANT UPDATE (storage_deleted_at, delete_requested_at) ON app.files TO dsr_retention;
GRANT INSERT ON app.audit_log, app.security_events TO dsr_retention;
