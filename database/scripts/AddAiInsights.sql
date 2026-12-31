START TRANSACTION;

CREATE TABLE ai_insight_cards (
    id uuid NOT NULL,
    card_key text NOT NULL,
    branch_id uuid,
    title text NOT NULL,
    observation text NOT NULL,
    why_it_matters text NOT NULL,
    suggested_action text NOT NULL,
    evidence jsonb NOT NULL,
    evidence_strength text NOT NULL,
    severity text NOT NULL,
    link_target text NOT NULL,
    status text NOT NULL,
    valid_until timestamptz NOT NULL,
    last_run_id text NOT NULL,
    dismissed_at timestamptz,
    dismissed_by_user_id uuid,
    created_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL,
    CONSTRAINT pk_ai_insight_cards PRIMARY KEY (id),
    CONSTRAINT ck_ai_insight_cards_card_key_length CHECK (char_length(card_key) BETWEEN 1 AND 64),
    CONSTRAINT ck_ai_insight_cards_evidence_strength CHECK (evidence_strength IN ('Low', 'Medium', 'High')),
    CONSTRAINT ck_ai_insight_cards_last_run_id_length CHECK (char_length(last_run_id) BETWEEN 1 AND 64),
    CONSTRAINT ck_ai_insight_cards_link_target_length CHECK (char_length(link_target) BETWEEN 1 AND 64),
    CONSTRAINT ck_ai_insight_cards_observation_length CHECK (char_length(observation) BETWEEN 1 AND 1000),
    CONSTRAINT ck_ai_insight_cards_severity CHECK (severity IN ('Low', 'Medium', 'High', 'Critical')),
    CONSTRAINT ck_ai_insight_cards_status CHECK (status IN ('Open', 'Dismissed', 'Expired')),
    CONSTRAINT ck_ai_insight_cards_suggested_action_length CHECK (char_length(suggested_action) BETWEEN 1 AND 600),
    CONSTRAINT ck_ai_insight_cards_title_length CHECK (char_length(title) BETWEEN 1 AND 160),
    CONSTRAINT ck_ai_insight_cards_why_it_matters_length CHECK (char_length(why_it_matters) BETWEEN 1 AND 600),
    CONSTRAINT fk_ai_insight_cards_branch_id FOREIGN KEY (branch_id) REFERENCES branches (id) ON DELETE RESTRICT,
    CONSTRAINT fk_ai_insight_cards_dismissed_by_user_id FOREIGN KEY (dismissed_by_user_id) REFERENCES tenant_users (id) ON DELETE RESTRICT
);

CREATE TABLE ai_insight_runs (
    id uuid NOT NULL,
    run_id text NOT NULL,
    processed_at timestamptz NOT NULL,
    received integer NOT NULL,
    created integer NOT NULL,
    updated integer NOT NULL,
    skipped_dismissed integer NOT NULL,
    expired integer NOT NULL,
    CONSTRAINT pk_ai_insight_runs PRIMARY KEY (id),
    CONSTRAINT ck_ai_insight_runs_created_non_negative CHECK (created >= 0),
    CONSTRAINT ck_ai_insight_runs_expired_non_negative CHECK (expired >= 0),
    CONSTRAINT ck_ai_insight_runs_received_non_negative CHECK (received >= 0),
    CONSTRAINT ck_ai_insight_runs_run_id_length CHECK (char_length(run_id) BETWEEN 1 AND 64),
    CONSTRAINT ck_ai_insight_runs_skipped_dismissed_non_negative CHECK (skipped_dismissed >= 0),
    CONSTRAINT ck_ai_insight_runs_updated_non_negative CHECK (updated >= 0)
);

CREATE INDEX ix_ai_insight_cards_branch_id ON ai_insight_cards (branch_id);

CREATE INDEX ix_ai_insight_cards_dismissed_by_user_id ON ai_insight_cards (dismissed_by_user_id);

CREATE INDEX ix_ai_insight_cards_status_valid_until ON ai_insight_cards (status, valid_until);

CREATE UNIQUE INDEX uq_ai_insight_cards_card_key ON ai_insight_cards (card_key);

CREATE UNIQUE INDEX uq_ai_insight_runs_run_id ON ai_insight_runs (run_id);

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261231131412_AddAiInsights', '10.0.13');

COMMIT;
