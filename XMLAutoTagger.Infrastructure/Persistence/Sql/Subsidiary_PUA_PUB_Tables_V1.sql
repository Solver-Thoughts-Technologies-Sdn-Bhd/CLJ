-- =====================================================
-- SUBSIDIARY LEGISLATION SCHEMA (PU(A) & PU(B))
-- Dedicated PostgreSQL schema: subsidiary
-- Reuses lookup tables from legislation.*
-- Includes Schedules/Forms/Tables + Scanned PDF tracking
-- =====================================================

CREATE SCHEMA IF NOT EXISTS subsidiary;

-- =====================================================
-- CORE TABLES
-- =====================================================

CREATE TABLE IF NOT EXISTS subsidiary.subsidiary_legislation (
    subsidiary_legislation_id uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    pu_kind                   text    NOT NULL CHECK (pu_kind IN ('PUA', 'PUB')),
    legislation_level         text    NOT NULL,          -- 'FEDERALPUA' | 'FEDERALPUB'
    website_list              text,
    legislation_type          text,                      -- ORD, RUL, REG, NOT, PRO, APP, BYL, REV, ORS
    legislation_subject       text,
    legislation_category      text,                      -- e.g. 'CLJCOM'
    country                   text    DEFAULT 'MALAYSIA',
    language                  text,                      -- 'ENGLISH' | 'MALAY'
    number                    text,                      -- e.g. 'PU(A) 205/2012', 'PU(B) 327/2015'
    title                     text,
    principal_act_no          text,                      -- e.g. 'Act 91'
    principal_act_title       text,
    principal_legislation_id  uuid REFERENCES legislation.legislation (legislation_id) ON DELETE SET NULL,
    in_force_from             date,
    gazette_date              date,
    made_date                 date,
    signatory                 text,                      -- Minister / Authority signing the order
    version_number            integer NOT NULL DEFAULT 1,
    version_label             text,

    -- Shared Lookup References (from lookup.*)
    jurisdiction_id           uuid REFERENCES lookup.jurisdictions (jurisdiction_id)    ON DELETE RESTRICT,
    file_category_id          uuid REFERENCES lookup.file_categories (file_category_id) ON DELETE RESTRICT,
    file_type_id              uuid REFERENCES lookup.file_types (file_type_id)          ON DELETE RESTRICT,
    act_subjects_id           uuid REFERENCES lookup.act_subjects (act_subjects_id)     ON DELETE RESTRICT,

    active                    boolean     NOT NULL DEFAULT true,
    deleted_at                timestamptz,
    created_at                timestamptz NOT NULL DEFAULT now(),
    created_by                uuid        NOT NULL,
    updated_at                timestamptz NOT NULL DEFAULT now(),
    updated_by                uuid        NOT NULL
);

CREATE TABLE IF NOT EXISTS subsidiary.subsidiary_preamble (
    subsidiary_preamble_id    uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    subsidiary_legislation_id uuid NOT NULL
        REFERENCES subsidiary.subsidiary_legislation (subsidiary_legislation_id) ON DELETE CASCADE,
    para_order                integer NOT NULL,
    content                   text,
    active                    boolean     NOT NULL DEFAULT true,
    deleted_at                timestamptz,
    created_at                timestamptz NOT NULL DEFAULT now(),
    created_by                uuid        NOT NULL,
    updated_at                timestamptz NOT NULL DEFAULT now(),
    updated_by                uuid        NOT NULL
);

CREATE TABLE IF NOT EXISTS subsidiary.subsidiary_section (
    subsidiary_section_id     uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    subsidiary_legislation_id uuid NOT NULL
        REFERENCES subsidiary.subsidiary_legislation (subsidiary_legislation_id) ON DELETE CASCADE,
    section_order             integer NOT NULL,
    section_no                text,                      -- <SNO>, e.g. '1.', '2A.'
    section_title             text,                      -- <ST>
    active                    boolean     NOT NULL DEFAULT true,
    deleted_at                timestamptz,
    created_at                timestamptz NOT NULL DEFAULT now(),
    created_by                uuid        NOT NULL,
    updated_at                timestamptz NOT NULL DEFAULT now(),
    updated_by                uuid        NOT NULL
);

