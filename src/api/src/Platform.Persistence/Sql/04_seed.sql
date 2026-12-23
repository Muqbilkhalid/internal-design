-- Seed data (ERD 4). Ids are md5(namespace:code)::uuid so they are fixed and identical in every environment.
-- Arabic names are team drafts, pending the client's approval (OQ-11).

INSERT INTO app.catalog_services (id, code, name_en, name_ar, service_type, design_requirement, display_order)
SELECT md5('catalog_services:' || code)::uuid, code, name_en, name_ar, service_type, design_requirement, display_order
FROM (VALUES
 ('D-01','Interior design (concept + layouts + 3D)',U&'\0627\0644\062A\0635\0645\064A\0645 \0627\0644\062F\0627\062E\0644\064A (\0641\0643\0631\0629 + \0645\062E\0637\0637\0627\062A + \062B\0644\0627\062B\064A \0627\0644\0623\0628\0639\0627\062F)','DESIGN','NONE',10),
 ('D-02','Space planning / layout only',U&'\062A\062E\0637\064A\0637 \0627\0644\0645\0633\0627\062D\0627\062A / \0627\0644\0645\062E\0637\0637\0627\062A \0641\0642\0637','DESIGN','NONE',20),
 ('D-03','3D visualization / renders',U&'\0627\0644\062A\0635\0648\0631 \062B\0644\0627\062B\064A \0627\0644\0623\0628\0639\0627\062F / \0627\0644\0625\0638\0647\0627\0631','DESIGN','NONE',30),
 ('D-04','Interior consultation (site visit / advice)',U&'\0627\0633\062A\0634\0627\0631\0629 \0627\0644\062A\0635\0645\064A\0645 \0627\0644\062F\0627\062E\0644\064A (\0632\064A\0627\0631\0629 \0645\0648\0642\0639 / \0645\0634\0648\0631\0629)','DESIGN','NONE',40),
 ('D-05','Furniture and décor selection (styling)',U&'\0627\062E\062A\064A\0627\0631 \0627\0644\0623\062B\0627\062B \0648\0627\0644\062F\064A\0643\0648\0631 (\0627\0644\062A\0646\0633\064A\0642)','DESIGN','NONE',50),
 ('D-06','Kitchen design',U&'\062A\0635\0645\064A\0645 \0627\0644\0645\0637\0627\0628\062E','DESIGN','NONE',60),
 ('D-07','Lighting design',U&'\062A\0635\0645\064A\0645 \0627\0644\0625\0636\0627\0621\0629','DESIGN','NONE',70),
 ('D-08','Landscape / outdoor design',U&'\062A\0635\0645\064A\0645 \0627\0644\0644\0627\0646\062F\0633\0643\0627\0628 / \0627\0644\0645\0633\0627\062D\0627\062A \0627\0644\062E\0627\0631\062C\064A\0629','DESIGN','NONE',80),
 ('I-01','Full fit-out (turnkey implementation)',U&'\0627\0644\062A\0634\0637\064A\0628 \0627\0644\0643\0627\0645\0644 (\062A\0633\0644\064A\0645 \0645\0641\062A\0627\062D)','IMPLEMENTATION','REQUIRED',110),
 ('I-02','Gypsum and ceiling works',U&'\0623\0639\0645\0627\0644 \0627\0644\062C\0628\0633 \0648\0627\0644\0623\0633\0642\0641','IMPLEMENTATION','OPTIONAL',120),
 ('I-03','Painting and wall finishes',U&'\0627\0644\062F\0647\0627\0631\0627\062A \0648\062A\0634\0637\064A\0628\0627\062A \0627\0644\062C\062F\0631\0627\0646','IMPLEMENTATION','OPTIONAL',130),
 ('I-04','Flooring',U&'\0627\0644\0623\0631\0636\064A\0627\062A','IMPLEMENTATION','OPTIONAL',140),
 ('I-05','Joinery and carpentry (built-in units, doors)',U&'\0627\0644\0646\062C\0627\0631\0629 \0648\0627\0644\062E\0632\0627\0626\0646 \0627\0644\0645\062F\0645\062C\0629 \0648\0627\0644\0623\0628\0648\0627\0628','IMPLEMENTATION','OPTIONAL',150),
 ('I-06','Kitchen supply and installation',U&'\062A\0648\0631\064A\062F \0648\062A\0631\0643\064A\0628 \0627\0644\0645\0637\0627\0628\062E','IMPLEMENTATION','REQUIRED',160),
 ('I-07','Furniture installation and setup',U&'\062A\0631\0643\064A\0628 \0648\062A\062C\0647\064A\0632 \0627\0644\0623\062B\0627\062B','IMPLEMENTATION','OPTIONAL',170),
 ('I-08','Lighting and electrical finishing',U&'\062A\0634\0637\064A\0628\0627\062A \0627\0644\0625\0636\0627\0621\0629 \0648\0627\0644\0643\0647\0631\0628\0627\0621','IMPLEMENTATION','OPTIONAL',180)
) AS v(code, name_en, name_ar, service_type, design_requirement, display_order);

