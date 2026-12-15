CREATE TABLE IF NOT EXISTS billing_work_order (
    provider text NOT NULL,
    visit text NOT NULL,
    depot text NOT NULL,
    payer text NOT NULL,
    cents integer NOT NULL CHECK (cents >= 0),
    currency text NOT NULL CHECK (currency = 'AUD'),
    revision integer NOT NULL CHECK (revision > 0),
    mapping text NOT NULL,
    warranty boolean NOT NULL,
    PRIMARY KEY (provider, visit),
    CHECK ((cents = 0) = warranty)
);
