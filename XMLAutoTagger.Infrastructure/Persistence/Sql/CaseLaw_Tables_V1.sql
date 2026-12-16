-- =====================================================
-- CASE LAW SCHEMA V1 (CLJU, ILRU, SMCU & Court Judgments)
-- Dedicated PostgreSQL schema: caselaw
-- Reuses shared lookup tables from lookup.*
-- Includes Parties, Judgment Structures, Extracted Tables,
-- Uploaded PDFs & Scanned PDF OCR tracking
-- =====================================================

CREATE SCHEMA IF NOT EXISTS caselaw;

-- =====================================================
-- CORE TABLES (caselaw.*)
-- =====================================================

CREATE TABLE IF NOT EXISTS caselaw.case_judgment (
    case_judgment_id      uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    publication_type      text    NOT NULL CHECK (publication_type IN ('CLJU', 'ILRU', 'SMCU', 'ARTICLE', 'OTHER')),
    court_id              text,                      -- e.g. 'FC', 'COA', 'HC', 'SC', 'IC'
    detected_court_id     text,
    trial_type            text,                      -- e.g. 'CIVIL', 'CRIMINAL', 'APPEAL'
    classification_source text,                      -- 'AUTO' | 'MANUAL'
    needs_review          boolean NOT NULL DEFAULT false,

    document_id           text,                      -- Citation / Publication document ID
    case_number           text,                      -- Raw case number
    case_number_display   text,                      -- Formatted display case number
    case_number_label     text,                      -- e.g. 'Civil Appeal No.', 'Criminal Trial No.'
    title                 text,                      -- Party title (e.g. 'PP v. ...')
    court                 text,                      -- Full court name
    country               text    DEFAULT 'MALAYSIA',
    judge                 text,                      -- Coram / presiding judge(s)
    judgment_date         text,                      -- Judgment date string as extracted
    counsel               text,                      -- Counsel appearance block
    act_number            text,                      -- Referenced Act number if any

    language              text,                      -- 'ENGLISH' | 'MALAY' | 'MIXED'
    header_language       text,
    counsel_language      text,
    language_overridden   boolean NOT NULL DEFAULT false,
    is_mixed_language     boolean NOT NULL DEFAULT false,
    detection_confidence  numeric(5,4),

    page_count            integer NOT NULL DEFAULT 0,
    extracted_table_count integer NOT NULL DEFAULT 0,
    version_number        integer NOT NULL DEFAULT 1,
    version_label         text,

    -- Shared Lookup References (from lookup.*)
    jurisdiction_id       uuid REFERENCES lookup.jurisdictions (jurisdiction_id)    ON DELETE RESTRICT,
    file_category_id      uuid REFERENCES lookup.file_categories (file_category_id) ON DELETE RESTRICT,
    file_type_id          uuid REFERENCES lookup.file_types (file_type_id)          ON DELETE RESTRICT,
    act_subjects_id       uuid REFERENCES lookup.act_subjects (act_subjects_id)     ON DELETE RESTRICT,

    active                boolean     NOT NULL DEFAULT true,
    deleted_at            timestamptz,
    created_at            timestamptz NOT NULL DEFAULT now(),
    created_by            uuid        NOT NULL,
    updated_at            timestamptz NOT NULL DEFAULT now(),
    updated_by            uuid        NOT NULL
);

CREATE TABLE IF NOT EXISTS caselaw.case_party (
    case_party_id         uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    case_judgment_id      uuid NOT NULL
        REFERENCES caselaw.case_judgment (case_judgment_id) ON DELETE CASCADE,
    party_order           integer NOT NULL,
    party_name            text    NOT NULL,
    party_role            text,                      -- 'APPELLANT' | 'RESPONDENT' | 'PLAINTIFF' | 'DEFENDANT' | ...
    company_number        text,
    registration_label    text,
    details               text,
    active                boolean     NOT NULL DEFAULT true,
    deleted_at            timestamptz,
    created_at            timestamptz NOT NULL DEFAULT now(),
    created_by            uuid        NOT NULL,
    updated_at            timestamptz NOT NULL DEFAULT now(),
    updated_by            uuid        NOT NULL
);