CREATE TABLE IF NOT EXISTS subsidiary.subsidiary_section_para (
    subsidiary_section_para_id uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    subsidiary_section_id      uuid NOT NULL
        REFERENCES subsidiary.subsidiary_section (subsidiary_section_id) ON DELETE CASCADE,
    para_order                 integer NOT NULL,
    content                    text,
    active                     boolean     NOT NULL DEFAULT true,
    deleted_at                 timestamptz,
    created_at                 timestamptz NOT NULL DEFAULT now(),
    created_by                 uuid        NOT NULL,
    updated_at                 timestamptz NOT NULL DEFAULT now(),
    updated_by                 uuid        NOT NULL
);

-- =====================================================
-- SCHEDULES, FORMS & TABLES (PU(A) / PU(B) specific)
-- =====================================================

CREATE TABLE IF NOT EXISTS subsidiary.subsidiary_schedule (
    subsidiary_schedule_id    uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    subsidiary_legislation_id uuid NOT NULL
        REFERENCES subsidiary.subsidiary_legislation (subsidiary_legislation_id) ON DELETE CASCADE,
    schedule_order            integer NOT NULL,
    schedule_type             text    NOT NULL DEFAULT 'SCHEDULE', -- 'SCHEDULE' | 'APPENDIX' | 'FORM'
    schedule_label            text,                                -- e.g. 'FIRST SCHEDULE', 'LAMPIRAN A'
    schedule_title            text,
    content_text              text,
    content_html              text,
    active                    boolean     NOT NULL DEFAULT true,
    deleted_at                timestamptz,
    created_at                timestamptz NOT NULL DEFAULT now(),
    created_by                uuid        NOT NULL,
    updated_at                timestamptz NOT NULL DEFAULT now(),
    updated_by                uuid        NOT NULL
);

CREATE TABLE IF NOT EXISTS subsidiary.subsidiary_schedule_table (
    subsidiary_schedule_table_id uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    subsidiary_schedule_id       uuid NOT NULL
        REFERENCES subsidiary.subsidiary_schedule (subsidiary_schedule_id) ON DELETE CASCADE,
    table_order                  integer NOT NULL,
    table_title                  text,
    row_count                    integer NOT NULL DEFAULT 0,
    col_count                    integer NOT NULL DEFAULT 0,
    table_html                   text,
    table_json                   jsonb,
    active                       boolean     NOT NULL DEFAULT true,
    deleted_at                   timestamptz,
    created_at                   timestamptz NOT NULL DEFAULT now(),
    created_by                   uuid        NOT NULL,
    updated_at                   timestamptz NOT NULL DEFAULT now(),
    updated_by                   uuid        NOT NULL
);

-- =====================================================
-- UPLOADED PDF & SCANNED PDF TABLES
-- =====================================================

CREATE TABLE IF NOT EXISTS subsidiary.subsidiary_document_files (
    subsidiary_document_file_id uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    subsidiary_legislation_id   uuid NOT NULL
        REFERENCES subsidiary.subsidiary_legislation (subsidiary_legislation_id) ON DELETE RESTRICT,
    extraction_status_id        uuid NOT NULL
        REFERENCES lookup.extraction_statuses (extraction_status_id) ON DELETE RESTRICT,
    original_file_name          text   NOT NULL,
    storage_key                 text   NOT NULL,
    media_type                  text   NOT NULL DEFAULT 'application/pdf',
    byte_count                  bigint CHECK (byte_count IS NULL OR byte_count >= 0),
    sha256_digest               bytea  CHECK (sha256_digest IS NULL OR octet_length(sha256_digest) = 32),
    active                      boolean     NOT NULL DEFAULT true,
    deleted_at                  timestamptz,
    created_at                  timestamptz NOT NULL DEFAULT now(),
    created_by                  uuid        NOT NULL,
    updated_at                  timestamptz NOT NULL DEFAULT now(),
    updated_by                  uuid        NOT NULL
);

CREATE TABLE IF NOT EXISTS subsidiary.scanned_pdf_documents (
    scanned_pdf_document_id     uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    subsidiary_document_file_id uuid NOT NULL
        REFERENCES subsidiary.subsidiary_document_files (subsidiary_document_file_id) ON DELETE CASCADE,
    extraction_status_id        uuid NOT NULL
        REFERENCES lookup.extraction_statuses (extraction_status_id) ON DELETE RESTRICT,
    physical_page_count         integer CHECK (physical_page_count IS NULL OR physical_page_count > 0),
    ocr_engine_name             text,
    ocr_engine_version          text,
    has_searchable_text         boolean     NOT NULL DEFAULT false,
    active                      boolean     NOT NULL DEFAULT true,
    deleted_at                  timestamptz,
    created_at                  timestamptz NOT NULL DEFAULT now(),
    created_by                  uuid        NOT NULL,
    updated_at                  timestamptz NOT NULL DEFAULT now(),
    updated_by                  uuid        NOT NULL
);

