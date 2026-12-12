CREATE TABLE IF NOT EXISTS technician_receipt (
    operation_id uuid PRIMARY KEY,
    result jsonb NOT NULL
);
