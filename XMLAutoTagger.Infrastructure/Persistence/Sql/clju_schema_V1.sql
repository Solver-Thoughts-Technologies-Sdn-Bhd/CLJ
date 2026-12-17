-- =====================================================================================
-- CLJU CASE-LAW SCHEMA (Fixed & Idempotent)
-- Schemas: case_law (shared lookups) and caselaw.
-- Links to lookup.jurisdictions and lookup.extraction_statuses.
-- All tables end with the six audit/lifecycle columns.
-- =====================================================================================
BEGIN;
CREATE SCHEMA IF NOT EXISTS caselawlookup;
CREATE SCHEMA IF NOT EXISTS caselaw;

-- language only english and Bahasa Malaysia only

CREATE TABLE IF NOT EXISTS caselawlookup.languages (
    language_id uuid NOT NULL DEFAULT gen_random_uuid(),
    language_code text NOT NULL,
    language_name text NOT NULL,
    xml_language_label text NOT NULL,
    display_order integer NOT NULL DEFAULT 0,
    active boolean NOT NULL DEFAULT true,
    deleted_at timestamptz,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by uuid NOT NULL,
    updated_at timestamptz NOT NULL DEFAULT now(),
    updated_by uuid NOT NULL,
    CONSTRAINT pk_languages PRIMARY KEY (language_id)
);
COMMENT ON TABLE caselawlookup.languages IS 'Languages; xml_language_label is the value of the LANGUAGE element in the source XML (ENGLISH, MALAYSIAN).';
CREATE UNIQUE INDEX IF NOT EXISTS uq_languages_code ON caselawlookup.languages (language_code) WHERE deleted_at IS NULL;
CREATE UNIQUE INDEX IF NOT EXISTS uq_languages_xml_label ON caselawlookup.languages (xml_language_label) WHERE deleted_at IS NULL;

-- list of available coursts in Malaysia.
-- This has to be categorized as high courts, court of appeal etc. Based on the items in the dropdown list we have to add this.

CREATE TABLE IF NOT EXISTS caselawlookup.courts (
    court_id uuid NOT NULL DEFAULT gen_random_uuid(),
    court_code text NOT NULL,
    court_name text NOT NULL,
    language_id uuid,
    display_order integer NOT NULL DEFAULT 0,
    active boolean NOT NULL DEFAULT true,
    deleted_at timestamptz,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by uuid NOT NULL,
    updated_at timestamptz NOT NULL DEFAULT now(),
    updated_by uuid NOT NULL,
    CONSTRAINT pk_courts PRIMARY KEY (court_id),
    CONSTRAINT fk_courts_language_id FOREIGN KEY (language_id) REFERENCES caselawlookup.languages (language_id) ON DELETE RESTRICT
);
COMMENT ON TABLE caselawlookup.courts IS 'Normalized courts (name as printed in the COURT element).';
CREATE UNIQUE INDEX IF NOT EXISTS uq_courts_code ON caselawlookup.courts (court_code) WHERE deleted_at IS NULL;
CREATE INDEX IF NOT EXISTS ix_courts_language_id ON caselawlookup.courts (language_id);

-- party roles details - PLAINTIFF, DEFENDANT, APPELLANT, RESPONDENT

CREATE TABLE IF NOT EXISTS caselawlookup.party_roles (
    party_role_id uuid NOT NULL DEFAULT gen_random_uuid(),
    party_role_code text NOT NULL,
    party_role_name text NOT NULL,
    party_role_name_ms text,
    display_order integer NOT NULL DEFAULT 0,
    active boolean NOT NULL DEFAULT true,
    deleted_at timestamptz,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by uuid NOT NULL,
    updated_at timestamptz NOT NULL DEFAULT now(),
    updated_by uuid NOT NULL,
    CONSTRAINT pk_party_roles PRIMARY KEY (party_role_id)
);
COMMENT ON TABLE caselawlookup.party_roles IS 'Party roles (Plaintiff/Plaintif, Appellant/Perayu ...).';
CREATE UNIQUE INDEX IF NOT EXISTS uq_party_roles_code ON caselawlookup.party_roles (party_role_code) WHERE deleted_at IS NULL;

