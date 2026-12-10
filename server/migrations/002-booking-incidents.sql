CREATE TABLE IF NOT EXISTS booking (
    account_id text NOT NULL REFERENCES customer_account(id),
    reference text NOT NULL,
    status text NOT NULL CHECK (status IN ('Pending', 'Confirmed')),
    confirmed_at timestamptz,
    PRIMARY KEY (account_id, reference),
    CHECK ((status = 'Confirmed') = (confirmed_at IS NOT NULL))
);

CREATE TABLE IF NOT EXISTS partner_mapping_revision (
    account_id text NOT NULL REFERENCES customer_account(id),
    revision integer NOT NULL,
    booked_mapping_enabled boolean NOT NULL,
    changed_by text NOT NULL,
    changed_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    PRIMARY KEY (account_id, revision)
);

CREATE TABLE IF NOT EXISTS callback_event (
    id uuid PRIMARY KEY,
    account_id text NOT NULL,
    booking_reference text NOT NULL,
    partner text NOT NULL,
    partner_event_id text NOT NULL,
    payload jsonb NOT NULL,
    received_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    receipt_traceparent text,
    duplicate_count integer NOT NULL DEFAULT 0,
    UNIQUE (account_id, partner, partner_event_id),
    UNIQUE (account_id, booking_reference, id),
    FOREIGN KEY (account_id, booking_reference) REFERENCES booking(account_id, reference)
);

CREATE TABLE IF NOT EXISTS callback_attempt (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    event_id uuid NOT NULL REFERENCES callback_event(id),
    kind text NOT NULL CHECK (kind IN ('Delivery', 'Replay')),
    outcome text NOT NULL DEFAULT 'Queued' CHECK (outcome IN ('Queued', 'Failed', 'Applied', 'AlreadyApplied')),
    queued_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    request_traceparent text,
    completed_at timestamptz,
    mapping_revision integer,
    error_code text,
    CHECK ((outcome = 'Queued') = (completed_at IS NULL)),
    CHECK ((outcome = 'Failed') = (error_code IS NOT NULL))
);

CREATE INDEX IF NOT EXISTS callback_attempt_pending ON callback_attempt (id) WHERE outcome = 'Queued';
CREATE INDEX IF NOT EXISTS callback_attempt_event ON callback_attempt (event_id, id);

CREATE TABLE IF NOT EXISTS booking_confirmation (
    account_id text NOT NULL,
    booking_reference text NOT NULL,
    event_id uuid NOT NULL,
    PRIMARY KEY (account_id, booking_reference),
    FOREIGN KEY (account_id, booking_reference, event_id) REFERENCES callback_event(account_id, booking_reference, id)
);

INSERT INTO booking (account_id, reference, status, confirmed_at) VALUES
    ('juniper', 'JUN-104', 'Pending', NULL),
    ('cedar', 'CED-204', 'Confirmed', TIMESTAMPTZ '2026-12-08 03:00:00Z')
ON CONFLICT (account_id, reference) DO NOTHING;

INSERT INTO partner_mapping_revision (account_id, revision, booked_mapping_enabled, changed_by) VALUES
    ('juniper', 1, false, 'fixture'),
    ('cedar', 1, false, 'fixture')
ON CONFLICT (account_id, revision) DO NOTHING;
