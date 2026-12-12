CREATE TABLE IF NOT EXISTS dispatch_clock (
    singleton boolean PRIMARY KEY DEFAULT true CHECK(singleton),
    seconds bigint NOT NULL DEFAULT 0
);
INSERT INTO dispatch_clock DEFAULT VALUES ON CONFLICT DO NOTHING;
ALTER TABLE dispatch_intent ADD COLUMN IF NOT EXISTS opened_at bigint NOT NULL DEFAULT 0;
ALTER TABLE dispatch_intent ADD COLUMN IF NOT EXISTS send_trace text;

CREATE TABLE IF NOT EXISTS dispatch_alert (
    reference text PRIMARY KEY REFERENCES dispatch_intent ON DELETE CASCADE,
    raised_at bigint NOT NULL,
    resolved_at bigint
);
CREATE OR REPLACE FUNCTION resolve_dispatch_alert() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    UPDATE dispatch_alert SET resolved_at=(SELECT seconds FROM dispatch_clock)
    WHERE reference=NEW.reference AND resolved_at IS NULL;
    RETURN NEW;
END $$;
CREATE OR REPLACE TRIGGER link_resolves_alert AFTER UPDATE OF state ON dispatch_intent
    FOR EACH ROW WHEN (NEW.state='Linked') EXECUTE FUNCTION resolve_dispatch_alert();