-- We have to add all the judge name and details in this table.

CREATE TABLE IF NOT EXISTS caselawlookup.judges (
    judge_id uuid NOT NULL DEFAULT gen_random_uuid(),
    judge_name text NOT NULL,
    active boolean NOT NULL DEFAULT true,
    deleted_at timestamptz,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by uuid NOT NULL,
    updated_at timestamptz NOT NULL DEFAULT now(),
    updated_by uuid NOT NULL,
    CONSTRAINT pk_judges PRIMARY KEY (judge_id)
);
COMMENT ON TABLE caselawlookup.judges IS 'Judges by normalized name (designation suffix removed).';
CREATE UNIQUE INDEX IF NOT EXISTS uq_judges_name ON caselawlookup.judges (judge_name) WHERE deleted_at IS NULL;

-- No need to over engineer this with prefix format for now.
-- lets consider to have this in future
CREATE TABLE IF NOT EXISTS caselaw.case_number_prefix_types (
    case_number_prefix_type_id uuid NOT NULL DEFAULT gen_random_uuid(),
    case_number_prefix_type_code text NOT NULL,
    case_number_prefix_type_name text NOT NULL,
    printed_label text NOT NULL,
    language_id uuid,
    display_order integer NOT NULL DEFAULT 0,
    active boolean NOT NULL DEFAULT true,
    deleted_at timestamptz,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by uuid NOT NULL,
    updated_at timestamptz NOT NULL DEFAULT now(),
    updated_by uuid NOT NULL,
    CONSTRAINT pk_case_number_prefix_types PRIMARY KEY (case_number_prefix_type_id),
    CONSTRAINT fk_case_number_prefix_types_language_id FOREIGN KEY (language_id) REFERENCES caselawlookup.languages (language_id) ON DELETE RESTRICT
);
COMMENT ON TABLE caselaw.case_number_prefix_types IS 'Prefix inside CASENUMBER, e.g. SUIT NO. / RAYUAN NO.';
CREATE UNIQUE INDEX IF NOT EXISTS uq_case_number_prefix_types_code ON caselaw.case_number_prefix_types (case_number_prefix_type_code) WHERE deleted_at IS NULL;
CREATE INDEX IF NOT EXISTS ix_case_number_prefix_types_language_id ON caselaw.case_number_prefix_types (language_id);

-- master file for judge designation
-- JUDGE, JUDICIAL_COMMISSIONER, CORAM_MEMBER
 
CREATE TABLE IF NOT EXISTS caselaw.judge_designations (
    judge_designation_id uuid NOT NULL DEFAULT gen_random_uuid(),
    judge_designation_code text NOT NULL,
    judge_designation_name text NOT NULL,
    judge_designation_name_ms text,
    suffix_en text,
    suffix_ms text,
    display_order integer NOT NULL DEFAULT 0,
    active boolean NOT NULL DEFAULT true,
    deleted_at timestamptz,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by uuid NOT NULL,
    updated_at timestamptz NOT NULL DEFAULT now(),
    updated_by uuid NOT NULL,
    CONSTRAINT pk_judge_designations PRIMARY KEY (judge_designation_id)
);
COMMENT ON TABLE caselaw.judge_designations IS 'Judge designations and the suffix used in the JUDGE element (J, JC, PK).';
CREATE UNIQUE INDEX IF NOT EXISTS uq_judge_designations_code ON caselaw.judge_designations (judge_designation_code) WHERE deleted_at IS NULL;

