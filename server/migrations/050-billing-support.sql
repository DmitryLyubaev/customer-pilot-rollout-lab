CREATE TABLE IF NOT EXISTS billing_incident (
    provider text NOT NULL,
    operation uuid NOT NULL REFERENCES billing_intent(operation),
    owner text,
    opened_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    last_observed_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    last_confirmed_at timestamptz NOT NULL,
    alerts integer NOT NULL DEFAULT 1,
    resolved_at timestamptz,
    PRIMARY KEY (provider,operation)
);
