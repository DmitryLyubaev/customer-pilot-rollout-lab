DO $$
BEGIN
    IF NOT EXISTS (
        SELECT FROM pg_constraint
        WHERE conrelid = 'callback_attempt'::regclass AND conname = 'callback_attempt_v4_kind'
    ) THEN
        ALTER TABLE callback_attempt DROP CONSTRAINT IF EXISTS callback_attempt_kind_check;
        ALTER TABLE callback_attempt ADD CONSTRAINT callback_attempt_v4_kind
            CHECK (kind IN ('Delivery', 'Replay', 'Recovery'));
    END IF;
END $$;

CREATE TABLE IF NOT EXISTS recovery_approval (
    id uuid PRIMARY KEY,
    account_id text NOT NULL,
    booking_reference text NOT NULL,
    review_token text NOT NULL,
    reviewed_snapshot jsonb NOT NULL,
    approved_by text NOT NULL DEFAULT 'local-operator',
    approved_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    approval_traceparent text,
    state text NOT NULL DEFAULT 'Approved' CHECK (state IN ('Approved', 'Stale', 'Queued')),
    event_id uuid UNIQUE REFERENCES callback_event(id),
    attempt_id bigint UNIQUE REFERENCES callback_attempt(id),
    CHECK ((state = 'Queued') = (event_id IS NOT NULL AND attempt_id IS NOT NULL)),
    FOREIGN KEY (account_id, booking_reference) REFERENCES booking(account_id, reference)
);

INSERT INTO booking (account_id, reference, partner_reference, status)
VALUES ('juniper', 'JUN-202', 'PARTNER-JUN-202', 'Pending')
ON CONFLICT (account_id, reference) DO NOTHING;

INSERT INTO partner_snapshot (account_id, booking_reference, partner_reference, status, snapshot_version, observed_at)
VALUES ('juniper', 'JUN-202', 'PARTNER-JUN-202', 'Confirmed', 1, TIMESTAMPTZ '2026-12-09 22:05:00Z')
ON CONFLICT (account_id, booking_reference) DO NOTHING;
