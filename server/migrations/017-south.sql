-- A single bounded rehearsal per isolated schema. No pilot exists until explicit preparation.
CREATE TABLE IF NOT EXISTS south_pilot (
    singleton boolean PRIMARY KEY DEFAULT true CHECK(singleton),
    document jsonb NOT NULL DEFAULT '{}'
);
