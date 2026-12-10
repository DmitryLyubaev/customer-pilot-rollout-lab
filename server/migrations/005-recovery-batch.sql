CREATE TABLE IF NOT EXISTS recovery_batch (
    id uuid PRIMARY KEY,
    account_id text NOT NULL REFERENCES customer_account(id),
    approved_by text NOT NULL DEFAULT 'local-operator',
    created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    traceparent text,
    interrupt_after_first boolean NOT NULL,
    checkpoint_worker_id uuid,
    UNIQUE (id, account_id)
);

CREATE TABLE IF NOT EXISTS recovery_batch_item (
    batch_id uuid NOT NULL,
    account_id text NOT NULL,
    booking_reference text NOT NULL,
    reviewed_snapshot jsonb NOT NULL,
    initial_outcome text NOT NULL CHECK (initial_outcome IN ('Queued', 'Duplicate', 'Conflict', 'CallbackPresent')),
    reason text,
    approval_id uuid UNIQUE REFERENCES recovery_approval(id),
    traceparent text,
    processed_worker_id uuid,
    PRIMARY KEY (batch_id, booking_reference),
    FOREIGN KEY (batch_id, account_id) REFERENCES recovery_batch(id, account_id),
    FOREIGN KEY (account_id, booking_reference) REFERENCES booking(account_id, reference),
    CHECK ((initial_outcome = 'Queued') = (approval_id IS NOT NULL))
);

INSERT INTO booking (account_id, reference, partner_reference, status, confirmed_at) VALUES
    ('juniper', 'JUN-301', 'PARTNER-JUN-301', 'Pending', NULL),
    ('juniper', 'JUN-302', 'PARTNER-JUN-302', 'Pending', NULL),
    ('juniper', 'JUN-303', 'PARTNER-JUN-303', 'Confirmed', TIMESTAMPTZ '2026-12-09 22:04:00Z'),
    ('juniper', 'JUN-304', 'PARTNER-JUN-304', 'Pending', NULL)
ON CONFLICT (account_id, reference) DO NOTHING;

INSERT INTO partner_snapshot (account_id, booking_reference, partner_reference, status, snapshot_version, observed_at) VALUES
    ('juniper', 'JUN-301', 'PARTNER-JUN-301', 'Confirmed', 1, TIMESTAMPTZ '2026-12-09 22:05:00Z'),
    ('juniper', 'JUN-302', 'PARTNER-JUN-302', 'Confirmed', 1, TIMESTAMPTZ '2026-12-09 22:05:00Z'),
    ('juniper', 'JUN-303', 'PARTNER-JUN-303', 'Confirmed', 1, TIMESTAMPTZ '2026-12-09 22:05:00Z'),
    ('juniper', 'JUN-304', 'PARTNER-WRONG-304', 'Confirmed', 1, TIMESTAMPTZ '2026-12-09 22:05:00Z')
ON CONFLICT (account_id, booking_reference) DO NOTHING;

-- Synthetic history for a booking that has already been confirmed before the batch.
INSERT INTO callback_event (id, account_id, booking_reference, partner, partner_event_id, payload, received_at)
VALUES ('00000000-0000-4000-8000-000000000303', 'juniper', 'JUN-303', 'demo-dispatch', 'DEMO-JUN-303-CONFIRMED',
        '{"accountId":"juniper","bookingReference":"JUN-303","partnerEventId":"DEMO-JUN-303-CONFIRMED","status":"CONFIRMED"}',
        TIMESTAMPTZ '2026-12-09 22:03:00Z')
ON CONFLICT (id) DO NOTHING;

INSERT INTO callback_attempt (event_id, kind, outcome, queued_at, completed_at, mapping_revision)
SELECT '00000000-0000-4000-8000-000000000303', 'Delivery', 'Applied',
       TIMESTAMPTZ '2026-12-09 22:03:00Z', TIMESTAMPTZ '2026-12-09 22:04:00Z', 1
WHERE NOT EXISTS (SELECT FROM callback_attempt WHERE event_id = '00000000-0000-4000-8000-000000000303');

INSERT INTO booking_confirmation (account_id, booking_reference, event_id)
VALUES ('juniper', 'JUN-303', '00000000-0000-4000-8000-000000000303')
ON CONFLICT (account_id, booking_reference) DO NOTHING;
