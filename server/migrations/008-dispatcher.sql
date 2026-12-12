CREATE TABLE IF NOT EXISTS partner_fixture (
    singleton boolean PRIMARY KEY DEFAULT true CHECK (singleton),
    fault text NOT NULL DEFAULT 'Ready',
    generation integer NOT NULL DEFAULT 1
);
INSERT INTO partner_fixture DEFAULT VALUES ON CONFLICT DO NOTHING;

CREATE TABLE IF NOT EXISTS partner_job (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    external_key text NOT NULL UNIQUE,
    payload jsonb NOT NULL,
    version integer NOT NULL DEFAULT 1
);
CREATE TABLE IF NOT EXISTS partner_request (
    external_key text NOT NULL,
    operation text NOT NULL,
    received_at timestamptz NOT NULL DEFAULT clock_timestamp()
);
CREATE TABLE IF NOT EXISTS dispatch_check (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    draft_id bigint NOT NULL REFERENCES depot_draft,
    contract text NOT NULL,
    generation integer NOT NULL,
    passed boolean NOT NULL,
    action text NOT NULL
);