CREATE TABLE IF NOT EXISTS caselaw.case_structure (
    case_structure_id     uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    case_judgment_id      uuid NOT NULL
        REFERENCES caselaw.case_judgment (case_judgment_id) ON DELETE CASCADE,
    structure_order       integer NOT NULL,
    structure_type        text    NOT NULL DEFAULT 'PARAGRAPH', -- 'HEADNOTE' | 'HEADING' | 'PARAGRAPH' | 'QUOTE' | 'COUNSEL'
    structure_number      text,                      -- e.g. '[1]', '[23]', '(a)'
    heading_text          text,
    content               text,
    page_number           integer,
    active                boolean     NOT NULL DEFAULT true,
    deleted_at            timestamptz,
    created_at            timestamptz NOT NULL DEFAULT now(),
    created_by            uuid        NOT NULL,
    updated_at            timestamptz NOT NULL DEFAULT now(),
    updated_by            uuid        NOT NULL
);

CREATE TABLE IF NOT EXISTS caselaw.case_extracted_table (
    case_extracted_table_id uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    case_judgment_id        uuid NOT NULL
        REFERENCES caselaw.case_judgment (case_judgment_id) ON DELETE CASCADE,
    table_order             integer NOT NULL,
    page_number             integer,
    table_title             text,
    row_count               integer NOT NULL DEFAULT 0,
    col_count               integer NOT NULL DEFAULT 0,
    table_html              text,
    table_xml               text,
    table_json              jsonb,
    active                  boolean     NOT NULL DEFAULT true,
    deleted_at              timestamptz,
    created_at              timestamptz NOT NULL DEFAULT now(),
    created_by              uuid        NOT NULL,
    updated_at              timestamptz NOT NULL DEFAULT now(),
    updated_by              uuid        NOT NULL
);

-- =====================================================
-- UPLOADED PDF & SCANNED PDF TABLES
-- =====================================================

CREATE TABLE IF NOT EXISTS caselaw.case_document_files (
    case_document_file_id uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    case_judgment_id      uuid NOT NULL
        REFERENCES caselaw.case_judgment (case_judgment_id) ON DELETE RESTRICT,
    extraction_status_id  uuid NOT NULL
        REFERENCES lookup.extraction_statuses (extraction_status_id) ON DELETE RESTRICT,
    original_file_name    text   NOT NULL,
    storage_key           text   NOT NULL,
    media_type            text   NOT NULL DEFAULT 'application/pdf',
    byte_count            bigint CHECK (byte_count IS NULL OR byte_count >= 0),
    sha256_digest         bytea  CHECK (sha256_digest IS NULL OR octet_length(sha256_digest) = 32),
    active                boolean     NOT NULL DEFAULT true,
    deleted_at            timestamptz,
    created_at            timestamptz NOT NULL DEFAULT now(),
    created_by            uuid        NOT NULL,
    updated_at            timestamptz NOT NULL DEFAULT now(),
    updated_by            uuid        NOT NULL
);

CREATE TABLE IF NOT EXISTS caselaw.scanned_pdf_documents (
    scanned_pdf_document_id uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    case_document_file_id   uuid NOT NULL
        REFERENCES caselaw.case_document_files (case_document_file_id) ON DELETE CASCADE,
    extraction_status_id    uuid NOT NULL
        REFERENCES lookup.extraction_statuses (extraction_status_id) ON DELETE RESTRICT,
    physical_page_count     integer CHECK (physical_page_count IS NULL OR physical_page_count > 0),
    ocr_engine_name         text,
    ocr_engine_version      text,
    has_searchable_text     boolean     NOT NULL DEFAULT false,
    active                  boolean     NOT NULL DEFAULT true,
    deleted_at              timestamptz,
    created_at              timestamptz NOT NULL DEFAULT now(),
    created_by              uuid        NOT NULL,
    updated_at              timestamptz NOT NULL DEFAULT now(),
    updated_by              uuid        NOT NULL
);

CREATE TABLE IF NOT EXISTS caselaw.scanned_pdf_pages (
    scanned_pdf_page_id     uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    scanned_pdf_document_id uuid NOT NULL
        REFERENCES caselaw.scanned_pdf_documents (scanned_pdf_document_id) ON DELETE CASCADE,
    physical_page_number    integer NOT NULL CHECK (physical_page_number > 0),
    image_storage_key       text,
    ocr_text                text,
    ocr_confidence          numeric(5,4)
        CHECK (ocr_confidence IS NULL OR ocr_confidence BETWEEN 0 AND 1),
    requires_manual_review  boolean     NOT NULL DEFAULT true,
    active                  boolean     NOT NULL DEFAULT true,
    deleted_at              timestamptz,
    created_at              timestamptz NOT NULL DEFAULT now(),
    created_by              uuid        NOT NULL,
    updated_at              timestamptz NOT NULL DEFAULT now(),
    updated_by              uuid        NOT NULL
);

