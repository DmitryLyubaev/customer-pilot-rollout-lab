CREATE TABLE IF NOT EXISTS technician_history (
    job_id bigint NOT NULL REFERENCES partner_job,
    revision integer NOT NULL CHECK (revision > 0),
    id uuid NOT NULL UNIQUE DEFAULT gen_random_uuid(),
    technician text NOT NULL,
    code text NOT NULL,
    operation_id uuid UNIQUE,
    PRIMARY KEY (job_id, revision)
);
