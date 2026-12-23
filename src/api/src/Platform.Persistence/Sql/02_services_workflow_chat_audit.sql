-- ERD v1.1 parts 05-07: files, services, assignments, history, deliverables, chat, ratings, outbox, audit, retention.

CREATE TABLE app.files (
    id uuid NOT NULL,
    storage_key varchar(300) NOT NULL,
    original_name varchar(255) NOT NULL,
    content_type varchar(127) NOT NULL,
    size_bytes bigint NOT NULL,
    sha256 bytea,
    purpose text NOT NULL,
    project_id uuid,
    uploaded_by uuid NOT NULL,
    upload_completed_at timestamptz,
    scan_status text NOT NULL DEFAULT 'PENDING_SCAN',
    scanned_at timestamptz,
    scan_engine varchar(64),
    attached_at timestamptz,
    storage_deleted_at timestamptz,
    delete_requested_at timestamptz,
    created_at timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT pk_files PRIMARY KEY (id),
    CONSTRAINT fk_files__project FOREIGN KEY (project_id) REFERENCES app.projects (id) ON DELETE SET NULL,
    CONSTRAINT fk_files__uploader FOREIGN KEY (uploaded_by) REFERENCES app.users (id),
    CONSTRAINT ck_files__size CHECK (size_bytes > 0 AND size_bytes <= 104857600),
    CONSTRAINT ck_files__sha256 CHECK (sha256 IS NULL OR octet_length(sha256) = 32),
    CONSTRAINT ck_files__purpose CHECK (purpose IN ('PROJECT_REFERENCE','CLIENT_DESIGN','DELIVERABLE','CHAT_ATTACHMENT','INFO_REPLY')),
    CONSTRAINT ck_files__scan_status CHECK (scan_status IN ('PENDING_SCAN','CLEAN','INFECTED')),
    CONSTRAINT ck_files__scan_done CHECK (scan_status = 'PENDING_SCAN' OR scanned_at IS NOT NULL)
);
CREATE UNIQUE INDEX uq_files__storage_key ON app.files (storage_key);
CREATE INDEX ix_files__scan_queue ON app.files (created_at) WHERE scan_status = 'PENDING_SCAN' AND upload_completed_at IS NOT NULL;
CREATE INDEX ix_files__orphans ON app.files (created_at) WHERE attached_at IS NULL AND storage_deleted_at IS NULL;
CREATE INDEX ix_files__delete_requested ON app.files (delete_requested_at) WHERE delete_requested_at IS NOT NULL AND storage_deleted_at IS NULL;
CREATE INDEX ix_files__project ON app.files (project_id);
CREATE INDEX ix_files__uploader ON app.files (uploaded_by, created_at DESC);
CREATE INDEX ix_files__sha256_infected ON app.files (sha256) WHERE scan_status = 'INFECTED';

