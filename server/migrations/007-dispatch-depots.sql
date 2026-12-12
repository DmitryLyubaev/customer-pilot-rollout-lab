INSERT INTO customer_account(id, name, time_zone, active_revision)
SELECT 'rivergum', 'Rivergum Mobile Repairs', 'Australia/Brisbane', id FROM rule_revision WHERE basis = 'Baseline'
ON CONFLICT DO NOTHING;

INSERT INTO partner_mapping_revision (account_id, revision, booked_mapping_enabled, changed_by)
VALUES ('rivergum', 1, false, 'fixture') ON CONFLICT DO NOTHING;

CREATE TABLE IF NOT EXISTS depot_draft (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    rows jsonb NOT NULL,
    imported_at timestamptz NOT NULL DEFAULT clock_timestamp()
);