-- this is to add the case status
-- IMPORTED, REVIEWED, PUBLISHED
-- this may usful in the future
CREATE TABLE IF NOT EXISTS caselaw.case_status (
    case_status_id uuid NOT NULL DEFAULT gen_random_uuid(),
    case_status_code text NOT NULL,
    case_status_name text NOT NULL,
    display_order integer NOT NULL DEFAULT 0,
    active boolean NOT NULL DEFAULT true,
    deleted_at timestamptz,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by uuid NOT NULL,
    updated_at timestamptz NOT NULL DEFAULT now(),
    updated_by uuid NOT NULL,
    CONSTRAINT pk_case_status PRIMARY KEY (case_status_id)
);
COMMENT ON TABLE caselaw.case_status IS 'Lifecycle of a CLJU case record.';
CREATE UNIQUE INDEX IF NOT EXISTS uq_case_status_code ON caselaw.case_status (case_status_code) WHERE deleted_at IS NULL;

--
CREATE TABLE IF NOT EXISTS caselaw.cases (
    case_id uuid NOT NULL DEFAULT gen_random_uuid(),
    jurisdiction_id uuid NOT NULL,
    language_id uuid NOT NULL,
    case_status_id uuid NOT NULL,
    publication_type text NOT NULL DEFAULT 'CLJU',
    judgement_date date,
    active boolean NOT NULL DEFAULT true,
    deleted_at timestamptz,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by uuid NOT NULL,
    updated_at timestamptz NOT NULL DEFAULT now(),
    updated_by uuid NOT NULL,
    CONSTRAINT pk_cases PRIMARY KEY (case_id),
    CONSTRAINT fk_cases_jurisdiction_id FOREIGN KEY (jurisdiction_id) REFERENCES lookup.jurisdictions (jurisdiction_id) ON DELETE RESTRICT,
    CONSTRAINT fk_cases_language_id FOREIGN KEY (language_id) REFERENCES caselawlookup.languages (language_id) ON DELETE RESTRICT,
    CONSTRAINT fk_cases_case_status_id FOREIGN KEY (case_status_id) REFERENCES caselaw.case_status (case_status_id) ON DELETE RESTRICT,
    CONSTRAINT ck_cases_publication_type CHECK (publication_type IN ('CLJU', 'ILRU', 'SMCU', 'OTHER'))
);
ALTER TABLE caselaw.cases ADD COLUMN IF NOT EXISTS publication_type text NOT NULL DEFAULT 'CLJU';
COMMENT ON TABLE caselaw.cases IS 'Master record of one logical case (CLJU, ILRU, or SMCU). language_id = primary display language.';
CREATE INDEX IF NOT EXISTS ix_cases_jurisdiction_id ON caselaw.cases (jurisdiction_id);
CREATE INDEX IF NOT EXISTS ix_cases_language_id ON caselaw.cases (language_id);
CREATE INDEX IF NOT EXISTS ix_cases_case_status_id ON caselaw.cases (case_status_id);
CREATE INDEX IF NOT EXISTS ix_cases_publication_type ON caselaw.cases (publication_type) WHERE deleted_at IS NULL;