CREATE TABLE app.project_services (
    id uuid NOT NULL,
    project_id uuid NOT NULL,
    service_no smallint NOT NULL,
    reference varchar(24) NOT NULL,
    catalog_service_id uuid NOT NULL,
    service_type text NOT NULL,
    status text NOT NULL DEFAULT 'DRAFT',
    resume_status text,
    awaiting_return_status text,
    status_changed_at timestamptz NOT NULL DEFAULT now(),
    revisions_used smallint NOT NULL DEFAULT 0,
    revisions_allowed smallint NOT NULL DEFAULT 3,
    current_freelancer_id uuid,
    current_assignment_id uuid,
    is_handover_offer boolean NOT NULL DEFAULT false,
    linked_design_service_id uuid,
    linked_design_type text GENERATED ALWAYS AS (CASE WHEN linked_design_service_id IS NOT NULL THEN 'DESIGN' END) STORED,
    client_note text,
    submitted_at timestamptz,
    started_at timestamptz,
    completed_at timestamptz,
    cancelled_at timestamptz,
    CONSTRAINT pk_project_services PRIMARY KEY (id),
    CONSTRAINT fk_project_services__project FOREIGN KEY (project_id) REFERENCES app.projects (id) ON DELETE CASCADE,
    CONSTRAINT fk_project_services__catalog FOREIGN KEY (catalog_service_id) REFERENCES app.catalog_services (id),
    CONSTRAINT fk_project_services__freelancer FOREIGN KEY (current_freelancer_id) REFERENCES app.users (id),
    CONSTRAINT uq_project_services__id_project UNIQUE (id, project_id),
    CONSTRAINT uq_project_services__id_project_type UNIQUE (id, project_id, service_type),
    CONSTRAINT fk_project_services__linked_design FOREIGN KEY (linked_design_service_id, project_id, linked_design_type)
        REFERENCES app.project_services (id, project_id, service_type) ON DELETE RESTRICT,
    CONSTRAINT ck_project_services__service_no CHECK (service_no BETWEEN 1 AND 99),
    CONSTRAINT ck_project_services__service_type CHECK (service_type IN ('DESIGN','IMPLEMENTATION')),
    CONSTRAINT ck_project_services__status CHECK (status IN ('DRAFT','WAITING_FOR_DESIGN','SUBMITTED','PENDING_ACCEPTANCE','PENDING_CLIENT_APPROVAL','IN_PROGRESS','AWAITING_CLIENT','DELIVERED','REVISION','ON_HOLD','COMPLETED','CANCELLED')),
    CONSTRAINT ck_project_services__resume_status CHECK (resume_status IS NULL OR resume_status IN ('IN_PROGRESS','AWAITING_CLIENT','DELIVERED','REVISION')),
    CONSTRAINT ck_project_services__awaiting_return_status CHECK (awaiting_return_status IS NULL OR awaiting_return_status IN ('IN_PROGRESS','REVISION')),
    CONSTRAINT ck_project_services__client_note CHECK (client_note IS NULL OR char_length(client_note) <= 2000),
    CONSTRAINT ck_project_services__current_pair CHECK ((current_assignment_id IS NULL) = (current_freelancer_id IS NULL)),
    CONSTRAINT ck_project_services__link_only_impl CHECK (linked_design_service_id IS NULL OR service_type = 'IMPLEMENTATION'),
    CONSTRAINT ck_project_services__handover_only_impl CHECK (NOT is_handover_offer OR service_type = 'IMPLEMENTATION'),
    CONSTRAINT ck_project_services__pca_is_handover CHECK (status <> 'PENDING_CLIENT_APPROVAL' OR is_handover_offer),
    CONSTRAINT ck_project_services__revisions CHECK (revisions_used >= 0 AND revisions_allowed >= 0 AND revisions_used <= revisions_allowed),
    CONSTRAINT ck_project_services__resume CHECK ((status = 'ON_HOLD') = (resume_status IS NOT NULL)),
    CONSTRAINT ck_project_services__awaiting_return CHECK ((awaiting_return_status IS NULL OR status IN ('AWAITING_CLIENT','ON_HOLD')) AND (status <> 'AWAITING_CLIENT' OR awaiting_return_status IS NOT NULL)),
    CONSTRAINT ck_project_services__no_freelancer CHECK (status NOT IN ('DRAFT','WAITING_FOR_DESIGN','SUBMITTED') OR (current_freelancer_id IS NULL AND current_assignment_id IS NULL)),
    CONSTRAINT ck_project_services__has_freelancer CHECK (status NOT IN ('PENDING_ACCEPTANCE','PENDING_CLIENT_APPROVAL','IN_PROGRESS','AWAITING_CLIENT','DELIVERED','REVISION','ON_HOLD','COMPLETED') OR current_freelancer_id IS NOT NULL),
    CONSTRAINT ck_project_services__final_dates CHECK ((status = 'COMPLETED') = (completed_at IS NOT NULL) AND (status = 'CANCELLED') = (cancelled_at IS NOT NULL)),
    CONSTRAINT ck_project_services__waiting_linked CHECK (status <> 'WAITING_FOR_DESIGN' OR linked_design_service_id IS NOT NULL)
) WITH (fillfactor = 90);
CREATE UNIQUE INDEX uq_project_services__reference ON app.project_services (reference);
CREATE UNIQUE INDEX uq_project_services__project_no ON app.project_services (project_id, service_no);
CREATE UNIQUE INDEX uq_project_services__project_catalog ON app.project_services (project_id, catalog_service_id) WHERE status <> 'CANCELLED';
CREATE INDEX ix_project_services__current_assignment ON app.project_services (current_assignment_id) WHERE current_assignment_id IS NOT NULL;
CREATE INDEX ix_project_services__queue ON app.project_services (status_changed_at) WHERE status = 'SUBMITTED';
CREATE INDEX ix_project_services__pending_offers ON app.project_services (status_changed_at) WHERE status = 'PENDING_ACCEPTANCE';
CREATE INDEX ix_project_services__client_wait ON app.project_services (status_changed_at) WHERE status IN ('DELIVERED','AWAITING_CLIENT','PENDING_CLIENT_APPROVAL');
CREATE INDEX ix_project_services__on_hold ON app.project_services (status_changed_at) WHERE status = 'ON_HOLD';
CREATE INDEX ix_project_services__revision_limit ON app.project_services (project_id) WHERE revisions_used >= revisions_allowed AND status NOT IN ('COMPLETED','CANCELLED');
CREATE INDEX ix_project_services__freelancer_status ON app.project_services (current_freelancer_id, status) WHERE current_freelancer_id IS NOT NULL;
CREATE INDEX ix_project_services__status ON app.project_services (status, catalog_service_id);
CREATE INDEX ix_project_services__catalog ON app.project_services (catalog_service_id);
CREATE INDEX ix_project_services__linked_design ON app.project_services (linked_design_service_id) WHERE linked_design_service_id IS NOT NULL;

CREATE TABLE app.project_references (
    id uuid NOT NULL,
    project_id uuid NOT NULL,
    purpose text NOT NULL DEFAULT 'GENERAL',
    project_service_id uuid,
    kind text NOT NULL,
    file_id uuid,
    url varchar(2048),
    title varchar(200),
    note varchar(1000),
    sort_order smallint NOT NULL DEFAULT 0,
    CONSTRAINT pk_project_references PRIMARY KEY (id),
    CONSTRAINT fk_project_references__project FOREIGN KEY (project_id) REFERENCES app.projects (id) ON DELETE CASCADE,
    CONSTRAINT fk_project_references__service FOREIGN KEY (project_service_id) REFERENCES app.project_services (id) ON DELETE CASCADE,
    CONSTRAINT fk_project_references__file FOREIGN KEY (file_id) REFERENCES app.files (id),
    CONSTRAINT ck_project_references__purpose_values CHECK (purpose IN ('GENERAL','CLIENT_DESIGN')),
    CONSTRAINT ck_project_references__kind_values CHECK (kind IN ('FILE','LINK')),
    CONSTRAINT ck_project_references__url CHECK (url IS NULL OR url ~ '^https://'),
    CONSTRAINT ck_project_references__sort_order CHECK (sort_order >= 0),
    CONSTRAINT ck_project_references__kind CHECK ((kind = 'FILE' AND file_id IS NOT NULL AND url IS NULL) OR (kind = 'LINK' AND url IS NOT NULL AND file_id IS NULL)),
    CONSTRAINT ck_project_references__purpose CHECK ((purpose = 'CLIENT_DESIGN') = (project_service_id IS NOT NULL))
);
CREATE INDEX ix_project_references__project ON app.project_references (project_id, sort_order);
CREATE INDEX ix_project_references__service ON app.project_references (project_service_id) WHERE project_service_id IS NOT NULL;
CREATE INDEX ix_project_references__file ON app.project_references (file_id);

