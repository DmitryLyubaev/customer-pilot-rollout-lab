CREATE TABLE IF NOT EXISTS recovery_uat_run (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    account_id text NOT NULL REFERENCES customer_account(id),
    suite_version text NOT NULL,
    checked_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    passed boolean NOT NULL,
    checks jsonb NOT NULL,
    UNIQUE (account_id, id)
);

CREATE TABLE IF NOT EXISTS recovery_pilot (
    account_id text PRIMARY KEY REFERENCES customer_account(id),
    state text NOT NULL DEFAULT 'Disabled' CHECK (state IN ('Disabled', 'Active', 'Paused')),
    active_uat_run_id bigint,
    CHECK ((state = 'Disabled') = (active_uat_run_id IS NULL)),
    FOREIGN KEY (account_id, active_uat_run_id) REFERENCES recovery_uat_run(account_id, id)
);

CREATE TABLE IF NOT EXISTS recovery_pilot_event (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    account_id text NOT NULL REFERENCES recovery_pilot(account_id),
    action text NOT NULL CHECK (action IN ('Activated', 'Paused')),
    uat_run_id bigint NOT NULL,
    recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    FOREIGN KEY (account_id, uat_run_id) REFERENCES recovery_uat_run(account_id, id)
);

INSERT INTO recovery_pilot (account_id) VALUES ('juniper') ON CONFLICT DO NOTHING;
