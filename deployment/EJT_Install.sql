-- e-JT Admin | PostgreSQL 14+ | standalone schema | CLJ 8bbfd45
-- Run this entire file in a fresh session as the owning migration role.
-- Reapply only to an unchanged V1 layout. No grants, demo issues or email sends.
-- Existing menu and identity tables stay in user_mgmt. Actor IDs are optional
-- external UUIDs so the schema also works in an independent test database.
-- Use a separate, non-owner application role. See integration notes at end.
BEGIN;
SET LOCAL search_path = pg_catalog;
SET LOCAL lock_timeout = '5s';
DO $guard$
BEGIN
  IF EXISTS (SELECT FROM pg_namespace WHERE nspname='ejt') THEN
    IF to_regclass('ejt.schema_version') IS NULL THEN
      RAISE EXCEPTION 'Existing ejt schema is unmanaged. Review it before installing V1.';
    END IF;
    IF (SELECT count(*) FROM ejt.schema_version) <> 1 OR
       NOT EXISTS (SELECT FROM ejt.schema_version WHERE version=1) THEN
      RAISE EXCEPTION 'Unexpected ejt schema version';
    END IF;
  END IF;
END $guard$;
CREATE SCHEMA IF NOT EXISTS ejt;
CREATE TABLE IF NOT EXISTS ejt.schema_version (
  version integer PRIMARY KEY, installed_at timestamptz NOT NULL DEFAULT now()
);
INSERT INTO ejt.schema_version(version) VALUES(1) ON CONFLICT DO NOTHING;

CREATE TABLE IF NOT EXISTS ejt.templates (
  id text PRIMARY KEY CHECK (id = lower(id) AND btrim(id) <> ''),
  name text NOT NULL, description text NOT NULL, css_class text NOT NULL
);
INSERT INTO ejt.templates VALUES
 ('standard','Standard Legal Format','Serif, justified text, classic law-report look.','jt-standard'),
 ('compact','Compact Format','Smaller type and tight spacing for long judgments.','jt-compact'),
 ('modern','Modern Reader Format','Sans-serif, generous line height for screen reading.','jt-modern')
ON CONFLICT (id) DO NOTHING;

-- One row per EjtIssue. PostgreSQL TOAST stores large bytea/text out of line.
-- Summary queries deliberately omit the binary and HTML fields.
CREATE TABLE IF NOT EXISTS ejt.issues (
  id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  issue_date date NOT NULL,
  year integer NOT NULL CHECK (year BETWEEN 2000 AND 2100 AND year=extract(year FROM issue_date)),
  issue_no varchar(50) NOT NULL CHECK (issue_no ~ '^e-JT [0-9]{1,3}/[0-9]{4}$'),
  issue_name varchar(200) NOT NULL CHECK (issue_name ~ '[^[:space:]]'),
  note varchar(1000) NOT NULL CHECK (note ~ '[^[:space:]]'),
  status text NOT NULL DEFAULT 'Draft' CHECK (status IN ('New','Draft','InReview','Approved')),
  has_extraction boolean NOT NULL DEFAULT false,
  citation text NOT NULL DEFAULT '',
  case_status text NOT NULL DEFAULT 'Active',
  title text NOT NULL DEFAULT '',
  court text NOT NULL DEFAULT '',
  judges text NOT NULL DEFAULT '',
  case_number text NOT NULL DEFAULT '',
  judgment_date text NOT NULL DEFAULT '', -- preserve the extracted legal date string
  subject text NOT NULL DEFAULT '',
  headnotes text NOT NULL DEFAULT '',
  judgment_html text NOT NULL DEFAULT '',
  subject_sections text[] NOT NULL DEFAULT ARRAY[]::text[],
  extraction_warnings text[] NOT NULL DEFAULT ARRAY[]::text[],
  original_file_name text,
  pdf_bytes bytea CHECK (octet_length(pdf_bytes) BETWEEN 1 AND 50000000),
  template_id text REFERENCES ejt.templates(id),
  reviewer_comment text,
  created_by_name text DEFAULT 'User',
  created_by uuid,
  updated_by uuid,
  created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
  updated_at timestamptz NOT NULL DEFAULT clock_timestamp(),
  deleted_at timestamptz,
  revision bigint NOT NULL DEFAULT 1,
  CHECK (status NOT IN ('InReview','Approved') OR (has_extraction AND template_id IS NOT NULL))
);
CREATE UNIQUE INDEX IF NOT EXISTS ejt_issue_no ON ejt.issues(lower(issue_no)) WHERE deleted_at IS NULL;
CREATE INDEX IF NOT EXISTS ejt_recent ON ejt.issues(issue_date DESC,id DESC) WHERE deleted_at IS NULL;
CREATE INDEX IF NOT EXISTS ejt_status ON ejt.issues(status,issue_date DESC,id DESC) WHERE deleted_at IS NULL;
CREATE INDEX IF NOT EXISTS ejt_year ON ejt.issues(year,issue_date DESC,id DESC) WHERE deleted_at IS NULL;

