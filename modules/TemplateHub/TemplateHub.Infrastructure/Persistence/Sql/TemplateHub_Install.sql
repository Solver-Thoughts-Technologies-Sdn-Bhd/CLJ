-- =====================================================================
-- TemplateHub — Standalone PostgreSQL Schema (templatehub.*)
-- All primary keys use UUID for consistency & future microservice extraction.
-- Idempotent: safe to re-run without overwriting existing data.
-- =====================================================================
BEGIN;

CREATE EXTENSION IF NOT EXISTS pgcrypto;
CREATE SCHEMA IF NOT EXISTS templatehub;

-- 1. Templates table (blocks + design stored as JSONB, soft delete)
CREATE TABLE IF NOT EXISTS templatehub.templates (
    id              uuid         PRIMARY KEY DEFAULT gen_random_uuid(),
    name            varchar(200) NOT NULL,
    type            text         NOT NULL DEFAULT 'Article' CHECK (type IN ('Article','Bulletin','Journal','LegalForm','Flowchart')),
    status          text         NOT NULL DEFAULT 'Draft' CHECK (status IN ('Active','Draft','Inactive','Archived')),
    blocks          jsonb        NOT NULL DEFAULT '[]'::jsonb,
    design          jsonb        NOT NULL DEFAULT '{}'::jsonb,
    is_deleted      boolean      NOT NULL DEFAULT false,
    created_by      varchar(120) NOT NULL DEFAULT 'System',
    created_at      timestamptz  NOT NULL DEFAULT now(),
    updated_at      timestamptz  NOT NULL DEFAULT now()
);
CREATE INDEX IF NOT EXISTS templatehub_templates_status
    ON templatehub.templates (status) WHERE is_deleted = false;
CREATE INDEX IF NOT EXISTS templatehub_templates_type
    ON templatehub.templates (type) WHERE is_deleted = false;
CREATE INDEX IF NOT EXISTS templatehub_templates_updated
    ON templatehub.templates (updated_at DESC) WHERE is_deleted = false;

-- 2. Saved Filter Views
CREATE TABLE IF NOT EXISTS templatehub.saved_views (
    id              uuid         PRIMARY KEY DEFAULT gen_random_uuid(),
    name            varchar(120) NOT NULL,
    tab             text         NOT NULL DEFAULT 'all',
    type_filter     text         NOT NULL DEFAULT 'all',
    sort_by         text         NOT NULL DEFAULT 'updated',
    created_by      varchar(120) NOT NULL DEFAULT 'System',
    created_at      timestamptz  NOT NULL DEFAULT now()
);

-- 3. Scenarios mapped to templates
CREATE TABLE IF NOT EXISTS templatehub.scenarios (
    id              uuid         PRIMARY KEY DEFAULT gen_random_uuid(),
    name            varchar(160) NOT NULL,
    template_id     uuid         NULL REFERENCES templatehub.templates(id) ON DELETE SET NULL,
    created_at      timestamptz  NOT NULL DEFAULT now()
);

-- 4. Audit Entries
CREATE TABLE IF NOT EXISTS templatehub.audit_entries (
    id              uuid         PRIMARY KEY DEFAULT gen_random_uuid(),
    when_utc        timestamptz  NOT NULL DEFAULT now(),
    actor           varchar(120) NOT NULL,
    action          varchar(60)  NOT NULL,
    target          varchar(200) NOT NULL,
    details         text         NOT NULL DEFAULT ''
);
CREATE INDEX IF NOT EXISTS templatehub_audit_when ON templatehub.audit_entries (when_utc DESC);

COMMIT;
