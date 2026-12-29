START TRANSACTION;

CREATE TABLE push_subscriptions (
    id uuid NOT NULL,
    user_id uuid NOT NULL,
    endpoint text NOT NULL,
    p256dh text NOT NULL,
    auth text NOT NULL,
    expires_at timestamptz,
    created_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL,
    created_by uuid,
    updated_by uuid,
    CONSTRAINT pk_push_subscriptions PRIMARY KEY (id),
    CONSTRAINT ck_push_subscriptions_auth_length CHECK (char_length(auth) BETWEEN 1 AND 512),
    CONSTRAINT ck_push_subscriptions_endpoint_length CHECK (char_length(endpoint) BETWEEN 1 AND 2048),
    CONSTRAINT ck_push_subscriptions_p256dh_length CHECK (char_length(p256dh) BETWEEN 1 AND 512),
    CONSTRAINT fk_push_subscriptions_created_by FOREIGN KEY (created_by) REFERENCES tenant_users (id) ON DELETE RESTRICT,
    CONSTRAINT fk_push_subscriptions_updated_by FOREIGN KEY (updated_by) REFERENCES tenant_users (id) ON DELETE RESTRICT,
    CONSTRAINT fk_push_subscriptions_user_id FOREIGN KEY (user_id) REFERENCES tenant_users (id) ON DELETE RESTRICT
);

CREATE INDEX ix_push_subscriptions_created_by ON push_subscriptions (created_by);

CREATE INDEX ix_push_subscriptions_updated_by ON push_subscriptions (updated_by);

CREATE INDEX ix_push_subscriptions_user_id ON push_subscriptions (user_id);

CREATE UNIQUE INDEX uq_push_subscriptions_endpoint ON push_subscriptions (endpoint);

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261229112255_AddPushSubscriptions', '10.0.13');

COMMIT;