CREATE TABLE IF NOT EXISTS subsidiary.scanned_pdf_pages (
    scanned_pdf_page_id         uuid DEFAULT gen_random_uuid() PRIMARY KEY,
    scanned_pdf_document_id     uuid NOT NULL
        REFERENCES subsidiary.scanned_pdf_documents (scanned_pdf_document_id) ON DELETE CASCADE,
    physical_page_number        integer NOT NULL CHECK (physical_page_number > 0),
    image_storage_key           text,
    ocr_text                    text,
    ocr_confidence              numeric(5,4)
        CHECK (ocr_confidence IS NULL OR ocr_confidence BETWEEN 0 AND 1),
    requires_manual_review      boolean     NOT NULL DEFAULT true,
    active                      boolean     NOT NULL DEFAULT true,
    deleted_at                  timestamptz,
    created_at                  timestamptz NOT NULL DEFAULT now(),
    created_by                  uuid        NOT NULL,
    updated_at                  timestamptz NOT NULL DEFAULT now(),
    updated_by                  uuid        NOT NULL
);

-- =====================================================
-- UNIQUE & ORDERING INDEXES (soft-delete aware)
-- =====================================================

CREATE UNIQUE INDEX IF NOT EXISTS uq_sub_preamble_order
    ON subsidiary.subsidiary_preamble (subsidiary_legislation_id, para_order) WHERE deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_sub_section_order
    ON subsidiary.subsidiary_section (subsidiary_legislation_id, section_order) WHERE deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_sub_section_para_order
    ON subsidiary.subsidiary_section_para (subsidiary_section_id, para_order) WHERE deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_sub_schedule_order
    ON subsidiary.subsidiary_schedule (subsidiary_legislation_id, schedule_order) WHERE deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_sub_schedule_table_order
    ON subsidiary.subsidiary_schedule_table (subsidiary_schedule_id, table_order) WHERE deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_sub_doc_files_storage_key
    ON subsidiary.subsidiary_document_files (storage_key) WHERE deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_sub_scanned_pdf_documents_file
    ON subsidiary.scanned_pdf_documents (subsidiary_document_file_id) WHERE deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_sub_scanned_pdf_pages_number
    ON subsidiary.scanned_pdf_pages (scanned_pdf_document_id, physical_page_number) WHERE deleted_at IS NULL;

-- =====================================================
-- LOOKUP & FULL-TEXT SEARCH INDEXES
-- =====================================================

CREATE INDEX IF NOT EXISTS idx_sub_leg_pu_kind      ON subsidiary.subsidiary_legislation (pu_kind);
CREATE INDEX IF NOT EXISTS idx_sub_leg_number       ON subsidiary.subsidiary_legislation (number);
CREATE INDEX IF NOT EXISTS idx_sub_leg_gazette_date ON subsidiary.subsidiary_legislation (gazette_date);
CREATE INDEX IF NOT EXISTS idx_sub_leg_in_force     ON subsidiary.subsidiary_legislation (in_force_from);
CREATE INDEX IF NOT EXISTS idx_sub_leg_principal    ON subsidiary.subsidiary_legislation (principal_act_no);
CREATE INDEX IF NOT EXISTS idx_sub_leg_created_by   ON subsidiary.subsidiary_legislation (created_by);

CREATE INDEX IF NOT EXISTS idx_sub_leg_active ON subsidiary.subsidiary_legislation (subsidiary_legislation_id)
    WHERE deleted_at IS NULL AND active;

CREATE INDEX IF NOT EXISTS idx_sub_title_fts
    ON subsidiary.subsidiary_legislation USING gin (to_tsvector('english', coalesce(title, '')));

CREATE INDEX IF NOT EXISTS idx_sub_preamble_fts
    ON subsidiary.subsidiary_preamble USING gin (to_tsvector('english', coalesce(content, '')));

CREATE INDEX IF NOT EXISTS idx_sub_section_title_fts
    ON subsidiary.subsidiary_section USING gin (to_tsvector('english', coalesce(section_title, '')));

CREATE INDEX IF NOT EXISTS idx_sub_section_para_fts
    ON subsidiary.subsidiary_section_para USING gin (to_tsvector('english', coalesce(content, '')));

CREATE INDEX IF NOT EXISTS idx_sub_schedule_fts
    ON subsidiary.subsidiary_schedule USING gin (to_tsvector('english', coalesce(content_text, '')));
