CREATE TABLE IF NOT EXISTS billing_intent (
    provider text NOT NULL,
    visit text NOT NULL,
    operation uuid NOT NULL UNIQUE,
    approval uuid NOT NULL REFERENCES billing_approval(id),
    payload jsonb NOT NULL,
    traceparent text,
    state text NOT NULL DEFAULT 'Unresolved' CHECK (state IN ('Unresolved','Verified')),
    receipt jsonb,
    created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    verified_at timestamptz,
    PRIMARY KEY (provider,visit),
    FOREIGN KEY (provider,visit) REFERENCES billing_work_order(provider,visit),
    CHECK ((receipt IS NOT NULL) = (state = 'Verified'))
);
