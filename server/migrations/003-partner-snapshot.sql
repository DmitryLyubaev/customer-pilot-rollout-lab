ALTER TABLE booking ADD COLUMN IF NOT EXISTS partner_reference text;

CREATE TABLE IF NOT EXISTS partner_snapshot (
    account_id text NOT NULL,
    booking_reference text NOT NULL,
    partner_reference text NOT NULL,
    status text NOT NULL CHECK (status IN ('Confirmed', 'Cancelled')),
    snapshot_version integer NOT NULL CHECK (snapshot_version > 0),
    observed_at timestamptz NOT NULL,
    PRIMARY KEY (account_id, booking_reference),
    FOREIGN KEY (account_id, booking_reference) REFERENCES booking(account_id, reference)
);

INSERT INTO booking (account_id, reference, partner_reference, status)
VALUES ('juniper', 'JUN-201', 'PARTNER-JUN-201', 'Pending')
ON CONFLICT (account_id, reference) DO NOTHING;

INSERT INTO partner_snapshot (account_id, booking_reference, partner_reference, status, snapshot_version, observed_at)
VALUES ('juniper', 'JUN-201', 'PARTNER-JUN-201', 'Confirmed', 1, TIMESTAMPTZ '2026-12-09 22:05:00Z')
ON CONFLICT (account_id, booking_reference) DO NOTHING;
