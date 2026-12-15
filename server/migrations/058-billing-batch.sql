CREATE TABLE IF NOT EXISTS billing_batch (
    id uuid PRIMARY KEY,
    total integer NOT NULL CHECK (total > 0),
    checked integer NOT NULL DEFAULT 0,
    held integer NOT NULL DEFAULT 0,
    started_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    CHECK (checked BETWEEN 0 AND total AND held BETWEEN 0 AND checked)
);

CREATE TABLE IF NOT EXISTS billing_batch_item (
    batch_id uuid NOT NULL REFERENCES billing_batch(id),
    ordinal integer NOT NULL,
    provider text NOT NULL,
    visit text NOT NULL,
    work_order jsonb NOT NULL,
    observed jsonb NOT NULL,
    expected_hold boolean NOT NULL,
    result text,
    held boolean,
    PRIMARY KEY (batch_id,ordinal),
    UNIQUE (batch_id,provider,visit),
    CHECK ((result IS NULL) = (held IS NULL))
);
