CREATE TABLE IF NOT EXISTS engagement_workspace (
    team text PRIMARY KEY,
    snapshot jsonb NOT NULL
);
