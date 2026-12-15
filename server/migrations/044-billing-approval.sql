CREATE TABLE IF NOT EXISTS billing_approval (
    id uuid PRIMARY KEY,
    provider text NOT NULL,
    visit text NOT NULL,
    snapshot jsonb NOT NULL,
    evidence text NOT NULL,
    reason text NOT NULL,
    approved_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    FOREIGN KEY (provider,visit) REFERENCES billing_work_order(provider,visit)
);
