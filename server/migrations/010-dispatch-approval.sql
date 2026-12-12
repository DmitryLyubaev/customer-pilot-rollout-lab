CREATE TABLE IF NOT EXISTS dispatch_decision (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    depot text NOT NULL CHECK (depot IN ('North','South')),
    draft_id bigint NOT NULL REFERENCES depot_draft,
    check_id bigint NOT NULL REFERENCES dispatch_check,
    evidence text NOT NULL,
    preview jsonb NOT NULL,
    approved boolean NOT NULL,
    reason text NOT NULL,
    supervisor text NOT NULL DEFAULT 'Rivergum supervisor',
    decided_at timestamptz NOT NULL DEFAULT clock_timestamp()
);
CREATE TABLE IF NOT EXISTS dispatch_activation (
    decision_id bigint PRIMARY KEY REFERENCES dispatch_decision,
    depot text NOT NULL,
    started_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    ended_at timestamptz
);
CREATE UNIQUE INDEX IF NOT EXISTS active_depot ON dispatch_activation(depot) WHERE ended_at IS NULL;