CREATE TABLE IF NOT EXISTS caselaw.case_language_variants (
    case_language_variant_id uuid NOT NULL DEFAULT gen_random_uuid(),
    case_id uuid NOT NULL,
    language_id uuid NOT NULL,
    court_id uuid,
    citation_number text,
    citation_text text,
    award_number text,
    pdf_path text,
    xml_language_label text,
    xml_category_raw text,
    xml_website_list_raw text,
    country text,
    judgement_date_raw text,
    document_reference text,
    case_number_raw text NOT NULL, -- [SUIT NO.: WA-22IP-39-07/2023]
    case_number_value text NOT NULL, -- WA-22IP-39-07/2023
    case_number_display text NOT NULL, -- SUIT NO.: WA-22IP-39-07/2023
    court_raw_text text NOT NULL, -- IN THE HIGH COURT OF MALAYA IN KUALA LUMPUR
    court_normalized_text text NOT NULL, -- HIGH COURT MALAYA, KUALA LUMPUR
    state_raw_text text, -- IN THE STATE OF WILAYAH PERSEKUTUAN, MALAYSIA
    division_text text, -- INTELLECTUAL PROPERTY DIVISION
    counsel_text text,
    source_timestamp timestamptz,
    is_primary boolean NOT NULL DEFAULT false,
    active boolean NOT NULL DEFAULT true,
    deleted_at timestamptz,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by uuid NOT NULL,
    updated_at timestamptz NOT NULL DEFAULT now(),
    updated_by uuid NOT NULL,
    CONSTRAINT pk_case_language_variants PRIMARY KEY (case_language_variant_id),
    CONSTRAINT fk_case_language_variants_case_id FOREIGN KEY (case_id) REFERENCES caselaw.cases (case_id) ON DELETE RESTRICT,
    CONSTRAINT fk_case_language_variants_language_id FOREIGN KEY (language_id) REFERENCES caselawlookup.languages (language_id) ON DELETE RESTRICT,
    CONSTRAINT fk_case_language_variants_court_id FOREIGN KEY (court_id) REFERENCES caselawlookup.courts (court_id) ON DELETE RESTRICT
);
ALTER TABLE caselaw.case_language_variants ADD COLUMN IF NOT EXISTS award_number text;
COMMENT ON TABLE caselaw.case_language_variants IS 'One row per source XML/PDF (one language rendering of a case). Language-specific child tables hang off this table.';

-- case 1
-- 'PLAINTIFF', 'TECK HUAT (K.L) COMPANY SDN BHD', 1, 1, 'Company No.', '196101000031 (4086-K)'
-- 'DEFENDANTS', 'OBH TRADING SDN BHD', 2, 1, 'Company No.', '200401025172 [663679-M]'
-- 'DEFENDANTS', 'OOI BENG HUAT FOOD INDUSTRIES SDN BHD', 3, 2, 'Company No.', '198301016495 [111904-D]'
-- case 2
-- 'PERAYU', 'THE GREAT FUMA GROUP SDN BHD', 1, 1, 'No. Pendaftaran Syarikat', '202001009693 (1366013-V)'
-- 'RESPONDEN', 'HAINAN HENGDE IMPORT AND EXPORT TRADE CO LTD', 2, 1, 'No. Pendaftaran Syarikat Negara China', '460110000007159'
CREATE TABLE IF NOT EXISTS caselaw.case_parties (
    case_party_id uuid NOT NULL DEFAULT gen_random_uuid(),
    case_language_variant_id uuid NOT NULL,
    party_role_id uuid NOT NULL,
    party_role_raw_text text,
    party_name text NOT NULL,
    party_order integer NOT NULL,
    role_sequence integer NOT NULL DEFAULT 1,
    registration_label_text text,
    registration_no_text text,
    active boolean NOT NULL DEFAULT true,
    deleted_at timestamptz,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by uuid NOT NULL,
    updated_at timestamptz NOT NULL DEFAULT now(),
    updated_by uuid NOT NULL,
    CONSTRAINT pk_case_parties PRIMARY KEY (case_party_id),
    CONSTRAINT fk_case_parties_case_language_variant_id FOREIGN KEY (case_language_variant_id) REFERENCES caselaw.case_language_variants (case_language_variant_id) ON DELETE RESTRICT,
    CONSTRAINT fk_case_parties_party_role_id FOREIGN KEY (party_role_id) REFERENCES caselawlookup.party_roles (party_role_id) ON DELETE RESTRICT
);
COMMENT ON TABLE caselaw.case_parties IS 'Parties parsed from the TITLEPARTY table, in printed order. role_sequence = 1..n within a role.';
CREATE UNIQUE INDEX IF NOT EXISTS uq_case_parties_order ON caselaw.case_parties (case_language_variant_id, party_order) WHERE deleted_at IS NULL;
CREATE INDEX IF NOT EXISTS ix_case_parties_party_role_id ON caselaw.case_parties (party_role_id);

--  'TECK HUAT (K.L) COMPANY SDN BHD v. OBH TRADING SDN BHD & ANOR', 'TECK HUAT (K.L) COMPANY SDN BHD v. OBH TRADING SDN BHD & ANOR', 'v.', '& ANOR', 'c0ffee00-0000-0000-0025-000000000001', 'c0ffee00-0000-0000-0025-000000000002', 2, true

