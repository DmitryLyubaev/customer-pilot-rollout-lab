CREATE TABLE IF NOT EXISTS rule_revision (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    basis text NOT NULL CHECK (basis IN ('Baseline', 'UTC', 'Local')),
    cutoff time(0),
    created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    CHECK ((basis = 'Baseline') = (cutoff IS NULL))
);

CREATE TABLE IF NOT EXISTS customer_account (
    id text PRIMARY KEY,
    name text NOT NULL,
    time_zone text NOT NULL,
    active_revision integer NOT NULL REFERENCES rule_revision(id)
);

CREATE TABLE IF NOT EXISTS rollout_settings (
    singleton boolean PRIMARY KEY CHECK (singleton),
    candidate_revision integer NOT NULL REFERENCES rule_revision(id)
);

CREATE TABLE IF NOT EXISTS acceptance_run (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    account_id text NOT NULL REFERENCES customer_account(id),
    revision_id integer NOT NULL REFERENCES rule_revision(id),
    suite_version text NOT NULL,
    passed boolean NOT NULL,
    results jsonb NOT NULL,
    executed_at timestamptz NOT NULL DEFAULT clock_timestamp()
);

CREATE TABLE IF NOT EXISTS rollout_event (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    account_id text NOT NULL REFERENCES customer_account(id),
    action text NOT NULL CHECK (action IN ('Activate', 'Rollback')),
    from_revision integer NOT NULL REFERENCES rule_revision(id),
    to_revision integer NOT NULL REFERENCES rule_revision(id),
    acceptance_run_id bigint REFERENCES acceptance_run(id),
    reverts_event_id bigint UNIQUE REFERENCES rollout_event(id),
    recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    CHECK (from_revision <> to_revision),
    CHECK ((action = 'Activate') = (acceptance_run_id IS NOT NULL)),
    CHECK ((action = 'Rollback') = (reverts_event_id IS NOT NULL))
);

INSERT INTO rule_revision (basis)
SELECT 'Baseline' WHERE NOT EXISTS (SELECT FROM rule_revision WHERE basis = 'Baseline');

INSERT INTO rule_revision (basis, cutoff)
SELECT 'UTC', TIME '14:00' WHERE NOT EXISTS (SELECT FROM rollout_settings);

INSERT INTO customer_account (id, name, time_zone, active_revision)
SELECT seeded.id, seeded.name, seeded.time_zone, rule_revision.id
FROM (VALUES
    ('juniper', 'Juniper Field Services', 'Australia/Sydney'),
    ('cedar', 'Cedar Service Desk', 'Australia/Perth')
) AS seeded(id, name, time_zone)
CROSS JOIN rule_revision
WHERE basis = 'Baseline'
ON CONFLICT (id) DO NOTHING;

INSERT INTO rollout_settings (singleton, candidate_revision)
SELECT true, id FROM rule_revision WHERE basis = 'UTC' ORDER BY id LIMIT 1
ON CONFLICT (singleton) DO NOTHING;