INSERT INTO app.property_types (id, code, name_en, name_ar, display_order)
SELECT md5('property_types:' || code)::uuid, code, name_en, name_ar, n * 10 FROM (VALUES
 (1,'APARTMENT','Apartment',U&'\0634\0642\0629'),
 (2,'VILLA','Villa',U&'\0641\064A\0644\0627'),
 (3,'DUPLEX','Duplex',U&'\062F\0648\0628\0644\0643\0633'),
 (4,'FLOOR_ROOF_ANNEX','Floor / roof annex',U&'\062F\0648\0631 / \0645\0644\062D\0642 \0639\0644\0648\064A'),
 (5,'OFFICE','Office',U&'\0645\0643\062A\0628'),
 (6,'RETAIL_SHOP','Retail shop',U&'\0645\062D\0644 \062A\062C\0627\0631\064A'),
 (7,'RESTAURANT_CAFE','Restaurant / cafe',U&'\0645\0637\0639\0645 / \0645\0642\0647\0649'),
 (8,'CLINIC','Clinic',U&'\0639\064A\0627\062F\0629'),
 (9,'HOTEL_HOSPITALITY','Hotel / hospitality',U&'\0641\0646\062F\0642 / \0636\064A\0627\0641\0629'),
 (10,'OTHER','Other',U&'\0623\062E\0631\0649')
) AS v(n, code, name_en, name_ar);

INSERT INTO app.design_styles (id, code, name_en, name_ar, display_order)
SELECT md5('design_styles:' || code)::uuid, code, name_en, name_ar, n * 10 FROM (VALUES
 (1,'MODERN','Modern',U&'\062D\062F\064A\062B'),
 (2,'CONTEMPORARY','Contemporary',U&'\0645\0639\0627\0635\0631'),
 (3,'CLASSIC','Classic',U&'\0643\0644\0627\0633\064A\0643\064A'),
 (4,'NEO_CLASSIC','Neo-classic',U&'\0646\064A\0648\0643\0644\0627\0633\064A\0643'),
 (5,'MINIMALIST','Minimalist',U&'\0628\0633\064A\0637 (\0645\064A\0646\064A\0645\0627\0644)'),
 (6,'INDUSTRIAL','Industrial',U&'\0635\0646\0627\0639\064A'),
 (7,'SCANDINAVIAN','Scandinavian',U&'\0625\0633\0643\0646\062F\0646\0627\0641\064A'),
 (8,'ARABIC_ISLAMIC','Arabic / Islamic',U&'\0639\0631\0628\064A / \0625\0633\0644\0627\0645\064A'),
 (9,'NAJDI','Najdi',U&'\0646\062C\062F\064A'),
 (10,'HEJAZI','Hejazi',U&'\062D\062C\0627\0632\064A'),
 (11,'BOHEMIAN','Bohemian',U&'\0628\0648\0647\064A\0645\064A'),
 (12,'OTHER','Other',U&'\0623\062E\0631\0649')
) AS v(n, code, name_en, name_ar);