CREATE TABLE app.service_assignments (
    id uuid NOT NULL,
    project_service_id uuid NOT NULL,
    project_id uuid NOT NULL,
    freelancer_id uuid NOT NULL,
    assignment_type text NOT NULL,
    previous_freelancer_id uuid,
    offered_by uuid,
    offered_at timestamptz NOT NULL DEFAULT now(),
    state text NOT NULL DEFAULT 'OFFERED',
    responded_at timestamptz,
    decline_reason text,
    client_responded_at timestamptz,
    client_decline_reason text,
    ended_at timestamptz,
    end_reason text,
    last_reminder_at timestamptz,
    CONSTRAINT pk_service_assignments PRIMARY KEY (id),
    CONSTRAINT fk_service_assignments__service FOREIGN KEY (project_service_id, project_id) REFERENCES app.project_services (id, project_id),
    CONSTRAINT fk_service_assignments__freelancer FOREIGN KEY (freelancer_id) REFERENCES app.users (id),
    CONSTRAINT fk_service_assignments__previous_freelancer FOREIGN KEY (previous_freelancer_id) REFERENCES app.users (id),
    CONSTRAINT fk_service_assignments__offered_by FOREIGN KEY (offered_by) REFERENCES app.users (id),
    CONSTRAINT uq_service_assignments__id_service UNIQUE (id, project_service_id),
    CONSTRAINT uq_service_assignments__id_service_freelancer UNIQUE (id, project_service_id, freelancer_id),
    CONSTRAINT ck_service_assignments__type CHECK (assignment_type IN ('ADMIN_ASSIGNMENT','HANDOVER_OFFER','REASSIGNMENT')),
    CONSTRAINT ck_service_assignments__state CHECK (state IN ('OFFERED','AWAITING_CLIENT_APPROVAL','ACTIVE','COMPLETED','DECLINED','CLIENT_DECLINED','WITHDRAWN')),
    CONSTRAINT ck_service_assignments__end_reason CHECK (end_reason IS NULL OR end_reason IN ('REASSIGNED','SERVICE_CANCELLED','SERVICE_COMPLETED','DECLINED','CLIENT_DECLINED')),
    CONSTRAINT ck_service_assignments__reason_lengths CHECK ((decline_reason IS NULL OR char_length(decline_reason) <= 1000) AND (client_decline_reason IS NULL OR char_length(client_decline_reason) <= 1000)),
    CONSTRAINT ck_service_assignments__handover_state CHECK (state <> 'AWAITING_CLIENT_APPROVAL' OR assignment_type = 'HANDOVER_OFFER'),
    CONSTRAINT ck_service_assignments__declined CHECK ((state <> 'DECLINED' OR (decline_reason IS NOT NULL AND responded_at IS NOT NULL)) AND (state <> 'CLIENT_DECLINED' OR (client_decline_reason IS NOT NULL AND client_responded_at IS NOT NULL))),
    CONSTRAINT ck_service_assignments__ended CHECK ((state IN ('COMPLETED','DECLINED','CLIENT_DECLINED','WITHDRAWN')) = (ended_at IS NOT NULL))
);
CREATE UNIQUE INDEX uq_service_assignments__one_open ON app.service_assignments (project_service_id) WHERE state IN ('OFFERED','AWAITING_CLIENT_APPROVAL','ACTIVE');
CREATE INDEX ix_service_assignments__freelancer_state ON app.service_assignments (freelancer_id, state);
CREATE INDEX ix_service_assignments__freelancer_project_all ON app.service_assignments (freelancer_id, project_id) INCLUDE (state);
CREATE INDEX ix_service_assignments__project ON app.service_assignments (project_id);
CREATE INDEX ix_service_assignments__project_declines ON app.service_assignments (project_id, freelancer_id) WHERE state IN ('DECLINED','CLIENT_DECLINED');
CREATE INDEX ix_service_assignments__service ON app.service_assignments (project_service_id, offered_at);
CREATE INDEX ix_service_assignments__offer_reminder ON app.service_assignments (offered_at) WHERE state = 'OFFERED';
CREATE INDEX ix_service_assignments__previous_freelancer ON app.service_assignments (previous_freelancer_id) WHERE previous_freelancer_id IS NOT NULL;
CREATE INDEX ix_service_assignments__offered_by ON app.service_assignments (offered_by) WHERE offered_by IS NOT NULL;

-- project_services.current_assignment_id: composite FK, deferred, MATCH SIMPLE (ERD 3.9, DBA-6)
ALTER TABLE app.project_services ADD CONSTRAINT fk_project_services__current_assignment
    FOREIGN KEY (current_assignment_id, id, current_freelancer_id) REFERENCES app.service_assignments (id, project_service_id, freelancer_id)
    ON DELETE RESTRICT DEFERRABLE INITIALLY DEFERRED;

