ALTER TABLE partner_job ADD COLUMN IF NOT EXISTS original_request jsonb;
UPDATE partner_job j SET original_request=COALESCE(
    (SELECT payload FROM dispatch_intent WHERE external_key=j.external_key), j.payload)
WHERE original_request IS NULL;
ALTER TABLE partner_job ALTER COLUMN original_request SET NOT NULL;