INSERT INTO app.space_types (id, code, name_en, name_ar, display_order)
SELECT md5('space_types:' || code)::uuid, code, name_en, name_ar, n * 10 FROM (VALUES
 (1,'LIVING_ROOM','Living room',U&'\063A\0631\0641\0629 \0645\0639\064A\0634\0629'),
 (2,'MAJLIS_MEN','Majlis (men)',U&'\0645\062C\0644\0633 \0631\062C\0627\0644'),
 (3,'MAJLIS_WOMEN','Majlis (women)',U&'\0645\062C\0644\0633 \0646\0633\0627\0621'),
 (4,'DINING','Dining room',U&'\063A\0631\0641\0629 \0637\0639\0627\0645'),
 (5,'BEDROOM','Bedroom',U&'\063A\0631\0641\0629 \0646\0648\0645'),
 (6,'MASTER_BEDROOM','Master bedroom',U&'\063A\0631\0641\0629 \0646\0648\0645 \0631\0626\064A\0633\064A\0629'),
 (7,'KITCHEN','Kitchen',U&'\0645\0637\0628\062E'),
 (8,'BATHROOM','Bathroom',U&'\062F\0648\0631\0629 \0645\064A\0627\0647'),
 (9,'ENTRANCE','Entrance',U&'\0645\062F\062E\0644'),
 (10,'OFFICE_ROOM','Office room',U&'\063A\0631\0641\0629 \0645\0643\062A\0628'),
 (11,'MAID_DRIVER_ROOM','Maid / driver room',U&'\063A\0631\0641\0629 \062E\0627\062F\0645\0629 / \0633\0627\0626\0642'),
 (12,'OUTDOOR_GARDEN','Outdoor / garden',U&'\0645\0633\0627\062D\0629 \062E\0627\0631\062C\064A\0629 / \062D\062F\064A\0642\0629'),
 (13,'OTHER','Other',U&'\0623\062E\0631\0649')
) AS v(n, code, name_en, name_ar);

INSERT INTO app.cities (id, code, name_en, name_ar, display_order)
SELECT md5('cities:' || code)::uuid, code, name_en, name_ar, n * 10 FROM (VALUES
 (1,'RIYADH','Riyadh',U&'\0627\0644\0631\064A\0627\0636'),
 (2,'JEDDAH','Jeddah',U&'\062C\062F\0629'),
 (3,'MAKKAH','Makkah',U&'\0645\0643\0629 \0627\0644\0645\0643\0631\0645\0629'),
 (4,'MADINAH','Madinah',U&'\0627\0644\0645\062F\064A\0646\0629 \0627\0644\0645\0646\0648\0631\0629'),
 (5,'DAMMAM','Dammam',U&'\0627\0644\062F\0645\0627\0645'),
 (6,'KHOBAR','Khobar',U&'\0627\0644\062E\0628\0631'),
 (7,'DHAHRAN','Dhahran',U&'\0627\0644\0638\0647\0631\0627\0646'),
 (8,'AL_AHSA','Al Ahsa',U&'\0627\0644\0623\062D\0633\0627\0621'),
 (9,'JUBAIL','Jubail',U&'\0627\0644\062C\0628\064A\0644'),
 (10,'TAIF','Taif',U&'\0627\0644\0637\0627\0626\0641'),
 (11,'ABHA','Abha',U&'\0623\0628\0647\0627'),
 (12,'KHAMIS_MUSHAIT','Khamis Mushait',U&'\062E\0645\064A\0633 \0645\0634\064A\0637'),
 (13,'TABUK','Tabuk',U&'\062A\0628\0648\0643'),
 (14,'BURAIDAH','Buraidah',U&'\0628\0631\064A\062F\0629'),
 (15,'UNAIZAH','Unaizah',U&'\0639\0646\064A\0632\0629'),
 (16,'HAIL','Hail',U&'\062D\0627\0626\0644'),
 (17,'JAZAN','Jazan',U&'\062C\0627\0632\0627\0646'),
 (18,'NAJRAN','Najran',U&'\0646\062C\0631\0627\0646'),
 (19,'AL_BAHA','Al Baha',U&'\0627\0644\0628\0627\062D\0629'),
 (20,'YANBU','Yanbu',U&'\064A\0646\0628\0639'),
 (21,'SAKAKA','Sakaka',U&'\0633\0643\0627\0643\0627'),
 (22,'ARAR','Arar',U&'\0639\0631\0639\0631'),
 (23,'AL_KHARJ','Al Kharj',U&'\0627\0644\062E\0631\062C'),
 (24,'QATIF','Qatif',U&'\0627\0644\0642\0637\064A\0641'),
 (25,'HAFAR_AL_BATIN','Hafar Al Batin',U&'\062D\0641\0631 \0627\0644\0628\0627\0637\0646')
) AS v(n, code, name_en, name_ar);