-- ===== History (append-only) =====
CREATE TABLE app.service_status_history (
    id uuid NOT NULL,
    seq bigint GENERATED ALWAYS AS IDENTITY,
    project_service_id uuid NOT NULL,
    project_id uuid NOT NULL,
    transition_code text NOT NULL,
    from_status text,
    to_status text NOT NULL,
    actor_type text NOT NULL,
    actor_user_id uuid,
    actor_role text,
    freelancer_id uuid,
    assignment_id uuid,
    reason text,
    trigger_event varchar(200),
    triggered_by_service_id uuid,
    revisions_used smallint NOT NULL,
    correlation_id varchar(64),
    occurred_at timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT pk_service_status_history PRIMARY KEY (id),
    CONSTRAINT uq_ssh__seq UNIQUE (seq),
    CONSTRAINT fk_ssh__service FOREIGN KEY (project_service_id, project_id) REFERENCES app.project_services (id, project_id),
    CONSTRAINT fk_ssh__actor FOREIGN KEY (actor_user_id) REFERENCES app.users (id),
    CONSTRAINT fk_ssh__freelancer FOREIGN KEY (freelancer_id) REFERENCES app.users (id),
    CONSTRAINT fk_ssh__assignment FOREIGN KEY (assignment_id) REFERENCES app.service_assignments (id),
    CONSTRAINT fk_ssh__triggered_by FOREIGN KEY (triggered_by_service_id) REFERENCES app.project_services (id),
    CONSTRAINT ck_ssh__transition CHECK (transition_code ~ '^T-(0[1-9]|1[0-9]|2[0-2])$'),
    CONSTRAINT ck_ssh__from_status CHECK (from_status IS NULL OR from_status IN ('WAITING_FOR_DESIGN','SUBMITTED','PENDING_ACCEPTANCE','PENDING_CLIENT_APPROVAL','IN_PROGRESS','AWAITING_CLIENT','DELIVERED','REVISION','ON_HOLD','COMPLETED','CANCELLED')),
    CONSTRAINT ck_ssh__to_status CHECK (to_status IN ('WAITING_FOR_DESIGN','SUBMITTED','PENDING_ACCEPTANCE','PENDING_CLIENT_APPROVAL','IN_PROGRESS','AWAITING_CLIENT','DELIVERED','REVISION','ON_HOLD','COMPLETED','CANCELLED')),
    CONSTRAINT ck_ssh__actor_type CHECK (actor_type IN ('USER','SYSTEM')),
    CONSTRAINT ck_ssh__actor_role CHECK (actor_role IS NULL OR actor_role IN ('CLIENT','FREELANCER','ADMIN')),
    CONSTRAINT ck_ssh__reason CHECK (reason IS NULL OR char_length(reason) <= 2000),
    CONSTRAINT ck_service_status_history__actor CHECK ((actor_type = 'SYSTEM' AND actor_user_id IS NULL AND actor_role IS NULL) OR (actor_type = 'USER' AND actor_user_id IS NOT NULL AND actor_role IS NOT NULL)),
    CONSTRAINT ck_service_status_history__system_trigger CHECK (actor_type <> 'SYSTEM' OR trigger_event IS NOT NULL)
);
CREATE INDEX ix_ssh__service_seq ON app.service_status_history (project_service_id, seq);
CREATE INDEX ix_ssh__project_seq ON app.service_status_history (project_id, seq);
CREATE INDEX ix_ssh__actor_time ON app.service_status_history (actor_user_id, occurred_at DESC) WHERE actor_user_id IS NOT NULL;
CREATE INDEX ix_ssh__freelancer ON app.service_status_history (freelancer_id, project_service_id) WHERE freelancer_id IS NOT NULL;
CREATE INDEX ix_ssh__assignment ON app.service_status_history (assignment_id) WHERE assignment_id IS NOT NULL;
CREATE INDEX ix_ssh__triggered_by ON app.service_status_history (triggered_by_service_id) WHERE triggered_by_service_id IS NOT NULL;

CREATE TABLE app.assignment_history (
    id uuid NOT NULL,
    seq bigint GENERATED ALWAYS AS IDENTITY,
    assignment_id uuid NOT NULL,
    project_service_id uuid NOT NULL,
    project_id uuid NOT NULL,
    event_type text NOT NULL,
    assignment_type text NOT NULL,
    from_freelancer_id uuid,
    to_freelancer_id uuid NOT NULL,
    actor_type text NOT NULL,
    actor_user_id uuid,
    actor_role text,
    reason text,
    trigger_event varchar(200),
    status_history_id uuid,
    correlation_id varchar(64),
    occurred_at timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT pk_assignment_history PRIMARY KEY (id),
    CONSTRAINT uq_ah__seq UNIQUE (seq),
    CONSTRAINT fk_ah__assignment FOREIGN KEY (assignment_id, project_service_id) REFERENCES app.service_assignments (id, project_service_id),
    CONSTRAINT fk_ah__service FOREIGN KEY (project_service_id, project_id) REFERENCES app.project_services (id, project_id),
    CONSTRAINT fk_ah__from_freelancer FOREIGN KEY (from_freelancer_id) REFERENCES app.users (id),
    CONSTRAINT fk_ah__to_freelancer FOREIGN KEY (to_freelancer_id) REFERENCES app.users (id),
    CONSTRAINT fk_ah__actor FOREIGN KEY (actor_user_id) REFERENCES app.users (id),
    CONSTRAINT fk_ah__status_history FOREIGN KEY (status_history_id) REFERENCES app.service_status_history (id),
    CONSTRAINT ck_ah__event_type CHECK (event_type IN ('OFFERED','ACCEPTED','DECLINED','CLIENT_APPROVED','CLIENT_DECLINED','WITHDRAWN','COMPLETED')),
    CONSTRAINT ck_ah__assignment_type CHECK (assignment_type IN ('ADMIN_ASSIGNMENT','HANDOVER_OFFER','REASSIGNMENT')),
    CONSTRAINT ck_ah__actor_type CHECK (actor_type IN ('USER','SYSTEM')),
    CONSTRAINT ck_ah__actor_role CHECK (actor_role IS NULL OR actor_role IN ('CLIENT','FREELANCER','ADMIN')),
    CONSTRAINT ck_assignment_history__actor CHECK ((actor_type = 'SYSTEM' AND actor_user_id IS NULL AND actor_role IS NULL) OR (actor_type = 'USER' AND actor_user_id IS NOT NULL AND actor_role IS NOT NULL))
);
CREATE INDEX ix_ah__service_seq ON app.assignment_history (project_service_id, seq);
CREATE INDEX ix_ah__assignment ON app.assignment_history (assignment_id);
CREATE INDEX ix_ah__to_freelancer ON app.assignment_history (to_freelancer_id, occurred_at DESC);
CREATE INDEX ix_ah__project ON app.assignment_history (project_id);
CREATE INDEX ix_ah__status_history ON app.assignment_history (status_history_id) WHERE status_history_id IS NOT NULL;
CREATE INDEX ix_ah__from_freelancer ON app.assignment_history (from_freelancer_id) WHERE from_freelancer_id IS NOT NULL;
CREATE INDEX ix_ah__actor ON app.assignment_history (actor_user_id) WHERE actor_user_id IS NOT NULL;