CREATE TABLE IF NOT EXISTS caselaw.case_titles (
    case_title_id uuid NOT NULL DEFAULT gen_random_uuid(),
    case_language_variant_id uuid NOT NULL,
    title_text text NOT NULL,
    xml_title_text text,
    title_connector text NOT NULL,
    anor_suffix_text text,
    lead_case_party_id uuid NOT NULL,
    opposing_case_party_id uuid NOT NULL,
    opposing_party_count integer NOT NULL,
    anor_applied boolean NOT NULL DEFAULT false,
    active boolean NOT NULL DEFAULT true,
    deleted_at timestamptz,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by uuid NOT NULL,
    updated_at timestamptz NOT NULL DEFAULT now(),
    updated_by uuid NOT NULL,
    CONSTRAINT pk_case_titles PRIMARY KEY (case_title_id),
    CONSTRAINT fk_case_titles_case_language_variant_id FOREIGN KEY (case_language_variant_id) REFERENCES caselaw.case_language_variants (case_language_variant_id) ON DELETE RESTRICT,
    CONSTRAINT fk_case_titles_lead_case_party_id FOREIGN KEY (lead_case_party_id) REFERENCES caselaw.case_parties (case_party_id) ON DELETE RESTRICT,
    CONSTRAINT fk_case_titles_opposing_case_party_id FOREIGN KEY (opposing_case_party_id) REFERENCES caselaw.case_parties (case_party_id) ON DELETE RESTRICT,
    CONSTRAINT ck_case_titles_count CHECK (opposing_party_count >= 1),
    CONSTRAINT ck_case_titles_anor CHECK (anor_applied = (opposing_party_count > 1))
);
COMMENT ON TABLE caselaw.case_titles IS 'Generated title with provenance. title = lead party + connector + first opposing party [+ anor suffix when opposing_party_count > 1]. Role-named FKs (lead_/opposing_) cannot share the PK name.';
CREATE UNIQUE INDEX IF NOT EXISTS uq_case_titles_variant ON caselaw.case_titles (case_language_variant_id) WHERE deleted_at IS NULL;
CREATE INDEX IF NOT EXISTS ix_case_titles_lead_case_party_id ON caselaw.case_titles (lead_case_party_id);
CREATE INDEX IF NOT EXISTS ix_case_titles_opposing_case_party_id ON caselaw.case_titles (opposing_case_party_id);

-- 
CREATE TABLE IF NOT EXISTS caselaw.case_judges (
    case_judge_id uuid NOT NULL DEFAULT gen_random_uuid(),
    case_language_variant_id uuid NOT NULL,
    judge_id uuid NOT NULL,
    judge_designation_id uuid NOT NULL,
    judge_raw_text text NOT NULL,
    judge_suffix_text text,
    court_location_text text,
    judge_order integer NOT NULL DEFAULT 1,
    active boolean NOT NULL DEFAULT true,
    deleted_at timestamptz,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by uuid NOT NULL,
    updated_at timestamptz NOT NULL DEFAULT now(),
    updated_by uuid NOT NULL,
    CONSTRAINT pk_case_judges PRIMARY KEY (case_judge_id),
    CONSTRAINT fk_case_judges_case_language_variant_id FOREIGN KEY (case_language_variant_id) REFERENCES caselaw.case_language_variants (case_language_variant_id) ON DELETE RESTRICT,
    CONSTRAINT fk_case_judges_judge_id FOREIGN KEY (judge_id) REFERENCES caselawlookup.judges (judge_id) ON DELETE RESTRICT,
    CONSTRAINT fk_case_judges_judge_designation_id FOREIGN KEY (judge_designation_id) REFERENCES caselaw.judge_designations (judge_designation_id) ON DELETE RESTRICT
);
COMMENT ON TABLE caselaw.case_judges IS 'JUDGE element (name + suffix) and the signature-block court location.';
CREATE UNIQUE INDEX IF NOT EXISTS uq_case_judges_order ON caselaw.case_judges (case_language_variant_id, judge_order) WHERE deleted_at IS NULL;
CREATE INDEX IF NOT EXISTS ix_case_judges_judge_id ON caselaw.case_judges (judge_id);
CREATE INDEX IF NOT EXISTS ix_case_judges_judge_designation_id ON caselaw.case_judges (judge_designation_id);

