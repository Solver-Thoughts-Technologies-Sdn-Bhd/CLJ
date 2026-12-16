-- =====================================================
-- LEGISLATION SCHEMA V2 (Principal & Amending Acts)
-- Dedicated PostgreSQL schemas: lookup.* and legislation.*
-- Idempotent DDL + Seed Data + Migration from legislation.<lookup> -> lookup.*
-- =====================================================

CREATE SCHEMA IF NOT EXISTS lookup;
CREATE SCHEMA IF NOT EXISTS legislation;

-- =====================================================
-- LOOKUP TABLES (lookup.*)
-- =====================================================

CREATE TABLE IF NOT EXISTS lookup.jurisdictions (
    jurisdiction_id      uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    jurisdiction_code    text    NOT NULL,
    jurisdiction_name    text    NOT NULL,
    display_order        integer NOT NULL,
    active               boolean     NOT NULL DEFAULT true,
    deleted_at           timestamptz,
    created_at           timestamptz NOT NULL DEFAULT now(),
    created_by           uuid        NOT NULL,
    updated_at           timestamptz NOT NULL DEFAULT now(),
    updated_by           uuid        NOT NULL
);

CREATE TABLE IF NOT EXISTS lookup.file_categories (
    file_category_id     uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    jurisdiction_id      uuid NOT NULL
        REFERENCES lookup.jurisdictions (jurisdiction_id) ON DELETE RESTRICT,
    category_code        text    NOT NULL,
    category_number      integer NOT NULL,
    category_name        text    NOT NULL,
    uses_implicit_type   boolean NOT NULL DEFAULT false,
    active               boolean     NOT NULL DEFAULT true,
    deleted_at           timestamptz,
    created_at           timestamptz NOT NULL DEFAULT now(),
    created_by           uuid        NOT NULL,
    updated_at           timestamptz NOT NULL DEFAULT now(),
    updated_by           uuid        NOT NULL
);

CREATE TABLE IF NOT EXISTS lookup.file_types (
    file_type_id         uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    file_category_id     uuid NOT NULL
        REFERENCES lookup.file_categories (file_category_id) ON DELETE RESTRICT,
    type_code            text NOT NULL,
    type_suffix          text COLLATE "C",
    type_name            text NOT NULL,
    is_implicit          boolean     NOT NULL DEFAULT false,
    active               boolean     NOT NULL DEFAULT true,
    deleted_at           timestamptz,
    created_at           timestamptz NOT NULL DEFAULT now(),
    created_by           uuid        NOT NULL,
    updated_at           timestamptz NOT NULL DEFAULT now(),
    updated_by           uuid        NOT NULL
);

CREATE TABLE IF NOT EXISTS lookup.extraction_statuses (
    extraction_status_id uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    status_code          text    NOT NULL,
    display_name         text    NOT NULL,
    display_order        integer NOT NULL,
    active               boolean     NOT NULL DEFAULT true,
    deleted_at           timestamptz,
    created_at           timestamptz NOT NULL DEFAULT now(),
    created_by           uuid        NOT NULL,
    updated_at           timestamptz NOT NULL DEFAULT now(),
    updated_by           uuid        NOT NULL
);

