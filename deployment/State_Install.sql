-- Combined State tables and menu for an initialized XMLTagger database.
-- PostgreSQL. Review and apply separately before enabling record storage.
-- The application does not execute this script at startup.
BEGIN;
CREATE SCHEMA IF NOT EXISTS state;

CREATE TABLE IF NOT EXISTS state.states (
    code text PRIMARY KEY,
    name text UNIQUE NOT NULL
);
INSERT INTO state.states(code,name) VALUES
 ('A','Perak'),('B','Selangor'),('C','Pahang'),('D','Kelantan'),('J','Johor'),
 ('K','Kedah'),('M','Melaka'),('N','Negeri Sembilan'),('P','Pulau Pinang'),
 ('Q','Sarawak'),('R','Perlis'),('S','Sabah'),('T','Terengganu')
ON CONFLICT (code) DO NOTHING;

CREATE TABLE IF NOT EXISTS state.document_types (
    code text PRIMARY KEY,
    name text NOT NULL
);
INSERT INTO state.document_types(code,name) VALUES
 ('STATEENACTMENT','Enactment'),('STATEAMENDING','Enactment Enhancement'),
 ('STATECONSTITUTION','Constitution'),('STATESUBSIDIARY','Subsidiary')
ON CONFLICT (code) DO NOTHING;

-- One source PDF may produce several instruments.
CREATE TABLE IF NOT EXISTS state.document_files (
    id uuid PRIMARY KEY,
    file_name text NOT NULL,
    pdf bytea NOT NULL,
    uploaded_by uuid NOT NULL,
    uploaded_at timestamptz NOT NULL DEFAULT now()
);
CREATE TABLE IF NOT EXISTS state.legislation (
    id uuid PRIMARY KEY,
    file_id uuid NOT NULL REFERENCES state.document_files(id),
    state_code text NOT NULL REFERENCES state.states(code),
    kind text NOT NULL REFERENCES state.document_types(code),
    language text NOT NULL CHECK (language IN ('ENGLISH','MALAY')),
    document_year integer CHECK (document_year BETWEEN 1000 AND 9999),
    number text NOT NULL,
    title text NOT NULL,
    xml_name text NOT NULL,
    xml_content text NOT NULL,
    warnings text NOT NULL DEFAULT '',
    status text NOT NULL DEFAULT 'NEEDS_REVIEW' CHECK (status IN ('NEEDS_REVIEW','REVIEWED')),
    created_at timestamptz NOT NULL DEFAULT now(),
    deleted_at timestamptz,
    revision integer NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX IF NOT EXISTS state_live_document ON state.legislation(xml_name) WHERE deleted_at IS NULL;
CREATE INDEX IF NOT EXISTS state_search ON state.legislation(state_code,kind,document_year) WHERE deleted_at IS NULL;
CREATE INDEX IF NOT EXISTS state_recent ON state.legislation(created_at DESC,id) WHERE deleted_at IS NULL;

CREATE TABLE IF NOT EXISTS state.preamble (
    legislation_id uuid PRIMARY KEY REFERENCES state.legislation(id),
    content text NOT NULL
);
CREATE TABLE IF NOT EXISTS state.amendment (
    legislation_id uuid PRIMARY KEY REFERENCES state.legislation(id),
    principal_number text, principal_title text, principal_reference text
);
CREATE TABLE IF NOT EXISTS state.sections (
    legislation_id uuid REFERENCES state.legislation(id),
    ordinal integer NOT NULL,
    number text, title text, content text NOT NULL,
    PRIMARY KEY (legislation_id, ordinal)
);
CREATE TABLE IF NOT EXISTS state.paragraphs (
    legislation_id uuid NOT NULL, section_ordinal integer NOT NULL,
    ordinal integer NOT NULL, content text NOT NULL,
    PRIMARY KEY (legislation_id, section_ordinal, ordinal),
    FOREIGN KEY (legislation_id, section_ordinal) REFERENCES state.sections(legislation_id, ordinal)
);
CREATE TABLE IF NOT EXISTS state.schedules (
    legislation_id uuid REFERENCES state.legislation(id),
    ordinal integer NOT NULL, content text NOT NULL,
    PRIMARY KEY (legislation_id, ordinal)
);
CREATE TABLE IF NOT EXISTS state.schedule_tables (
    legislation_id uuid NOT NULL, schedule_ordinal integer NOT NULL,
    ordinal integer NOT NULL, content text NOT NULL,
    PRIMARY KEY (legislation_id, schedule_ordinal, ordinal),
    FOREIGN KEY (legislation_id, schedule_ordinal) REFERENCES state.schedules(legislation_id, ordinal)
);
CREATE TABLE IF NOT EXISTS state.subsidiary (
    legislation_id uuid PRIMARY KEY REFERENCES state.legislation(id),
    parent_reference text
);
CREATE TABLE IF NOT EXISTS state.subsidiary_forms (
    legislation_id uuid REFERENCES state.subsidiary(legislation_id),
    ordinal integer NOT NULL, kind text NOT NULL CHECK (kind IN ('FORM','APPLICATION')),
    content text NOT NULL, PRIMARY KEY (legislation_id, ordinal)
);
CREATE TABLE IF NOT EXISTS state.review_history (
    legislation_id uuid REFERENCES state.legislation(id),
    revision integer NOT NULL, actor_id uuid NOT NULL,
    action text NOT NULL, note text NOT NULL,
    previous_title text NOT NULL, new_title text NOT NULL,
    reviewed_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (legislation_id, revision)
);

INSERT INTO user_mgmt.menu_groups(menu_group_id,group_code,group_name,group_order,is_active,created_at,updated_at)
SELECT gen_random_uuid(),'state_legislation','State Legislation',32,true,now(),now()
WHERE NOT EXISTS (SELECT 1 FROM user_mgmt.menu_groups WHERE lower(group_name)='state legislation' OR lower(group_code)='state_legislation')
ON CONFLICT DO NOTHING;

WITH desired(code,label,icon,route,ordering) AS (
    VALUES ('state_tagger','State Legislation Tagger','ti-file-code','/StateLegislation',10),
           ('state_records','State Records','ti-database','/StateLegislation/Records',20)
), added AS (
    INSERT INTO user_mgmt.screens
        (screen_id,screen_code,screen_name,screen_group,group_order,icon_name,
         route_path,sort_order,is_active,created_at,updated_at)
    SELECT gen_random_uuid(),code,label,'State Legislation',32,icon,route,ordering,true,now(),now()
    FROM desired d WHERE NOT EXISTS (
        SELECT 1 FROM user_mgmt.screens s WHERE lower(s.screen_code)=d.code
    )
    ON CONFLICT DO NOTHING RETURNING screen_id
)
INSERT INTO user_mgmt.role_screen_permissions
    (rsp_id,role_id,screen_id,perm_level,created_at,updated_at)
SELECT gen_random_uuid(),r.role_id,a.screen_id,
    CASE WHEN r.role_code='admin' THEN 'admin'
         WHEN r.role_code IN ('editor','senior_editor') THEN 'edit'
         ELSE 'view' END,now(),now()
FROM added a CROSS JOIN user_mgmt.roles r;
COMMIT;