-- Judgment body paragraphs / headings / citations
CREATE TABLE IF NOT EXISTS caselaw.case_paragraphs (
    case_paragraph_id uuid NOT NULL DEFAULT gen_random_uuid(),
    case_language_variant_id uuid NOT NULL,
    paragraph_order integer NOT NULL,
    paragraph_no text,
    element_type text NOT NULL DEFAULT 'P',
    content text NOT NULL,
    active boolean NOT NULL DEFAULT true,
    deleted_at timestamptz,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by uuid NOT NULL,
    updated_at timestamptz NOT NULL DEFAULT now(),
    updated_by uuid NOT NULL,
    CONSTRAINT pk_case_paragraphs PRIMARY KEY (case_paragraph_id),
    CONSTRAINT fk_case_paragraphs_variant_id FOREIGN KEY (case_language_variant_id) REFERENCES caselaw.case_language_variants (case_language_variant_id) ON DELETE RESTRICT
);
CREATE UNIQUE INDEX IF NOT EXISTS uq_case_paragraphs_order ON caselaw.case_paragraphs (case_language_variant_id, paragraph_order) WHERE deleted_at IS NULL;
CREATE INDEX IF NOT EXISTS ix_case_paragraphs_fts ON caselaw.case_paragraphs USING gin (to_tsvector('simple', content)) WHERE deleted_at IS NULL;

-- Source PDF & Generated XML storage
CREATE TABLE IF NOT EXISTS caselaw.case_document_files (
    case_document_file_id uuid NOT NULL DEFAULT gen_random_uuid(),
    case_language_variant_id uuid NOT NULL,
    extraction_status_id uuid NOT NULL,
    original_file_name text NOT NULL,
    pdf_storage_path text,
    xml_file_name text,
    xml_content text,
    byte_count bigint NOT NULL DEFAULT 0,
    active boolean NOT NULL DEFAULT true,
    deleted_at timestamptz,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by uuid NOT NULL,
    updated_at timestamptz NOT NULL DEFAULT now(),
    updated_by uuid NOT NULL,
    CONSTRAINT pk_case_document_files PRIMARY KEY (case_document_file_id),
    CONSTRAINT fk_case_document_files_variant_id FOREIGN KEY (case_language_variant_id) REFERENCES caselaw.case_language_variants (case_language_variant_id) ON DELETE RESTRICT,
    CONSTRAINT fk_case_document_files_status_id FOREIGN KEY (extraction_status_id) REFERENCES lookup.extraction_statuses (extraction_status_id) ON DELETE RESTRICT
);
CREATE INDEX IF NOT EXISTS ix_case_document_files_variant_id ON caselaw.case_document_files (case_language_variant_id);

-- Extracted physical-page tables (SMCU / CLJU / ILRU)
CREATE TABLE IF NOT EXISTS caselaw.case_extracted_tables (
    case_extracted_table_id uuid NOT NULL DEFAULT gen_random_uuid(),
    case_language_variant_id uuid NOT NULL,
    page_number integer NOT NULL,
    table_order integer NOT NULL DEFAULT 1,
    table_html text NOT NULL,
    row_count integer NOT NULL DEFAULT 0,
    col_count integer NOT NULL DEFAULT 0,
    active boolean NOT NULL DEFAULT true,
    deleted_at timestamptz,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by uuid NOT NULL,
    updated_at timestamptz NOT NULL DEFAULT now(),
    updated_by uuid NOT NULL,
    CONSTRAINT pk_case_extracted_tables PRIMARY KEY (case_extracted_table_id),
    CONSTRAINT fk_case_extracted_tables_variant_id FOREIGN KEY (case_language_variant_id) REFERENCES caselaw.case_language_variants (case_language_variant_id) ON DELETE RESTRICT
);
CREATE INDEX IF NOT EXISTS ix_case_extracted_tables_variant_id ON caselaw.case_extracted_tables (case_language_variant_id);

