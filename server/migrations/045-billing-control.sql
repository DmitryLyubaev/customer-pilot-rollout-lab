CREATE TABLE IF NOT EXISTS billing_control (
    provider text PRIMARY KEY,
    active_visit text,
    approval uuid REFERENCES billing_approval(id),
    paused boolean NOT NULL DEFAULT false
);

CREATE TABLE IF NOT EXISTS billing_decision (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    provider text NOT NULL,
    action text NOT NULL,
    visit text,
    evidence text,
    reason text NOT NULL,
    recorded_at timestamptz NOT NULL DEFAULT clock_timestamp()
);
