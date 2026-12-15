-- =====================================================
-- LEGISLATION SCHEMA V2 (Principal Act & Document Tracking)
-- Dedicated PostgreSQL schema: legislation
-- Idempotent DDL + Seed Data + Migration from public.*
-- =====================================================

CREATE SCHEMA IF NOT EXISTS legislation;

-- =====================================================
-- LOOKUP TABLES
-- =====================================================

CREATE TABLE IF NOT EXISTS legislation.jurisdictions (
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

CREATE TABLE IF NOT EXISTS legislation.file_categories (
    file_category_id     uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    jurisdiction_id      uuid NOT NULL
        REFERENCES legislation.jurisdictions (jurisdiction_id) ON DELETE RESTRICT,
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

CREATE TABLE IF NOT EXISTS legislation.file_types (
    file_type_id         uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    file_category_id     uuid NOT NULL
        REFERENCES legislation.file_categories (file_category_id) ON DELETE RESTRICT,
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

CREATE TABLE IF NOT EXISTS legislation.extraction_statuses (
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

CREATE TABLE IF NOT EXISTS legislation.act_subjects (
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

-- =====================================================
-- CORE TABLES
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
    jurisdiction_id       uuid REFERENCES legislation.jurisdictions (jurisdiction_id)     ON DELETE RESTRICT,
    file_category_id      uuid REFERENCES legislation.file_categories (file_category_id)  ON DELETE RESTRICT,
    file_type_id          uuid REFERENCES legislation.file_types (file_type_id)           ON DELETE RESTRICT,
    act_subjects_id       uuid REFERENCES legislation.act_subjects (act_subjects_id)      ON DELETE RESTRICT,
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
-- UPLOADED PDF TABLES
-- =====================================================

CREATE TABLE IF NOT EXISTS legislation.legislation_document_files (
    legislation_document_file_id uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    legislation_id               uuid NOT NULL
        REFERENCES legislation.legislation (legislation_id) ON DELETE RESTRICT,
    extraction_status_id         uuid NOT NULL
        REFERENCES legislation.extraction_statuses (extraction_status_id) ON DELETE RESTRICT,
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
        REFERENCES legislation.extraction_statuses (extraction_status_id) ON DELETE RESTRICT,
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

-- =========================
-- UNIQUE ORDERING (soft-delete aware)
-- =========================

CREATE UNIQUE INDEX IF NOT EXISTS uq_leg_jurisdictions_code
    ON legislation.jurisdictions (jurisdiction_code) WHERE deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_leg_file_categories_code
    ON legislation.file_categories (jurisdiction_id, category_code) WHERE deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_leg_file_types_code
    ON legislation.file_types (file_category_id, type_code) WHERE deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_leg_extraction_statuses_code
    ON legislation.extraction_statuses (status_code) WHERE deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_leg_act_subjects_code
    ON legislation.act_subjects (act_subjects_code) WHERE deleted_at IS NULL;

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
-- MIGRATE EXISTING DATA FROM public.* (IF PRESENT) & CLEAN UP
-- =========================

DO $$
BEGIN
    IF to_regclass('public.jurisdictions') IS NOT NULL THEN
        INSERT INTO legislation.jurisdictions SELECT * FROM public.jurisdictions ON CONFLICT DO NOTHING;
    END IF;
    IF to_regclass('public.file_categories') IS NOT NULL THEN
        INSERT INTO legislation.file_categories SELECT * FROM public.file_categories ON CONFLICT DO NOTHING;
    END IF;
    IF to_regclass('public.file_types') IS NOT NULL THEN
        INSERT INTO legislation.file_types SELECT * FROM public.file_types ON CONFLICT DO NOTHING;
    END IF;
    IF to_regclass('public.extraction_statuses') IS NOT NULL THEN
        INSERT INTO legislation.extraction_statuses SELECT * FROM public.extraction_statuses ON CONFLICT DO NOTHING;
    END IF;
    IF to_regclass('public.act_subjects') IS NOT NULL THEN
        INSERT INTO legislation.act_subjects SELECT * FROM public.act_subjects ON CONFLICT DO NOTHING;
    END IF;
    IF to_regclass('public.legislation') IS NOT NULL THEN
        INSERT INTO legislation.legislation SELECT * FROM public.legislation ON CONFLICT DO NOTHING;
    END IF;
    IF to_regclass('public.legislation_preamble') IS NOT NULL THEN
        INSERT INTO legislation.legislation_preamble SELECT * FROM public.legislation_preamble ON CONFLICT DO NOTHING;
    END IF;
    IF to_regclass('public.legislation_part') IS NOT NULL THEN
        INSERT INTO legislation.legislation_part SELECT * FROM public.legislation_part ON CONFLICT DO NOTHING;
    END IF;
    IF to_regclass('public.legislation_section') IS NOT NULL THEN
        INSERT INTO legislation.legislation_section SELECT * FROM public.legislation_section ON CONFLICT DO NOTHING;
    END IF;
    IF to_regclass('public.legislation_section_para') IS NOT NULL THEN
        INSERT INTO legislation.legislation_section_para SELECT * FROM public.legislation_section_para ON CONFLICT DO NOTHING;
    END IF;
    IF to_regclass('public.legislation_document_files') IS NOT NULL THEN
        INSERT INTO legislation.legislation_document_files SELECT * FROM public.legislation_document_files ON CONFLICT DO NOTHING;
    END IF;
    IF to_regclass('public.scanned_pdf_documents') IS NOT NULL THEN
        INSERT INTO legislation.scanned_pdf_documents SELECT * FROM public.scanned_pdf_documents ON CONFLICT DO NOTHING;
    END IF;
    IF to_regclass('public.scanned_pdf_pages') IS NOT NULL THEN
        INSERT INTO legislation.scanned_pdf_pages SELECT * FROM public.scanned_pdf_pages ON CONFLICT DO NOTHING;
    END IF;

    DROP TABLE IF EXISTS
        public.scanned_pdf_pages,
        public.scanned_pdf_documents,
        public.legislation_document_files,
        public.legislation_section_para,
        public.legislation_section,
        public.legislation_part,
        public.legislation_preamble,
        public.legislation,
        public.act_subjects,
        public.extraction_statuses,
        public.file_types,
        public.file_categories,
        public.jurisdictions
    CASCADE;
END $$;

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
    INSERT INTO legislation.jurisdictions (jurisdiction_code, jurisdiction_name, display_order, created_by, updated_by)
    VALUES ('FEDERAL', 'Federal Legislation', 1, v_sys_user, v_sys_user)
    ON CONFLICT (jurisdiction_code) WHERE deleted_at IS NULL DO NOTHING;

    INSERT INTO legislation.jurisdictions (jurisdiction_code, jurisdiction_name, display_order, created_by, updated_by)
    VALUES ('STATE', 'State Legislation', 2, v_sys_user, v_sys_user)
    ON CONFLICT (jurisdiction_code) WHERE deleted_at IS NULL DO NOTHING;

    SELECT jurisdiction_id INTO v_fed_id FROM legislation.jurisdictions WHERE jurisdiction_code = 'FEDERAL' AND deleted_at IS NULL LIMIT 1;
    SELECT jurisdiction_id INTO v_state_id FROM legislation.jurisdictions WHERE jurisdiction_code = 'STATE' AND deleted_at IS NULL LIMIT 1;

    INSERT INTO legislation.file_categories (jurisdiction_id, category_code, category_number, category_name, uses_implicit_type, created_by, updated_by)
    VALUES (v_fed_id, 'ACTS', 1, 'Acts', false, v_sys_user, v_sys_user)
    ON CONFLICT (jurisdiction_id, category_code) WHERE deleted_at IS NULL DO NOTHING;

    INSERT INTO legislation.file_categories (jurisdiction_id, category_code, category_number, category_name, uses_implicit_type, created_by, updated_by)
    VALUES (v_fed_id, 'GAZETTES', 2, 'Gazettes', false, v_sys_user, v_sys_user)
    ON CONFLICT (jurisdiction_id, category_code) WHERE deleted_at IS NULL DO NOTHING;

    SELECT file_category_id INTO v_acts_cat_id FROM legislation.file_categories WHERE jurisdiction_id = v_fed_id AND category_code = 'ACTS' AND deleted_at IS NULL LIMIT 1;
    SELECT file_category_id INTO v_gaz_cat_id FROM legislation.file_categories WHERE jurisdiction_id = v_fed_id AND category_code = 'GAZETTES' AND deleted_at IS NULL LIMIT 1;

    INSERT INTO legislation.file_types (file_category_id, type_code, type_suffix, type_name, is_implicit, created_by, updated_by)
    VALUES (v_acts_cat_id, 'PRINCIPAL_ACT', 'ACT', 'Principal Act', false, v_sys_user, v_sys_user)
    ON CONFLICT (file_category_id, type_code) WHERE deleted_at IS NULL DO NOTHING;

    INSERT INTO legislation.file_types (file_category_id, type_code, type_suffix, type_name, is_implicit, created_by, updated_by)
    VALUES (v_acts_cat_id, 'AMENDING_ACT', 'AME', 'Amending Act', false, v_sys_user, v_sys_user)
    ON CONFLICT (file_category_id, type_code) WHERE deleted_at IS NULL DO NOTHING;

    INSERT INTO legislation.file_types (file_category_id, type_code, type_suffix, type_name, is_implicit, created_by, updated_by)
    VALUES (v_gaz_cat_id, 'PUA', 'PUA', 'PU(A)', false, v_sys_user, v_sys_user)
    ON CONFLICT (file_category_id, type_code) WHERE deleted_at IS NULL DO NOTHING;

    INSERT INTO legislation.file_types (file_category_id, type_code, type_suffix, type_name, is_implicit, created_by, updated_by)
    VALUES (v_gaz_cat_id, 'PUB', 'PUB', 'PU(B)', false, v_sys_user, v_sys_user)
    ON CONFLICT (file_category_id, type_code) WHERE deleted_at IS NULL DO NOTHING;

    INSERT INTO legislation.extraction_statuses (status_code, display_name, display_order, created_by, updated_by) VALUES
        ('QUEUED', 'Queued', 1, v_sys_user, v_sys_user),
        ('PROCESSING', 'Processing', 2, v_sys_user, v_sys_user),
        ('EXTRACTED', 'Extracted', 3, v_sys_user, v_sys_user),
        ('NEEDS_REVIEW', 'Needs Review', 4, v_sys_user, v_sys_user),
        ('PUBLISHED', 'Published', 5, v_sys_user, v_sys_user),
        ('FAILED', 'Failed', 6, v_sys_user, v_sys_user)
    ON CONFLICT (status_code) WHERE deleted_at IS NULL DO NOTHING;

    INSERT INTO legislation.act_subjects (act_subjects_code, act_subjects_name, display_order, created_by, updated_by) VALUES
        ('GENERAL', 'General Legislation', 1, v_sys_user, v_sys_user),
        ('LAND', 'Land & Property', 2, v_sys_user, v_sys_user),
        ('CRIM', 'Criminal Law', 3, v_sys_user, v_sys_user),
        ('CIVIL', 'Civil Procedure', 4, v_sys_user, v_sys_user),
        ('CORP', 'Corporate & Commercial', 5, v_sys_user, v_sys_user),
        ('CONST', 'Constitutional & Administrative', 6, v_sys_user, v_sys_user),
        ('COURT', 'Courts & Judiciary', 7, v_sys_user, v_sys_user)
    ON CONFLICT (act_subjects_code) WHERE deleted_at IS NULL DO NOTHING;
END $$;