-- =====================================================================================
-- IDEMPOTENT SEED DATA
-- =====================================================================================
INSERT INTO caselawlookup.languages (language_code, language_name, xml_language_label, display_order, created_by, updated_by)
VALUES
    ('EN', 'English', 'ENGLISH', 1, '00000000-0000-0000-0000-000000000001', '00000000-0000-0000-0000-000000000001'),
    ('MS', 'Bahasa Malaysia', 'MALAYSIAN', 2, '00000000-0000-0000-0000-000000000001', '00000000-0000-0000-0000-000000000001')
ON CONFLICT DO NOTHING;

INSERT INTO caselawlookup.party_roles (party_role_code, party_role_name, party_role_name_ms, display_order, created_by, updated_by)
VALUES
    ('PLAINTIFF', 'Plaintiff', 'Plaintif', 1, '00000000-0000-0000-0000-000000000001', '00000000-0000-0000-0000-000000000001'),
    ('DEFENDANT', 'Defendant', 'Defendan', 2, '00000000-0000-0000-0000-000000000001', '00000000-0000-0000-0000-000000000001'),
    ('APPELLANT', 'Appellant', 'Perayu', 3, '00000000-0000-0000-0000-000000000001', '00000000-0000-0000-0000-000000000001'),
    ('RESPONDENT', 'Respondent', 'Responden', 4, '00000000-0000-0000-0000-000000000001', '00000000-0000-0000-0000-000000000001'),
    ('APPLICANT', 'Applicant', 'Pemohon', 5, '00000000-0000-0000-0000-000000000001', '00000000-0000-0000-0000-000000000001'),
    ('PROSECUTION', 'Public Prosecutor', 'Pendakwa Raya', 6, '00000000-0000-0000-0000-000000000001', '00000000-0000-0000-0000-000000000001'),
    ('ACCUSED', 'Accused', 'Tertuduh', 7, '00000000-0000-0000-0000-000000000001', '00000000-0000-0000-0000-000000000001')
ON CONFLICT DO NOTHING;

INSERT INTO caselaw.judge_designations (judge_designation_code, judge_designation_name, judge_designation_name_ms, suffix_en, suffix_ms, display_order, created_by, updated_by)
VALUES
    ('JUDGE', 'Judge', 'Hakim', 'J', 'H', 1, '00000000-0000-0000-0000-000000000001', '00000000-0000-0000-0000-000000000001'),
    ('JUDICIAL_COMMISSIONER', 'Judicial Commissioner', 'Pesuruhjaya Kehakiman', 'JC', 'PK', 2, '00000000-0000-0000-0000-000000000001', '00000000-0000-0000-0000-000000000001'),
    ('CHAIRMAN', 'Chairman', 'Pengerusi', 'Chairman', 'Pengerusi', 3, '00000000-0000-0000-0000-000000000001', '00000000-0000-0000-0000-000000000001')
ON CONFLICT DO NOTHING;

INSERT INTO caselaw.case_status (case_status_code, case_status_name, display_order, created_by, updated_by)
VALUES
    ('IMPORTED', 'Imported', 1, '00000000-0000-0000-0000-000000000001', '00000000-0000-0000-0000-000000000001'),
    ('REVIEWED', 'Reviewed', 2, '00000000-0000-0000-0000-000000000001', '00000000-0000-0000-0000-000000000001'),
    ('PUBLISHED', 'Published', 3, '00000000-0000-0000-0000-000000000001', '00000000-0000-0000-0000-000000000001')
ON CONFLICT DO NOTHING;

COMMIT;