-- ===== Workflow side tables =====
CREATE TABLE app.service_reminders (
    project_service_id uuid NOT NULL,
    kind text NOT NULL,
    last_sent_at timestamptz NOT NULL,
    CONSTRAINT pk_service_reminders PRIMARY KEY (project_service_id, kind),
    CONSTRAINT fk_service_reminders__service FOREIGN KEY (project_service_id) REFERENCES app.project_services (id) ON DELETE CASCADE,
    CONSTRAINT ck_service_reminders__kind CHECK (kind IN ('CLIENT_RESPONSE'))
);

CREATE TABLE app.service_info_requests (
    id uuid NOT NULL,
    project_service_id uuid NOT NULL,
    asked_by uuid NOT NULL,
    question text NOT NULL,
    asked_at timestamptz NOT NULL DEFAULT now(),
    status text NOT NULL DEFAULT 'OPEN',
    answer text,
    answered_by uuid,
    answered_at timestamptz,
    CONSTRAINT pk_service_info_requests PRIMARY KEY (id),
    CONSTRAINT fk_service_info_requests__service FOREIGN KEY (project_service_id) REFERENCES app.project_services (id),
    CONSTRAINT fk_service_info_requests__asked_by FOREIGN KEY (asked_by) REFERENCES app.users (id),
    CONSTRAINT fk_service_info_requests__answered_by FOREIGN KEY (answered_by) REFERENCES app.users (id),
    CONSTRAINT ck_service_info_requests__status CHECK (status IN ('OPEN','ANSWERED','CLOSED')),
    CONSTRAINT ck_service_info_requests__lengths CHECK (char_length(question) <= 2000 AND (answer IS NULL OR char_length(answer) <= 5000)),
    CONSTRAINT ck_service_info_requests__answered CHECK ((status = 'ANSWERED') = (answer IS NOT NULL AND answered_at IS NOT NULL))
);
CREATE UNIQUE INDEX uq_service_info_requests__one_open ON app.service_info_requests (project_service_id) WHERE status = 'OPEN';
CREATE INDEX ix_service_info_requests__service ON app.service_info_requests (project_service_id, asked_at);
CREATE INDEX ix_service_info_requests__asked_by ON app.service_info_requests (asked_by);
CREATE INDEX ix_service_info_requests__answered_by ON app.service_info_requests (answered_by) WHERE answered_by IS NOT NULL;

CREATE TABLE app.info_request_attachments (
    info_request_id uuid NOT NULL,
    file_id uuid NOT NULL,
    CONSTRAINT pk_info_request_attachments PRIMARY KEY (info_request_id, file_id),
    CONSTRAINT fk_info_request_attachments__request FOREIGN KEY (info_request_id) REFERENCES app.service_info_requests (id) ON DELETE CASCADE,
    CONSTRAINT fk_info_request_attachments__file FOREIGN KEY (file_id) REFERENCES app.files (id)
);
CREATE INDEX ix_info_request_attachments__file ON app.info_request_attachments (file_id);

-- ===== Deliverables =====
CREATE TABLE app.delivery_rounds (
    id uuid NOT NULL,
    project_service_id uuid NOT NULL,
    round_no smallint NOT NULL,
    status text NOT NULL DEFAULT 'DRAFT',
    freelancer_id uuid NOT NULL,
    delivery_note text,
    delivered_at timestamptz,
    delivered_by uuid,
    reviewed_at timestamptz,
    reviewed_by uuid,
    revision_comment text,
    revision_no smallint,
    CONSTRAINT pk_delivery_rounds PRIMARY KEY (id),
    CONSTRAINT fk_delivery_rounds__service FOREIGN KEY (project_service_id) REFERENCES app.project_services (id),
    CONSTRAINT fk_delivery_rounds__freelancer FOREIGN KEY (freelancer_id) REFERENCES app.users (id),
    CONSTRAINT fk_delivery_rounds__delivered_by FOREIGN KEY (delivered_by) REFERENCES app.users (id),
    CONSTRAINT fk_delivery_rounds__reviewed_by FOREIGN KEY (reviewed_by) REFERENCES app.users (id),
    CONSTRAINT uq_delivery_rounds__service_round UNIQUE (project_service_id, round_no),
    CONSTRAINT uq_delivery_rounds__id_service UNIQUE (id, project_service_id),
    CONSTRAINT ck_delivery_rounds__status CHECK (status IN ('DRAFT','DELIVERED','ACCEPTED','REVISION_REQUESTED')),
    CONSTRAINT ck_delivery_rounds__lengths CHECK ((delivery_note IS NULL OR char_length(delivery_note) <= 2000) AND (revision_comment IS NULL OR char_length(revision_comment) <= 5000)),
    CONSTRAINT ck_delivery_rounds__positive CHECK (round_no > 0 AND (revision_no IS NULL OR revision_no > 0)),
    CONSTRAINT ck_delivery_rounds__delivered CHECK (status = 'DRAFT' OR (delivered_at IS NOT NULL AND delivered_by IS NOT NULL)),
    CONSTRAINT ck_delivery_rounds__revision CHECK ((status = 'REVISION_REQUESTED') = (revision_comment IS NOT NULL AND revision_no IS NOT NULL))
);
CREATE UNIQUE INDEX uq_delivery_rounds__one_draft ON app.delivery_rounds (project_service_id) WHERE status = 'DRAFT';
CREATE INDEX ix_delivery_rounds__freelancer ON app.delivery_rounds (freelancer_id);
CREATE INDEX ix_delivery_rounds__delivered_by ON app.delivery_rounds (delivered_by) WHERE delivered_by IS NOT NULL;
CREATE INDEX ix_delivery_rounds__reviewed_by ON app.delivery_rounds (reviewed_by) WHERE reviewed_by IS NOT NULL;