CREATE TABLE IF NOT EXISTS ejt.issue_history (
  issue_id integer REFERENCES ejt.issues(id),
  revision bigint NOT NULL,
  event text NOT NULL CHECK (event IN ('Created','Saved','Submitted','Returned','Approved','Deleted')),
  previous_status text, status text NOT NULL, reviewer_comment text,
  actor_id uuid, occurred_at timestamptz NOT NULL,
  PRIMARY KEY(issue_id,revision)
);

-- Optional distribution outbox. No SMTP credentials, recipient lists or worker are seeded.
CREATE TABLE IF NOT EXISTS ejt.email_blasts (
  id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  issue_id integer NOT NULL REFERENCES ejt.issues(id),
  request_key uuid NOT NULL UNIQUE, -- reuse this key on a retry
  subject text NOT NULL CHECK (btrim(subject) <> ''),
  body_html text NOT NULL CHECK (btrim(body_html) <> ''),
  queued_by uuid, queued_at timestamptz NOT NULL DEFAULT clock_timestamp()
);
CREATE INDEX IF NOT EXISTS ejt_blast_issue ON ejt.email_blasts(issue_id);
CREATE TABLE IF NOT EXISTS ejt.email_deliveries (
  id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  blast_id bigint NOT NULL REFERENCES ejt.email_blasts(id),
  recipient text NOT NULL CHECK (btrim(recipient) <> '' AND recipient=btrim(recipient)),
  status text NOT NULL DEFAULT 'Pending' CHECK (status IN ('Pending','Sending','Sent','Failed','Cancelled')),
  attempts integer NOT NULL DEFAULT 0 CHECK (attempts>=0),
  next_attempt_at timestamptz NOT NULL DEFAULT now(),
  claimed_at timestamptz, sent_at timestamptz, last_error text, provider_message_id text,
  CHECK ((status='Sent')=(sent_at IS NOT NULL))
);
CREATE UNIQUE INDEX IF NOT EXISTS ejt_one_delivery ON ejt.email_deliveries(blast_id,lower(recipient));
CREATE INDEX IF NOT EXISTS ejt_pending ON ejt.email_deliveries(next_attempt_at,id) WHERE status='Pending';

CREATE OR REPLACE FUNCTION ejt.require_approved() RETURNS trigger
LANGUAGE plpgsql SET search_path=pg_catalog AS $$
BEGIN
  PERFORM 1 FROM ejt.issues WHERE id=NEW.issue_id AND status='Approved' AND deleted_at IS NULL FOR SHARE;
  IF NOT FOUND THEN RAISE EXCEPTION 'Only approved active issues can be distributed'; END IF;
  RETURN NEW;
END $$;
CREATE OR REPLACE TRIGGER ejt_blast_guard BEFORE INSERT OR UPDATE ON ejt.email_blasts
FOR EACH ROW EXECUTE FUNCTION ejt.require_approved();