-- Retention periods: confirmed by the client on 2026-12-18 (SRS v1.0 section 12)
INSERT INTO app.retention_policies (policy_key, retain_for, applies_to, confirmed) VALUES
 ('PROJECT_CLOSED',        interval '5 years',  'projects.closed_at: whole project tree incl. ratings, history, chat, deliverables, project audit rows, files', true),
 ('DRAFT_INACTIVE',        interval '12 months','projects.updated_at of a never-submitted DRAFT', true),
 ('DRAFT_PURGE_NOTICE',    interval '30 days',  'notice before the draft purge', true),
 ('ACCOUNT_CLOSED',        interval '5 years',  'DEACTIVATED, or no sign-in and no open project: anonymize', true),
 ('AUDIT_LOG',             interval '5 years',  'audit_log.occurred_at (non-project rows)', true),
 ('SECURITY_EVENTS',       interval '24 months','security_events.occurred_at', true),
 ('OTP_REQUESTS',          interval '30 days',  'otp_requests.created_at', true),
 ('REFRESH_TOKENS',        interval '7 days',   'after expires_at', true),
 ('USER_ACTION_TOKENS',    interval '30 days',  'after consumed_at or expires_at', true),
 ('USER_DEVICES_DISABLED', interval '30 days',  'after disabled_at', true),
 ('USER_DEVICES_UNSEEN',   interval '180 days', 'last_seen_at', true),
 ('OUTBOX_PROCESSED',      interval '30 days',  'processed_at (dispatches cascade)', true),
 ('OUTBOX_DEAD',           interval '90 days',  'occurred_at of DEAD rows', true),
 ('NOTIFICATIONS',         interval '12 months','notifications.created_at', true),
 ('ORPHAN_UPLOADS',        interval '24 hours', 'files.created_at with attached_at IS NULL', true);

-- Acceptance tests from ERD 3.8: the migration fails if the Arabic search function misbehaves
DO $$
BEGIN
    IF app.normalize_search(U&'\0625\0633\0644\0627\0645\0640\064A') <> app.normalize_search(U&'\0627\0633\0644\0627\0645\064A')
       OR app.normalize_search(U&'\0645\062F\0631\0633\0629') <> app.normalize_search(U&'\0645\062F\0631\0633\0647') THEN
        RAISE EXCEPTION 'normalize_search acceptance test failed';
    END IF;
    IF app.normalize_search(U&'\0662\0660\0662\0665') <> '2025'
       OR app.normalize_search(U&'\06F2\06F0\06F2\06F5') <> '2025'
       OR app.normalize_search(U&'\0645\062D\0645\0651\062F') <> app.normalize_search(U&'\0645\062D\0645\062F')
       OR app.normalize_search(U&'\0641\064A\0644\0627 \0662\0660\0662\0665') <> U&'\0641\064A\0644\0627 2025' THEN
        RAISE EXCEPTION 'normalize_search must keep digits and strip only tashkeel';
    END IF;
    IF show_trgm(app.normalize_search(U&'\0645\062C\0644\0633 \0631\062C\0627\0644')) = '{}'::text[] THEN
        RAISE EXCEPTION 'pg_trgm ignores Arabic letters: the database LC_CTYPE is wrong';
    END IF;
END $$;