CREATE TABLE app.deliverables (
    id uuid NOT NULL,
    delivery_round_id uuid NOT NULL,
    project_service_id uuid NOT NULL,
    kind text NOT NULL,
    file_id uuid,
    url varchar(2048),
    title varchar(200) NOT NULL,
    note varchar(1000),
    sort_order smallint NOT NULL DEFAULT 0,
    created_at timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT pk_deliverables PRIMARY KEY (id),
    CONSTRAINT fk_deliverables__round FOREIGN KEY (delivery_round_id, project_service_id) REFERENCES app.delivery_rounds (id, project_service_id),
    CONSTRAINT fk_deliverables__service FOREIGN KEY (project_service_id) REFERENCES app.project_services (id),
    CONSTRAINT fk_deliverables__file FOREIGN KEY (file_id) REFERENCES app.files (id),
    CONSTRAINT ck_deliverables__kind_values CHECK (kind IN ('FILE','LINK')),
    CONSTRAINT ck_deliverables__url CHECK (url IS NULL OR url ~ '^https://'),
    CONSTRAINT ck_deliverables__kind CHECK ((kind = 'FILE' AND file_id IS NOT NULL AND url IS NULL) OR (kind = 'LINK' AND url IS NOT NULL AND file_id IS NULL)),
    CONSTRAINT ck_deliverables__sort_order CHECK (sort_order >= 0)
);
CREATE INDEX ix_deliverables__round ON app.deliverables (delivery_round_id, sort_order);
CREATE INDEX ix_deliverables__service ON app.deliverables (project_service_id);
CREATE INDEX ix_deliverables__file ON app.deliverables (file_id);

-- ===== Chat =====
CREATE TABLE app.conversations (
    id uuid NOT NULL,
    project_id uuid NOT NULL,
    last_message_seq bigint NOT NULL DEFAULT 0,
    last_message_at timestamptz,
    CONSTRAINT pk_conversations PRIMARY KEY (id),
    CONSTRAINT fk_conversations__project FOREIGN KEY (project_id) REFERENCES app.projects (id),
    CONSTRAINT ck_conversations__seq CHECK (last_message_seq >= 0)
) WITH (fillfactor = 85);
CREATE UNIQUE INDEX uq_conversations__project ON app.conversations (project_id);

CREATE TABLE app.chat_messages (
    id uuid NOT NULL,
    conversation_id uuid NOT NULL,
    seq bigint NOT NULL,
    sender_user_id uuid NOT NULL,
    sender_role text NOT NULL,
    body text,
    created_at timestamptz NOT NULL DEFAULT now(),
    is_hidden boolean NOT NULL DEFAULT false,
    hidden_at timestamptz,
    hidden_by uuid,
    hidden_reason varchar(500),
    CONSTRAINT pk_chat_messages PRIMARY KEY (id),
    CONSTRAINT fk_chat_messages__conversation FOREIGN KEY (conversation_id) REFERENCES app.conversations (id),
    CONSTRAINT fk_chat_messages__sender FOREIGN KEY (sender_user_id) REFERENCES app.users (id),
    CONSTRAINT fk_chat_messages__hidden_by FOREIGN KEY (hidden_by) REFERENCES app.users (id),
    CONSTRAINT ck_chat_messages__sender_role CHECK (sender_role IN ('CLIENT','FREELANCER','ADMIN')),
    CONSTRAINT ck_chat_messages__hidden CHECK (is_hidden = (hidden_at IS NOT NULL AND hidden_by IS NOT NULL AND hidden_reason IS NOT NULL)),
    CONSTRAINT ck_chat_messages__content CHECK (body IS NULL OR char_length(body) BETWEEN 1 AND 4000),
    CONSTRAINT ck_chat_messages__seq CHECK (seq > 0)
);
CREATE UNIQUE INDEX uq_chat_messages__conv_seq ON app.chat_messages (conversation_id, seq);
CREATE INDEX ix_chat_messages__sender ON app.chat_messages (sender_user_id);
CREATE INDEX ix_chat_messages__hidden_by ON app.chat_messages (hidden_by) WHERE hidden_by IS NOT NULL;

CREATE TABLE app.chat_message_attachments (
    message_id uuid NOT NULL,
    file_id uuid NOT NULL,
    sort_order smallint NOT NULL DEFAULT 0,
    CONSTRAINT pk_chat_message_attachments PRIMARY KEY (message_id, file_id),
    CONSTRAINT fk_chat_message_attachments__message FOREIGN KEY (message_id) REFERENCES app.chat_messages (id),
    CONSTRAINT fk_chat_message_attachments__file FOREIGN KEY (file_id) REFERENCES app.files (id),
    CONSTRAINT ck_chat_message_attachments__sort_order CHECK (sort_order >= 0)
);
CREATE INDEX ix_chat_message_attachments__file ON app.chat_message_attachments (file_id);

CREATE TABLE app.chat_read_markers (
    conversation_id uuid NOT NULL,
    user_id uuid NOT NULL,
    last_read_seq bigint NOT NULL DEFAULT 0,
    last_read_at timestamptz,
    digest_notified_seq bigint NOT NULL DEFAULT 0,
    CONSTRAINT pk_chat_read_markers PRIMARY KEY (conversation_id, user_id),
    CONSTRAINT fk_chat_read_markers__conversation FOREIGN KEY (conversation_id) REFERENCES app.conversations (id) ON DELETE CASCADE,
    CONSTRAINT fk_chat_read_markers__user FOREIGN KEY (user_id) REFERENCES app.users (id) ON DELETE CASCADE,
    CONSTRAINT ck_chat_read_markers__seq CHECK (last_read_seq >= 0 AND digest_notified_seq >= 0)
) WITH (fillfactor = 85);
CREATE INDEX ix_chat_read_markers__user ON app.chat_read_markers (user_id);