-- Compare the editable content, excluding server-managed workflow fields.
-- Keep large PDF data out of JSON comparisons and audit rows.
CREATE OR REPLACE FUNCTION ejt.guard_issue() RETURNS trigger
LANGUAGE plpgsql SET search_path=pg_catalog AS $$
DECLARE actor uuid;
BEGIN
  IF TG_OP='DELETE' THEN RAISE EXCEPTION 'Use a soft delete via deleted_at'; END IF;
  IF TG_OP='INSERT' THEN
    IF NEW.status NOT IN ('New','Draft') OR NEW.deleted_at IS NOT NULL THEN
      RAISE EXCEPTION 'Start with New or Draft';
    END IF;
    NEW.revision:=1;
    NEW.created_at:=clock_timestamp();
    NEW.updated_by:=NEW.created_by;
    NEW.reviewer_comment:=NULL;
  ELSE
    IF OLD.deleted_at IS NOT NULL THEN RAISE EXCEPTION 'Deleted issue is locked'; END IF;
    IF (NEW.id,NEW.created_at,NEW.created_by,NEW.created_by_name)
        IS DISTINCT FROM (OLD.id,OLD.created_at,OLD.created_by,OLD.created_by_name) THEN
      RAISE EXCEPTION 'Issue identity and creation details are immutable';
    END IF;
    IF NEW.deleted_at IS NOT NULL THEN
      IF EXISTS (SELECT FROM ejt.email_blasts WHERE issue_id=OLD.id) THEN
        RAISE EXCEPTION 'Retain issues referenced by a distribution';
      END IF;
      actor:=NEW.updated_by;
      NEW:=OLD;
      NEW.updated_by:=actor;
      NEW.deleted_at:=clock_timestamp();
    ELSIF OLD.status='Approved' THEN
      RAISE EXCEPTION 'Approved issue is locked';
    ELSIF OLD.status='InReview' THEN
      IF NEW.status NOT IN ('Draft','Approved') THEN RAISE EXCEPTION 'Return or approve this issue'; END IF;
      IF (NEW.issue_date,NEW.year,NEW.issue_no,NEW.issue_name,NEW.note,NEW.has_extraction,
          NEW.citation,NEW.case_status,NEW.title,NEW.court,NEW.judges,NEW.case_number,
          NEW.judgment_date,NEW.subject,NEW.headnotes,NEW.judgment_html,NEW.subject_sections,
          NEW.extraction_warnings,NEW.original_file_name,NEW.pdf_bytes,NEW.template_id)
        IS DISTINCT FROM
         (OLD.issue_date,OLD.year,OLD.issue_no,OLD.issue_name,OLD.note,OLD.has_extraction,
          OLD.citation,OLD.case_status,OLD.title,OLD.court,OLD.judges,OLD.case_number,
          OLD.judgment_date,OLD.subject,OLD.headnotes,OLD.judgment_html,OLD.subject_sections,
          OLD.extraction_warnings,OLD.original_file_name,OLD.pdf_bytes,OLD.template_id) THEN
        RAISE EXCEPTION 'Return to draft before editing';
      END IF;
      NEW.reviewer_comment:=CASE WHEN NEW.status='Draft' THEN
        coalesce(nullif(btrim(NEW.reviewer_comment),''),'Changes requested by Team Leader.') END;
    ELSIF NEW.status='InReview' THEN NEW.reviewer_comment:=NULL;
    ELSIF NEW.status='Draft' THEN NEW.reviewer_comment:=OLD.reviewer_comment;
    ELSE RAISE EXCEPTION 'Invalid issue transition'; END IF;
    NEW.revision:=OLD.revision+1;
  END IF;
  NEW.updated_at:=clock_timestamp();
  RETURN NEW;
END $$;
CREATE OR REPLACE TRIGGER ejt_issue_guard BEFORE INSERT OR UPDATE OR DELETE ON ejt.issues
FOR EACH ROW EXECUTE FUNCTION ejt.guard_issue();

