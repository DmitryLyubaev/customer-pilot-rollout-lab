CREATE TABLE IF NOT EXISTS dispatch_visit (
    reference text PRIMARY KEY,
    depot text NOT NULL,
    scheduled_at timestamptz NOT NULL
);
INSERT INTO dispatch_visit VALUES
    ('RG-N-100','North','2026-12-08 02:00Z'), ('RG-N-101','North','2026-12-08 03:00Z'),
    ('RG-N-102','North','2026-12-08 04:00Z'), ('RG-N-103','North','2026-12-08 05:00Z'),
    ('RG-S-201','South','2026-12-08 06:00Z')
ON CONFLICT DO NOTHING;

INSERT INTO booking(account_id,reference,status)
SELECT 'rivergum',reference,'Pending' FROM dispatch_visit ON CONFLICT DO NOTHING;

CREATE TABLE IF NOT EXISTS dispatch_intent (
    reference text PRIMARY KEY REFERENCES dispatch_visit,
    external_key text NOT NULL UNIQUE,
    decision_id bigint NOT NULL REFERENCES dispatch_activation,
    payload jsonb NOT NULL,
    state text NOT NULL DEFAULT 'Queued',
    attempts integer NOT NULL DEFAULT 0,
    job_id bigint UNIQUE,
    created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    traceparent text
);