-- ===== Ratings =====
CREATE TABLE app.ratings (
    id uuid NOT NULL,
    project_service_id uuid NOT NULL,
    project_id uuid NOT NULL,
    freelancer_id uuid NOT NULL,
    client_id uuid NOT NULL,
    stars smallint NOT NULL,
    comment text,
    created_at timestamptz NOT NULL DEFAULT now(),
    comment_hidden boolean NOT NULL DEFAULT false,
    comment_hidden_at timestamptz,
    comment_hidden_by uuid,
    comment_hidden_reason varchar(500),
    CONSTRAINT pk_ratings PRIMARY KEY (id),
    CONSTRAINT fk_ratings__service FOREIGN KEY (project_service_id, project_id) REFERENCES app.project_services (id, project_id),
    CONSTRAINT fk_ratings__freelancer FOREIGN KEY (freelancer_id) REFERENCES app.users (id),
    CONSTRAINT fk_ratings__client FOREIGN KEY (client_id) REFERENCES app.users (id),
    CONSTRAINT fk_ratings__hidden_by FOREIGN KEY (comment_hidden_by) REFERENCES app.users (id),
    CONSTRAINT ck_ratings__stars CHECK (stars BETWEEN 1 AND 5),
    CONSTRAINT ck_ratings__comment CHECK (comment IS NULL OR char_length(comment) <= 2000),
    CONSTRAINT ck_ratings__hidden CHECK (comment_hidden = (comment_hidden_at IS NOT NULL AND comment_hidden_by IS NOT NULL AND comment_hidden_reason IS NOT NULL)),
    CONSTRAINT ck_ratings__hidden_needs_comment CHECK (NOT comment_hidden OR comment IS NOT NULL)
);
CREATE UNIQUE INDEX uq_ratings__service ON app.ratings (project_service_id);
CREATE INDEX ix_ratings__freelancer ON app.ratings (freelancer_id, created_at DESC) INCLUDE (stars);
CREATE INDEX ix_ratings__project ON app.ratings (project_id);
CREATE INDEX ix_ratings__client ON app.ratings (client_id);
CREATE INDEX ix_ratings__hidden_by ON app.ratings (comment_hidden_by) WHERE comment_hidden_by IS NOT NULL;

-- ===== Outbox and notifications =====
CREATE TABLE app.outbox_messages (
    id uuid NOT NULL,
    event_code text NOT NULL,
    aggregate_type varchar(40) NOT NULL,
    aggregate_id uuid NOT NULL,
    payload jsonb NOT NULL,
    correlation_id varchar(64),
    occurred_at timestamptz NOT NULL DEFAULT now(),
    status text NOT NULL DEFAULT 'PENDING',
    attempts smallint NOT NULL DEFAULT 0,
    next_attempt_at timestamptz NOT NULL DEFAULT now(),
    processed_at timestamptz,
    last_error text,
    CONSTRAINT pk_outbox_messages PRIMARY KEY (id),
    CONSTRAINT ck_outbox_messages__event_code CHECK (event_code ~ '^(N-[0-2][0-9]|[A-Z][A-Z0-9_]{2,59})$'),
    CONSTRAINT ck_outbox_messages__status CHECK (status IN ('PENDING','PROCESSING','PROCESSED','FAILED','DEAD')),
    CONSTRAINT ck_outbox_messages__attempts CHECK (attempts >= 0)
) WITH (fillfactor = 80, autovacuum_vacuum_scale_factor = 0.02, autovacuum_vacuum_threshold = 1000);
CREATE INDEX ix_outbox_messages__due ON app.outbox_messages (next_attempt_at) WHERE status IN ('PENDING','FAILED','PROCESSING');
CREATE INDEX ix_outbox_messages__dead ON app.outbox_messages (occurred_at) WHERE status = 'DEAD';
CREATE INDEX ix_outbox_messages__processed ON app.outbox_messages (processed_at) WHERE status = 'PROCESSED';

CREATE TABLE app.notification_dispatches (
    id uuid NOT NULL,
    outbox_message_id uuid NOT NULL,
    recipient_user_id uuid NOT NULL,
    channel text NOT NULL,
    idempotency_key varchar(200) NOT NULL,
    status text NOT NULL DEFAULT 'PENDING',
    attempts smallint NOT NULL DEFAULT 0,
    next_attempt_at timestamptz NOT NULL DEFAULT now(),
    provider_message_id varchar(128),
    sent_at timestamptz,
    last_error text,
    created_at timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT pk_notification_dispatches PRIMARY KEY (id),
    CONSTRAINT fk_notification_dispatches__outbox FOREIGN KEY (outbox_message_id) REFERENCES app.outbox_messages (id) ON DELETE CASCADE,
    CONSTRAINT fk_notification_dispatches__recipient FOREIGN KEY (recipient_user_id) REFERENCES app.users (id),
    CONSTRAINT ck_notification_dispatches__channel CHECK (channel IN ('IN_APP','EMAIL','PUSH','SMS')),
    CONSTRAINT ck_notification_dispatches__status CHECK (status IN ('PENDING','SENDING','SENT','FAILED','DEAD','SKIPPED')),
    CONSTRAINT ck_notification_dispatches__attempts CHECK (attempts >= 0)
) WITH (fillfactor = 80, autovacuum_vacuum_scale_factor = 0.02, autovacuum_vacuum_threshold = 1000);
CREATE UNIQUE INDEX uq_notification_dispatches__key ON app.notification_dispatches (idempotency_key);
CREATE INDEX ix_notification_dispatches__due ON app.notification_dispatches (next_attempt_at) WHERE status IN ('PENDING','FAILED','SENDING');
CREATE INDEX ix_notification_dispatches__recipient ON app.notification_dispatches (recipient_user_id, created_at DESC);
CREATE INDEX ix_notification_dispatches__outbox ON app.notification_dispatches (outbox_message_id);