CREATE OR REPLACE FUNCTION ejt.record_event() RETURNS trigger
LANGUAGE plpgsql SET search_path=pg_catalog AS $$
BEGIN
  INSERT INTO ejt.issue_history(issue_id,revision,event,previous_status,status,reviewer_comment,actor_id,occurred_at)
  VALUES(NEW.id,NEW.revision,CASE
    WHEN TG_OP='INSERT' THEN 'Created'
    WHEN NEW.deleted_at IS NOT NULL THEN 'Deleted'
    WHEN NEW.status='Approved' THEN 'Approved'
    WHEN NEW.status='InReview' THEN 'Submitted'
    WHEN OLD.status='InReview' THEN 'Returned'
    ELSE 'Saved' END,OLD.status,NEW.status,NEW.reviewer_comment,NEW.updated_by,NEW.updated_at);
  RETURN NEW;
END $$;
CREATE OR REPLACE TRIGGER ejt_history AFTER INSERT OR UPDATE ON ejt.issues
FOR EACH ROW EXECUTE FUNCTION ejt.record_event();

CREATE OR REPLACE VIEW ejt.issue_summary AS
SELECT id,issue_date,year,issue_no,issue_name,status,has_extraction,citation,title,court,
       template_id,reviewer_comment,created_by_name,updated_at,case_number,revision
FROM ejt.issues WHERE deleted_at IS NULL;

CREATE OR REPLACE VIEW ejt.issue_detail AS
SELECT i.id,i.issue_date,i.year,i.issue_no,i.issue_name,i.note,i.status,i.has_extraction,
       i.citation,i.case_status,i.title,i.court,i.judges,i.case_number,i.judgment_date,
       i.subject,i.headnotes,i.judgment_html,i.original_file_name,i.pdf_bytes IS NOT NULL AS has_pdf,
       i.template_id,t.css_class AS template_css_class,i.reviewer_comment,i.created_by_name,
       i.created_at,i.updated_at,i.subject_sections,i.extraction_warnings,i.revision
FROM ejt.issues i LEFT JOIN ejt.templates t ON t.id=coalesce(i.template_id,'standard')
WHERE i.deleted_at IS NULL;

CREATE OR REPLACE VIEW ejt.dashboard AS
SELECT count(*)::int AS total,
       (count(*) FILTER (WHERE status IN ('New','Draft')))::int AS draft,
       (count(*) FILTER (WHERE status='InReview'))::int AS in_review,
       (count(*) FILTER (WHERE status='Approved'))::int AS approved
FROM ejt.issue_summary;
CREATE OR REPLACE VIEW ejt.recent_issues AS
SELECT * FROM ejt.issue_summary ORDER BY issue_date DESC,id DESC LIMIT 8;
CREATE OR REPLACE VIEW ejt.approvals AS
SELECT * FROM ejt.issue_summary WHERE status='InReview';
CREATE OR REPLACE VIEW ejt.email_ready AS
SELECT * FROM ejt.issue_summary WHERE status='Approved';

CREATE OR REPLACE FUNCTION ejt.search_issues(p_status text DEFAULT NULL,p_query text DEFAULT NULL,p_year int DEFAULT NULL)
RETURNS SETOF ejt.issue_summary LANGUAGE sql STABLE SET search_path=pg_catalog AS $$
  SELECT s.* FROM ejt.issue_summary s
  WHERE (p_status IS NULL OR s.status=p_status) AND (p_year IS NULL OR s.year=p_year)
    AND (p_query IS NULL OR EXISTS (
      SELECT FROM unnest(ARRAY[s.issue_no,s.issue_name,s.citation,s.title,s.court,s.case_number]) AS f(val)
      WHERE strpos(lower(f.val),lower(btrim(p_query)))>0))
  ORDER BY s.issue_date DESC,s.id DESC
$$;

-- Pass ExtractedEjtData as camelCase JSON. Omitted fields preserve saved content.
-- Include subjectSections and warnings from ExtractionResult when available.
CREATE OR REPLACE FUNCTION ejt.save_content(p_id int,p_revision bigint,p_data jsonb,
    p_actor uuid DEFAULT NULL,p_filename text DEFAULT NULL,p_pdf bytea DEFAULT NULL)