CREATE TABLE IF NOT EXISTS lookup.act_subjects (
    act_subjects_id      uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    act_subjects_code    text    NOT NULL,
    act_subjects_name    text    NOT NULL,
    display_order        integer NOT NULL,
    active               boolean     NOT NULL DEFAULT true,
    deleted_at           timestamptz,
    created_at           timestamptz NOT NULL DEFAULT now(),
    created_by           uuid        NOT NULL,
    updated_at           timestamptz NOT NULL DEFAULT now(),
    updated_by           uuid        NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS uq_lkp_jurisdictions_code
    ON lookup.jurisdictions (jurisdiction_code) WHERE deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_lkp_file_categories_code
    ON lookup.file_categories (jurisdiction_id, category_code) WHERE deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_lkp_file_types_code
    ON lookup.file_types (file_category_id, type_code) WHERE deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_lkp_extraction_statuses_code
    ON lookup.extraction_statuses (status_code) WHERE deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_lkp_act_subjects_code
    ON lookup.act_subjects (act_subjects_code) WHERE deleted_at IS NULL;

-- =====================================================
-- MIGRATE LOOKUPS FROM legislation.* -> lookup.* (IF PRESENT)
-- =====================================================

DO $$
DECLARE
    r RECORD;
BEGIN
    IF to_regclass('legislation.jurisdictions') IS NOT NULL THEN
        INSERT INTO lookup.jurisdictions SELECT * FROM legislation.jurisdictions ON CONFLICT DO NOTHING;
    END IF;
    IF to_regclass('legislation.file_categories') IS NOT NULL THEN
        INSERT INTO lookup.file_categories (
            file_category_id, jurisdiction_id, category_code, category_number, category_name,
            uses_implicit_type, active, deleted_at, created_at, created_by, updated_at, updated_by
        )
        SELECT
            fc.file_category_id,
            COALESCE(lj.jurisdiction_id, fc.jurisdiction_id),
            fc.category_code, fc.category_number, fc.category_name,
            fc.uses_implicit_type, fc.active, fc.deleted_at, fc.created_at, fc.created_by, fc.updated_at, fc.updated_by
        FROM legislation.file_categories fc
        LEFT JOIN legislation.jurisdictions oj ON oj.jurisdiction_id = fc.jurisdiction_id
        LEFT JOIN lookup.jurisdictions lj ON lj.jurisdiction_code = oj.jurisdiction_code AND lj.deleted_at IS NULL
        WHERE EXISTS (
            SELECT 1 FROM lookup.jurisdictions j
            WHERE j.jurisdiction_id = COALESCE(lj.jurisdiction_id, fc.jurisdiction_id)
        )
        ON CONFLICT DO NOTHING;
    END IF;
    IF to_regclass('legislation.file_types') IS NOT NULL THEN
        INSERT INTO lookup.file_types (
            file_type_id, file_category_id, type_code, type_suffix, type_name,
            is_implicit, active, deleted_at, created_at, created_by, updated_at, updated_by
        )
        SELECT
            ft.file_type_id,
            COALESCE(lfc.file_category_id, ft.file_category_id),
            ft.type_code, ft.type_suffix, ft.type_name,
            ft.is_implicit, ft.active, ft.deleted_at, ft.created_at, ft.created_by, ft.updated_at, ft.updated_by
        FROM legislation.file_types ft
        LEFT JOIN legislation.file_categories ofc ON ofc.file_category_id = ft.file_category_id
        LEFT JOIN legislation.jurisdictions oj ON oj.jurisdiction_id = ofc.jurisdiction_id
        LEFT JOIN lookup.jurisdictions lj ON lj.jurisdiction_code = oj.jurisdiction_code AND lj.deleted_at IS NULL
        LEFT JOIN lookup.file_categories lfc ON lfc.category_code = ofc.category_code
            AND lfc.jurisdiction_id = COALESCE(lj.jurisdiction_id, ofc.jurisdiction_id)
            AND lfc.deleted_at IS NULL
        WHERE EXISTS (
            SELECT 1 FROM lookup.file_categories c
            WHERE c.file_category_id = COALESCE(lfc.file_category_id, ft.file_category_id)
        )
        ON CONFLICT DO NOTHING;
    END IF;
    IF to_regclass('legislation.extraction_statuses') IS NOT NULL THEN
        INSERT INTO lookup.extraction_statuses SELECT * FROM legislation.extraction_statuses ON CONFLICT DO NOTHING;
    END IF;
    IF to_regclass('legislation.act_subjects') IS NOT NULL THEN
        INSERT INTO lookup.act_subjects SELECT * FROM legislation.act_subjects ON CONFLICT DO NOTHING;
    END IF;

    -- Drop any old FKs on legislation.* that point to legislation.<lookup> and drop old lookup tables
    IF to_regclass('legislation.jurisdictions') IS NOT NULL
       OR to_regclass('legislation.file_categories') IS NOT NULL
       OR to_regclass('legislation.file_types') IS NOT NULL
       OR to_regclass('legislation.extraction_statuses') IS NOT NULL
       OR to_regclass('legislation.act_subjects') IS NOT NULL THEN

        FOR r IN
            SELECT conname, conrelid::regclass AS tbl
            FROM pg_constraint
            WHERE contype = 'f'
              AND confrelid IN (
                  to_regclass('legislation.jurisdictions'),
                  to_regclass('legislation.file_categories'),
                  to_regclass('legislation.file_types'),
                  to_regclass('legislation.extraction_statuses'),
                  to_regclass('legislation.act_subjects')
              )
        LOOP
            EXECUTE format('ALTER TABLE %s DROP CONSTRAINT IF EXISTS %I', r.tbl, r.conname);
        END LOOP;

        DROP TABLE IF EXISTS
            legislation.act_subjects,
            legislation.extraction_statuses,
            legislation.file_types,
            legislation.file_categories,
            legislation.jurisdictions
        CASCADE;
    END IF;
END $$;

-- =====================================================
-- CORE TABLES (legislation.*)
-- =====================================================

CREATE TABLE IF NOT EXISTS legislation.legislation (
    legislation_id        uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    legislation_level     TEXT NOT NULL,
    website_list          TEXT,
    legislation_type      TEXT,
    legislation_subject   TEXT,
    legislation_category  TEXT,
    country               TEXT,
    language              TEXT,
    royal_assent          DATE,
    table_in_parliament   DATE,
    number                TEXT,
    title                 TEXT,
    state_applied         TEXT,
    principal_act_dfn     TEXT,
    principal_act_no      TEXT,
    principal_act_title   TEXT,
    in_force_from         DATE,
    gazette_date          DATE,
    legislation_amend     boolean     NOT NULL DEFAULT false,
    version_number        integer     NOT NULL DEFAULT 1,
    version_label         text,
    jurisdiction_id       uuid REFERENCES lookup.jurisdictions (jurisdiction_id)     ON DELETE RESTRICT,
    file_category_id      uuid REFERENCES lookup.file_categories (file_category_id)  ON DELETE RESTRICT,
    file_type_id          uuid REFERENCES lookup.file_types (file_type_id)           ON DELETE RESTRICT,
    act_subjects_id       uuid REFERENCES lookup.act_subjects (act_subjects_id)      ON DELETE RESTRICT,
    active                boolean     NOT NULL DEFAULT true,
    deleted_at            timestamptz,
    created_at            timestamptz NOT NULL DEFAULT now(),
    created_by            uuid        NOT NULL,
    updated_at            timestamptz NOT NULL DEFAULT now(),
    updated_by            uuid        NOT NULL
);

CREATE TABLE IF NOT EXISTS legislation.legislation_preamble (
    legislation_preamble_id  uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    legislation_id           uuid NOT NULL
        REFERENCES legislation.legislation (legislation_id) ON DELETE CASCADE,
    para_order               INT  NOT NULL,
    content                  TEXT,
    active                   boolean     NOT NULL DEFAULT true,
    deleted_at               timestamptz,
    created_at               timestamptz NOT NULL DEFAULT now(),
    created_by               uuid        NOT NULL,
    updated_at               timestamptz NOT NULL DEFAULT now(),
    updated_by               uuid        NOT NULL
);

CREATE TABLE IF NOT EXISTS legislation.legislation_part (
    legislation_part_id         uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    legislation_id              uuid NOT NULL
        REFERENCES legislation.legislation (legislation_id) ON DELETE CASCADE,
    parent_legislation_part_id  uuid,
    part_type                   text    NOT NULL DEFAULT 'PART',
    part_level                  integer NOT NULL DEFAULT 1 CHECK (part_level >= 1),
    part_order                  integer NOT NULL,
    part_number                 text,
    part_title                  text,
    active                      boolean     NOT NULL DEFAULT true,
    deleted_at                  timestamptz,
    created_at                  timestamptz NOT NULL DEFAULT now(),
    created_by                  uuid        NOT NULL,
    updated_at                  timestamptz NOT NULL DEFAULT now(),
    updated_by                  uuid        NOT NULL,
    CONSTRAINT uq_legislation_part_id_leg UNIQUE (legislation_part_id, legislation_id)
);

CREATE TABLE IF NOT EXISTS legislation.legislation_section (
    legislation_section_id   uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    legislation_id           uuid NOT NULL
        REFERENCES legislation.legislation (legislation_id) ON DELETE CASCADE,
    legislation_part_id      uuid,
    section_order            integer NOT NULL,
    section_no               text,
    section_title            text,
    active                   boolean     NOT NULL DEFAULT true,
    deleted_at               timestamptz,
    created_at               timestamptz NOT NULL DEFAULT now(),
    created_by               uuid        NOT NULL,
    updated_at               timestamptz NOT NULL DEFAULT now(),
    updated_by               uuid        NOT NULL,
    CONSTRAINT fk_legislation_section_part
        FOREIGN KEY (legislation_part_id, legislation_id)
        REFERENCES legislation.legislation_part (legislation_part_id, legislation_id)
);

CREATE TABLE IF NOT EXISTS legislation.legislation_section_para (
    section_para_id          uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    section_id               uuid NOT NULL
        REFERENCES legislation.legislation_section (legislation_section_id) ON DELETE CASCADE,
    para_order               INT  NOT NULL,
    content                  TEXT,
    active                   boolean     NOT NULL DEFAULT true,
    deleted_at               timestamptz,
    created_at               timestamptz NOT NULL DEFAULT now(),
    created_by               uuid        NOT NULL,
    updated_at               timestamptz NOT NULL DEFAULT now(),
    updated_by               uuid        NOT NULL
);

-- =====================================================
-- UPLOADED PDF TABLES (legislation.*)
-- =====================================================

CREATE TABLE IF NOT EXISTS legislation.legislation_document_files (
    legislation_document_file_id uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    legislation_id               uuid NOT NULL
        REFERENCES legislation.legislation (legislation_id) ON DELETE RESTRICT,
    extraction_status_id         uuid NOT NULL
        REFERENCES lookup.extraction_statuses (extraction_status_id) ON DELETE RESTRICT,
    original_file_name           text   NOT NULL,
    storage_key                  text   NOT NULL,
    media_type                   text   NOT NULL,
    byte_count                   bigint CHECK (byte_count IS NULL OR byte_count >= 0),
    sha256_digest                bytea  CHECK (sha256_digest IS NULL OR octet_length(sha256_digest) = 32),
    active                       boolean     NOT NULL DEFAULT true,
    deleted_at                   timestamptz,
    created_at                   timestamptz NOT NULL DEFAULT now(),
    created_by                   uuid        NOT NULL,
    updated_at                   timestamptz NOT NULL DEFAULT now(),
    updated_by                   uuid        NOT NULL
);

CREATE TABLE IF NOT EXISTS legislation.scanned_pdf_documents (
    scanned_pdf_document_id      uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    legislation_document_file_id uuid NOT NULL
        REFERENCES legislation.legislation_document_files (legislation_document_file_id) ON DELETE CASCADE,
    extraction_status_id         uuid NOT NULL
        REFERENCES lookup.extraction_statuses (extraction_status_id) ON DELETE RESTRICT,
    physical_page_count          integer CHECK (physical_page_count IS NULL OR physical_page_count > 0),
    ocr_engine_name              text,
    ocr_engine_version           text,
    has_searchable_text          boolean     NOT NULL DEFAULT false,
    active                       boolean     NOT NULL DEFAULT true,
    deleted_at                   timestamptz,
    created_at                   timestamptz NOT NULL DEFAULT now(),
    created_by                   uuid        NOT NULL,
    updated_at                   timestamptz NOT NULL DEFAULT now(),
    updated_by                   uuid        NOT NULL
);

CREATE TABLE IF NOT EXISTS legislation.scanned_pdf_pages (
    scanned_pdf_page_id          uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    scanned_pdf_document_id      uuid NOT NULL
        REFERENCES legislation.scanned_pdf_documents (scanned_pdf_document_id) ON DELETE CASCADE,
    physical_page_number         integer NOT NULL CHECK (physical_page_number > 0),
    image_storage_key            text,
    ocr_text                     text,
    ocr_confidence               numeric(5,4)
        CHECK (ocr_confidence IS NULL OR ocr_confidence BETWEEN 0 AND 1),
    requires_manual_review       boolean     NOT NULL DEFAULT true,
    active                       boolean     NOT NULL DEFAULT true,
    deleted_at                   timestamptz,
    created_at                   timestamptz NOT NULL DEFAULT now(),
    created_by                   uuid        NOT NULL,
    updated_at                   timestamptz NOT NULL DEFAULT now(),
    updated_by                   uuid        NOT NULL
);

-- Ensure FKs on legislation.* point to lookup.* (safe if tables existed before lookup.* split)
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_leg_lkp_jurisdiction') THEN
        ALTER TABLE legislation.legislation ADD CONSTRAINT fk_leg_lkp_jurisdiction
            FOREIGN KEY (jurisdiction_id) REFERENCES lookup.jurisdictions (jurisdiction_id) ON DELETE RESTRICT;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_leg_lkp_file_category') THEN
        ALTER TABLE legislation.legislation ADD CONSTRAINT fk_leg_lkp_file_category
            FOREIGN KEY (file_category_id) REFERENCES lookup.file_categories (file_category_id) ON DELETE RESTRICT;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_leg_lkp_file_type') THEN
        ALTER TABLE legislation.legislation ADD CONSTRAINT fk_leg_lkp_file_type
            FOREIGN KEY (file_type_id) REFERENCES lookup.file_types (file_type_id) ON DELETE RESTRICT;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_leg_lkp_act_subjects') THEN
        ALTER TABLE legislation.legislation ADD CONSTRAINT fk_leg_lkp_act_subjects
            FOREIGN KEY (act_subjects_id) REFERENCES lookup.act_subjects (act_subjects_id) ON DELETE RESTRICT;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_leg_doc_lkp_status') THEN
        ALTER TABLE legislation.legislation_document_files ADD CONSTRAINT fk_leg_doc_lkp_status
            FOREIGN KEY (extraction_status_id) REFERENCES lookup.extraction_statuses (extraction_status_id) ON DELETE RESTRICT;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_leg_scan_lkp_status') THEN
        ALTER TABLE legislation.scanned_pdf_documents ADD CONSTRAINT fk_leg_scan_lkp_status
            FOREIGN KEY (extraction_status_id) REFERENCES lookup.extraction_statuses (extraction_status_id) ON DELETE RESTRICT;
    END IF;
END $$;

-- =========================
-- UNIQUE ORDERING (soft-delete aware)
-- =========================

CREATE UNIQUE INDEX IF NOT EXISTS uq_leg_preamble_order
    ON legislation.legislation_preamble (legislation_id, para_order) WHERE deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_leg_section_order
    ON legislation.legislation_section (legislation_id, section_order) WHERE deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_leg_section_para_order
    ON legislation.legislation_section_para (section_id, para_order) WHERE deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_leg_document_files_storage_key
    ON legislation.legislation_document_files (storage_key) WHERE deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_leg_scanned_pdf_documents_file
    ON legislation.scanned_pdf_documents (legislation_document_file_id) WHERE deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_leg_scanned_pdf_pages_number
    ON legislation.scanned_pdf_pages (scanned_pdf_document_id, physical_page_number) WHERE deleted_at IS NULL;

-- =========================
-- LOOKUP INDEXES ON legislation.legislation
-- =========================

CREATE INDEX IF NOT EXISTS idx_leg_legislation_number        ON legislation.legislation (number);
CREATE INDEX IF NOT EXISTS idx_leg_legislation_country_cat   ON legislation.legislation (country, legislation_category);
CREATE INDEX IF NOT EXISTS idx_leg_legislation_type          ON legislation.legislation (legislation_type);
CREATE INDEX IF NOT EXISTS idx_leg_legislation_in_force_from ON legislation.legislation (in_force_from);
CREATE INDEX IF NOT EXISTS idx_leg_legislation_gazette_date  ON legislation.legislation (gazette_date);
CREATE INDEX IF NOT EXISTS idx_leg_legislation_principal_act ON legislation.legislation (principal_act_no);
CREATE INDEX IF NOT EXISTS idx_leg_legislation_created_by    ON legislation.legislation (created_by);

CREATE INDEX IF NOT EXISTS idx_leg_legislation_active ON legislation.legislation (legislation_id)
    WHERE deleted_at IS NULL AND active;

-- =========================
-- FULL-TEXT SEARCH
-- =========================

CREATE INDEX IF NOT EXISTS idx_leg_legislation_title_fts
    ON legislation.legislation USING gin (to_tsvector('english', coalesce(title, '')));

CREATE INDEX IF NOT EXISTS idx_leg_section_title_fts
    ON legislation.legislation_section USING gin (to_tsvector('english', coalesce(section_title, '')));

CREATE INDEX IF NOT EXISTS idx_leg_section_para_fts
    ON legislation.legislation_section_para USING gin (to_tsvector('english', coalesce(content, '')));

CREATE INDEX IF NOT EXISTS idx_leg_preamble_fts
    ON legislation.legislation_preamble USING gin (to_tsvector('english', coalesce(content, '')));

-- =========================
-- SEED LOOKUP DATA (IDEMPOTENT)
-- =========================

DO $$
DECLARE
    v_sys_user uuid := '00000000-0000-0000-0000-000000000001';
    v_fed_id uuid;
    v_state_id uuid;
    v_acts_cat_id uuid;
    v_gaz_cat_id uuid;
BEGIN
    INSERT INTO lookup.jurisdictions (jurisdiction_code, jurisdiction_name, display_order, created_by, updated_by)
    VALUES ('FEDERAL', 'Federal Legislation', 1, v_sys_user, v_sys_user)
    ON CONFLICT (jurisdiction_code) WHERE deleted_at IS NULL DO NOTHING;

    INSERT INTO lookup.jurisdictions (jurisdiction_code, jurisdiction_name, display_order, created_by, updated_by)
    VALUES ('STATE', 'State Legislation', 2, v_sys_user, v_sys_user)
    ON CONFLICT (jurisdiction_code) WHERE deleted_at IS NULL DO NOTHING;

    SELECT jurisdiction_id INTO v_fed_id FROM lookup.jurisdictions WHERE jurisdiction_code = 'FEDERAL' AND deleted_at IS NULL LIMIT 1;
    SELECT jurisdiction_id INTO v_state_id FROM lookup.jurisdictions WHERE jurisdiction_code = 'STATE' AND deleted_at IS NULL LIMIT 1;

    INSERT INTO lookup.file_categories (jurisdiction_id, category_code, category_number, category_name, uses_implicit_type, created_by, updated_by)
    VALUES (v_fed_id, 'ACTS', 1, 'Acts', false, v_sys_user, v_sys_user)
    ON CONFLICT (jurisdiction_id, category_code) WHERE deleted_at IS NULL DO NOTHING;

    INSERT INTO lookup.file_categories (jurisdiction_id, category_code, category_number, category_name, uses_implicit_type, created_by, updated_by)
    VALUES (v_fed_id, 'GAZETTES', 2, 'Gazettes', false, v_sys_user, v_sys_user)
    ON CONFLICT (jurisdiction_id, category_code) WHERE deleted_at IS NULL DO NOTHING;

    SELECT file_category_id INTO v_acts_cat_id FROM lookup.file_categories WHERE jurisdiction_id = v_fed_id AND category_code = 'ACTS' AND deleted_at IS NULL LIMIT 1;
    SELECT file_category_id INTO v_gaz_cat_id FROM lookup.file_categories WHERE jurisdiction_id = v_fed_id AND category_code = 'GAZETTES' AND deleted_at IS NULL LIMIT 1;

    INSERT INTO lookup.file_types (file_category_id, type_code, type_suffix, type_name, is_implicit, created_by, updated_by)
    VALUES (v_acts_cat_id, 'PRINCIPAL_ACT', 'ACT', 'Principal Act', false, v_sys_user, v_sys_user)
    ON CONFLICT (file_category_id, type_code) WHERE deleted_at IS NULL DO NOTHING;

    INSERT INTO lookup.file_types (file_category_id, type_code, type_suffix, type_name, is_implicit, created_by, updated_by)
    VALUES (v_acts_cat_id, 'AMENDING_ACT', 'AME', 'Amending Act', false, v_sys_user, v_sys_user)
    ON CONFLICT (file_category_id, type_code) WHERE deleted_at IS NULL DO NOTHING;

    INSERT INTO lookup.file_types (file_category_id, type_code, type_suffix, type_name, is_implicit, created_by, updated_by)
    VALUES (v_gaz_cat_id, 'PUA', 'PUA', 'PU(A)', false, v_sys_user, v_sys_user)
    ON CONFLICT (file_category_id, type_code) WHERE deleted_at IS NULL DO NOTHING;

    INSERT INTO lookup.file_types (file_category_id, type_code, type_suffix, type_name, is_implicit, created_by, updated_by)
    VALUES (v_gaz_cat_id, 'PUB', 'PUB', 'PU(B)', false, v_sys_user, v_sys_user)
    ON CONFLICT (file_category_id, type_code) WHERE deleted_at IS NULL DO NOTHING;

    INSERT INTO lookup.extraction_statuses (status_code, display_name, display_order, created_by, updated_by) VALUES
        ('QUEUED', 'Queued', 1, v_sys_user, v_sys_user),
        ('PROCESSING', 'Processing', 2, v_sys_user, v_sys_user),
        ('EXTRACTED', 'Extracted', 3, v_sys_user, v_sys_user),
        ('NEEDS_REVIEW', 'Needs Review', 4, v_sys_user, v_sys_user),
        ('PUBLISHED', 'Published', 5, v_sys_user, v_sys_user),
        ('FAILED', 'Failed', 6, v_sys_user, v_sys_user)
    ON CONFLICT (status_code) WHERE deleted_at IS NULL DO NOTHING;

    INSERT INTO lookup.act_subjects (act_subjects_code, act_subjects_name, display_order, created_by, updated_by) VALUES
        ('GENERAL', 'General Legislation', 1, v_sys_user, v_sys_user),
        ('LAND', 'Land & Property', 2, v_sys_user, v_sys_user),
        ('CRIM', 'Criminal Law', 3, v_sys_user, v_sys_user),
        ('CIVIL', 'Civil Procedure', 4, v_sys_user, v_sys_user),
        ('CORP', 'Corporate & Commercial', 5, v_sys_user, v_sys_user),
        ('CONST', 'Constitutional & Administrative', 6, v_sys_user, v_sys_user),
        ('COURT', 'Courts & Judiciary', 7, v_sys_user, v_sys_user)
    ON CONFLICT (act_subjects_code) WHERE deleted_at IS NULL DO NOTHING;
END $$;
