CREATE TABLE IF NOT EXISTS dispatch_history (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    reference text NOT NULL,
    action text NOT NULL,
    actor text NOT NULL,
    reason text NOT NULL,
    recorded_at timestamptz NOT NULL DEFAULT clock_timestamp()
);
CREATE TABLE IF NOT EXISTS dispatch_review (
    reference text PRIMARY KEY REFERENCES dispatch_intent,
    evidence uuid NOT NULL,
    observed jsonb NOT NULL
);