RETURNS bigint LANGUAGE plpgsql SET search_path=pg_catalog AS $$
DECLARE v bigint;
BEGIN
  IF jsonb_typeof(p_data) IS DISTINCT FROM 'object' OR p_data='{}'::jsonb THEN
    RAISE EXCEPTION 'Expected extracted content';
  END IF;
  UPDATE ejt.issues SET
    citation=coalesce(p_data->>'citation',citation),case_status=coalesce(p_data->>'caseStatus',case_status),
    title=coalesce(p_data->>'title',title),court=coalesce(p_data->>'court',court),
    judges=coalesce(p_data->>'judges',judges),case_number=coalesce(p_data->>'caseNumber',case_number),
    judgment_date=coalesce(p_data->>'judgmentDate',judgment_date),subject=coalesce(p_data->>'subject',subject),
    headnotes=coalesce(p_data->>'headnotes',headnotes),judgment_html=coalesce(p_data->>'judgmentHtml',judgment_html),
    template_id=coalesce(nullif(lower(btrim(p_data->>'templateId')),''),template_id,'standard'),
    subject_sections=CASE WHEN p_data ? 'subjectSections'
        THEN ARRAY(SELECT jsonb_array_elements_text(p_data->'subjectSections')) ELSE subject_sections END,
    extraction_warnings=CASE WHEN p_data ? 'warnings'
        THEN ARRAY(SELECT jsonb_array_elements_text(p_data->'warnings')) ELSE extraction_warnings END,
    original_file_name=coalesce(nullif(btrim(p_filename),''),original_file_name),
    pdf_bytes=coalesce(p_pdf,pdf_bytes),updated_by=p_actor,status='Draft',has_extraction=true
  WHERE id=p_id AND revision=p_revision AND status IN ('New','Draft') AND deleted_at IS NULL
  RETURNING revision INTO v;
  IF NOT FOUND THEN RAISE EXCEPTION 'Missing, locked or stale issue'; END IF;
  RETURN v;
END $$;

CREATE OR REPLACE FUNCTION ejt.workflow(p_id int,p_revision bigint,p_action text,
    p_actor uuid DEFAULT NULL,p_comment text DEFAULT NULL)
RETURNS bigint LANGUAGE plpgsql SET search_path=pg_catalog AS $$
DECLARE v bigint;
BEGIN
  UPDATE ejt.issues SET
    status=CASE p_action WHEN 'submit' THEN 'InReview' WHEN 'return' THEN 'Draft'
                         WHEN 'approve' THEN 'Approved' ELSE status END,
    reviewer_comment=p_comment,updated_by=p_actor,
    deleted_at=CASE WHEN p_action='delete' THEN clock_timestamp() END
  WHERE id=p_id AND revision=p_revision AND deleted_at IS NULL AND
    ((p_action='submit' AND status IN ('New','Draft')) OR
     (p_action IN ('return','approve') AND status='InReview') OR p_action='delete')
  RETURNING revision INTO v;
  IF NOT FOUND THEN RAISE EXCEPTION 'Missing issue, stale revision or invalid action'; END IF;
  RETURN v;
END $$;

COMMIT;

-- Integration notes
-- Create using INSERT INTO ejt.issues(issue_date,year,issue_no,issue_name,note,created_by_name)
-- VALUES ($1,$2,$3,$4,$5,$6) RETURNING id,revision. Trim inputs as in CreateAsync.
-- PDF retrieval uses SELECT original_file_name,pdf_bytes FROM ejt.issues
-- WHERE id=$1 AND deleted_at IS NULL AND pdf_bytes IS NOT NULL.
-- Use the returned revision for save_content/workflow. Always supply the actor UUID when known.
-- Keep raw HTML untrusted. Apply IEjtHtmlSanitizer before preview or distribution.
-- Assign schema usage and narrowly scoped table/sequence rights to the backend only.
-- Invoker functions require underlying table rights, including history INSERT.
-- Check editor/reviewer permissions in the application. Advisory UI labels are insufficient.
-- Replace IEjtIssueStore AND IEjtWorkflowAdapter together. No data is imported automatically.
-- Email deliveries require a separate sender. No external messages are sent by this script.