CREATE TABLE app.notifications (
    id uuid NOT NULL,
    user_id uuid NOT NULL,
    event_code text NOT NULL,
    template_key varchar(100) NOT NULL,
    params jsonb NOT NULL DEFAULT '{}',
    project_id uuid,
    project_service_id uuid,
    created_at timestamptz NOT NULL DEFAULT now(),
    read_at timestamptz,
    CONSTRAINT pk_notifications PRIMARY KEY (id),
    CONSTRAINT fk_notifications__user FOREIGN KEY (user_id) REFERENCES app.users (id) ON DELETE CASCADE,
    CONSTRAINT fk_notifications__project FOREIGN KEY (project_id) REFERENCES app.projects (id) ON DELETE SET NULL,
    CONSTRAINT fk_notifications__service FOREIGN KEY (project_service_id) REFERENCES app.project_services (id) ON DELETE SET NULL
);
CREATE INDEX ix_notifications__user_time ON app.notifications (user_id, created_at DESC);
CREATE INDEX ix_notifications__user_unread ON app.notifications (user_id) WHERE read_at IS NULL;
CREATE INDEX ix_notifications__project ON app.notifications (project_id) WHERE project_id IS NOT NULL;
CREATE INDEX ix_notifications__service ON app.notifications (project_service_id) WHERE project_service_id IS NOT NULL;
CREATE INDEX ix_notifications__created_brin ON app.notifications USING brin (created_at);

CREATE TABLE app.notification_preferences (
    user_id uuid NOT NULL,
    category text NOT NULL,
    channel text NOT NULL,
    enabled boolean NOT NULL DEFAULT true,
    updated_at timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT pk_notification_preferences PRIMARY KEY (user_id, category, channel),
    CONSTRAINT fk_notification_preferences__user FOREIGN KEY (user_id) REFERENCES app.users (id) ON DELETE CASCADE,
    CONSTRAINT ck_notification_preferences__category CHECK (category IN ('CHAT_MESSAGES','REMINDERS')),
    CONSTRAINT ck_notification_preferences__channel CHECK (channel IN ('EMAIL'))
);

-- ===== Audit and retention config =====
CREATE TABLE app.audit_log (
    id uuid NOT NULL,
    seq bigint GENERATED ALWAYS AS IDENTITY,
    occurred_at timestamptz NOT NULL DEFAULT now(),
    actor_type text NOT NULL,
    actor_user_id uuid,
    actor_role text,
    action varchar(60) NOT NULL,
    entity_type varchar(40) NOT NULL,
    entity_id uuid NOT NULL,
    project_id uuid,
    reason text,
    old_values jsonb,
    new_values jsonb,
    correlation_id varchar(64),
    ip inet,
    CONSTRAINT pk_audit_log PRIMARY KEY (id),
    CONSTRAINT uq_audit_log__seq UNIQUE (seq),
    CONSTRAINT fk_audit_log__actor FOREIGN KEY (actor_user_id) REFERENCES app.users (id),
    CONSTRAINT fk_audit_log__project FOREIGN KEY (project_id) REFERENCES app.projects (id),
    CONSTRAINT ck_audit_log__actor_type CHECK (actor_type IN ('USER','SYSTEM')),
    CONSTRAINT ck_audit_log__actor_role CHECK (actor_role IS NULL OR actor_role IN ('CLIENT','FREELANCER','ADMIN')),
    CONSTRAINT ck_audit_log__action CHECK (action ~ '^[A-Z][A-Z0-9_]+$'),
    CONSTRAINT ck_audit_log__entity_type CHECK (entity_type IN ('USER','FREELANCER_PROFILE','ROLE_GRANT','CATALOG_SERVICE','PROPERTY_TYPE','DESIGN_STYLE','SPACE_TYPE','CITY','PROJECT','PROJECT_SERVICE','CHAT_MESSAGE','RATING','RETENTION_POLICY')),
    CONSTRAINT ck_audit_log__actor CHECK ((actor_type = 'SYSTEM' AND actor_user_id IS NULL AND actor_role IS NULL) OR (actor_type = 'USER' AND actor_user_id IS NOT NULL AND actor_role IS NOT NULL)),
    CONSTRAINT ck_audit_log__reason CHECK (action NOT IN ('EXTRA_REVISIONS_GRANTED','CHAT_MESSAGE_HIDDEN','RATING_COMMENT_HIDDEN','USER_DEACTIVATED') OR reason IS NOT NULL)
);
CREATE INDEX ix_audit_log__entity ON app.audit_log (entity_type, entity_id, seq);
CREATE INDEX ix_audit_log__time ON app.audit_log (occurred_at DESC);
CREATE INDEX ix_audit_log__actor ON app.audit_log (actor_user_id, occurred_at DESC);
CREATE INDEX ix_audit_log__action ON app.audit_log (action, occurred_at DESC);
CREATE INDEX ix_audit_log__project ON app.audit_log (project_id) WHERE project_id IS NOT NULL;

CREATE TABLE app.retention_policies (
    policy_key varchar(40) NOT NULL,
    retain_for interval NOT NULL,
    applies_to text NOT NULL,
    confirmed boolean NOT NULL DEFAULT false,
    updated_at timestamptz NOT NULL DEFAULT now(),
    updated_by uuid,
    CONSTRAINT pk_retention_policies PRIMARY KEY (policy_key),
    CONSTRAINT fk_retention_policies__updated_by FOREIGN KEY (updated_by) REFERENCES app.users (id),
    CONSTRAINT ck_retention_policies__key CHECK (policy_key ~ '^[A-Z][A-Z0-9_]+$'),
    CONSTRAINT ck_retention_policies__period CHECK (retain_for >= interval '1 hour')
);
