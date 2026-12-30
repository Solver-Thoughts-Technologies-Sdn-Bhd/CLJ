-- =====================================================================
-- CEMS Hub — Standalone PostgreSQL Schema (cems.*)
-- All primary keys use UUID for full compatibility & future microservice extraction.
-- Idempotent: safe to re-run without overwriting existing data.
-- =====================================================================
BEGIN;

CREATE EXTENSION IF NOT EXISTS pgcrypto;
CREATE SCHEMA IF NOT EXISTS cems;

-- 1. Separate Subscribers table (soft-delete + unique active email)
CREATE TABLE IF NOT EXISTS cems.subscribers (
    id              uuid         PRIMARY KEY DEFAULT gen_random_uuid(),
    full_name       varchar(100) NOT NULL,
    email           varchar(254) NOT NULL,
    organisation    varchar(120) NOT NULL DEFAULT '',
    phone           varchar(40)  NOT NULL,
    status          text         NOT NULL DEFAULT 'Active' CHECK (status IN ('Active','NotActive','Locked')),
    items           jsonb        NOT NULL DEFAULT '{}'::jsonb,
    is_deleted      boolean      NOT NULL DEFAULT false,
    created_at      timestamptz  NOT NULL DEFAULT now(),
    updated_at      timestamptz  NOT NULL DEFAULT now()
);
CREATE UNIQUE INDEX IF NOT EXISTS cems_subscribers_email_active
    ON cems.subscribers (lower(email)) WHERE is_deleted = false;
CREATE INDEX IF NOT EXISTS cems_subscribers_status
    ON cems.subscribers (status) WHERE is_deleted = false;

-- 2. Permanent Opt-Out Suppression Memory
CREATE TABLE IF NOT EXISTS cems.suppressions (
    email           varchar(254) NOT NULL,
    item            text         NOT NULL,
    PRIMARY KEY (email, item)
);

-- 3. Opt-Out History
CREATE TABLE IF NOT EXISTS cems.opt_outs (
    id              uuid         PRIMARY KEY DEFAULT gen_random_uuid(),
    occurred_at     timestamptz  NOT NULL DEFAULT now(),
    email           varchar(254) NOT NULL,
    scope           text         NOT NULL,
    via             text         NOT NULL
);
CREATE INDEX IF NOT EXISTS cems_opt_outs_occurred_at ON cems.opt_outs (occurred_at DESC);

-- 4. Toggleable Validation Rules (single active config row)
CREATE TABLE IF NOT EXISTS cems.rule_settings (
    id                  uuid    PRIMARY KEY DEFAULT gen_random_uuid(),
    rule_key            text    NOT NULL UNIQUE DEFAULT 'default',
    block_disposable    boolean NOT NULL DEFAULT true,
    hold_role_accounts  boolean NOT NULL DEFAULT true,
    block_typos         boolean NOT NULL DEFAULT true,
    updated_at          timestamptz NOT NULL DEFAULT now()
);
INSERT INTO cems.rule_settings (rule_key, block_disposable, hold_role_accounts, block_typos)
VALUES ('default', true, true, true)
ON CONFLICT (rule_key) DO NOTHING;

-- 5. One-Time Excel Import Jobs
CREATE TABLE IF NOT EXISTS cems.import_jobs (
    id              uuid         PRIMARY KEY DEFAULT gen_random_uuid(),
    owner           text         NOT NULL,
    file_name       text         NOT NULL,
    stored_path     text         NOT NULL,
    imported        integer      NOT NULL DEFAULT 0,
    rejected        integer      NOT NULL DEFAULT 0,
    errors          text         NOT NULL DEFAULT '',
    created_utc     timestamptz  NOT NULL DEFAULT now()
);

-- 6. Audit Entries
CREATE TABLE IF NOT EXISTS cems.audit_entries (
    id              uuid         PRIMARY KEY DEFAULT gen_random_uuid(),
    when_utc        timestamptz  NOT NULL DEFAULT now(),
    actor           text         NOT NULL,
    action          text         NOT NULL,
    target          text         NOT NULL
);
CREATE INDEX IF NOT EXISTS cems_audit_when ON cems.audit_entries (when_utc DESC);

COMMIT;