-- =====================================================
-- UNIQUE & ORDERING INDEXES (soft-delete aware)
-- =====================================================

CREATE UNIQUE INDEX IF NOT EXISTS uq_case_party_order
    ON caselaw.case_party (case_judgment_id, party_order) WHERE deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_case_structure_order
    ON caselaw.case_structure (case_judgment_id, structure_order) WHERE deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_case_extracted_table_order
    ON caselaw.case_extracted_table (case_judgment_id, table_order) WHERE deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_case_doc_files_storage_key
    ON caselaw.case_document_files (storage_key) WHERE deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_case_scanned_pdf_documents_file
    ON caselaw.scanned_pdf_documents (case_document_file_id) WHERE deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_case_scanned_pdf_pages_number
    ON caselaw.scanned_pdf_pages (scanned_pdf_document_id, physical_page_number) WHERE deleted_at IS NULL;

-- =====================================================
-- LOOKUP & FULL-TEXT SEARCH INDEXES
-- =====================================================

CREATE INDEX IF NOT EXISTS idx_case_judgment_pub_type    ON caselaw.case_judgment (publication_type);
CREATE INDEX IF NOT EXISTS idx_case_judgment_case_no     ON caselaw.case_judgment (case_number);
CREATE INDEX IF NOT EXISTS idx_case_judgment_doc_id      ON caselaw.case_judgment (document_id);
CREATE INDEX IF NOT EXISTS idx_case_judgment_court       ON caselaw.case_judgment (court_id);
CREATE INDEX IF NOT EXISTS idx_case_judgment_created_by  ON caselaw.case_judgment (created_by);

CREATE INDEX IF NOT EXISTS idx_case_judgment_active ON caselaw.case_judgment (case_judgment_id)
    WHERE deleted_at IS NULL AND active;

CREATE INDEX IF NOT EXISTS idx_case_title_fts
    ON caselaw.case_judgment USING gin (to_tsvector('english', coalesce(title, '')));

CREATE INDEX IF NOT EXISTS idx_case_court_fts
    ON caselaw.case_judgment USING gin (to_tsvector('english', coalesce(court, '')));

CREATE INDEX IF NOT EXISTS idx_case_judge_fts
    ON caselaw.case_judgment USING gin (to_tsvector('english', coalesce(judge, '')));

CREATE INDEX IF NOT EXISTS idx_case_structure_fts
    ON caselaw.case_structure USING gin (to_tsvector('english', coalesce(content, '')));

-- =====================================================
-- SEED CASE LAW LOOKUP ENTRIES (IDEMPOTENT)
-- =====================================================

DO $$
DECLARE
    v_sys_user uuid := '00000000-0000-0000-0000-000000000001';
    v_fed_id uuid;
    v_cases_cat_id uuid;
BEGIN
    SELECT jurisdiction_id INTO v_fed_id
    FROM lookup.jurisdictions
    WHERE jurisdiction_code = 'FEDERAL' AND deleted_at IS NULL
    LIMIT 1;

    IF v_fed_id IS NOT NULL THEN
        INSERT INTO lookup.file_categories (jurisdiction_id, category_code, category_number, category_name, uses_implicit_type, created_by, updated_by)
        VALUES (v_fed_id, 'CASES', 3, 'Cases', false, v_sys_user, v_sys_user)
        ON CONFLICT (jurisdiction_id, category_code) WHERE deleted_at IS NULL DO NOTHING;

        SELECT file_category_id INTO v_cases_cat_id
        FROM lookup.file_categories
        WHERE jurisdiction_id = v_fed_id AND category_code = 'CASES' AND deleted_at IS NULL
        LIMIT 1;

        IF v_cases_cat_id IS NOT NULL THEN
            INSERT INTO lookup.file_types (file_category_id, type_code, type_suffix, type_name, is_implicit, created_by, updated_by) VALUES
                (v_cases_cat_id, 'CLJU',     'CLJU',     'CLJU',     false, v_sys_user, v_sys_user),
                (v_cases_cat_id, 'ILRU',     'ILRU',     'ILRU',     false, v_sys_user, v_sys_user),
                (v_cases_cat_id, 'SMCU',     'SMCU',     'SMCU',     false, v_sys_user, v_sys_user),
                (v_cases_cat_id, 'ARTICLES', 'ARTICLES', 'Articles', false, v_sys_user, v_sys_user)
            ON CONFLICT (file_category_id, type_code) WHERE deleted_at IS NULL DO NOTHING;
        END IF;
    END IF;
END $$;
