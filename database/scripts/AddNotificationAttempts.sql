START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261128225311_AddNotificationAttempts') THEN
    CREATE TABLE notification_attempts (
        id uuid NOT NULL,
        kind text NOT NULL,
        tenant_id uuid NOT NULL,
        dedupe_key text NOT NULL,
        template_key text NOT NULL,
        recipient_email text NOT NULL,
        values jsonb NOT NULL,
        state text NOT NULL,
        attempts integer NOT NULL,
        last_error_code text,
        next_retry_at timestamptz,
        sent_at timestamptz,
        lease_expires_at timestamptz,
        leased_by text,
        created_at timestamptz NOT NULL,
        updated_at timestamptz NOT NULL,
        CONSTRAINT pk_notification_attempts PRIMARY KEY (id),
        CONSTRAINT ck_notification_attempts_attempts CHECK (attempts >= 0),
        CONSTRAINT ck_notification_attempts_dedupe_key CHECK (char_length(dedupe_key) BETWEEN 1 AND 200 AND dedupe_key !~ '[[:cntrl:]]'),
        CONSTRAINT ck_notification_attempts_error_code CHECK (last_error_code IS NULL OR (char_length(last_error_code) BETWEEN 1 AND 128 AND last_error_code !~ '[[:cntrl:]]')),
        CONSTRAINT ck_notification_attempts_kind CHECK (kind IN ('TenantReady', 'InventoryAlert', 'RenewalRequested')),
        CONSTRAINT ck_notification_attempts_next_retry CHECK ((state = 'Failed' AND next_retry_at IS NOT NULL) OR (state <> 'Failed' AND next_retry_at IS NULL)),
        CONSTRAINT ck_notification_attempts_recipient CHECK (char_length(recipient_email) BETWEEN 3 AND 320 AND recipient_email !~ '[[:cntrl:]]'),
        CONSTRAINT ck_notification_attempts_sent CHECK (sent_at IS NULL OR state = 'Sent'),
        CONSTRAINT ck_notification_attempts_state CHECK (state IN ('Pending', 'Sent', 'Failed', 'Abandoned')),
        CONSTRAINT ck_notification_attempts_template_key CHECK (char_length(template_key) BETWEEN 1 AND 128 AND template_key !~ '[[:cntrl:]]'),
        CONSTRAINT fk_notification_attempts_tenant_id FOREIGN KEY (tenant_id) REFERENCES tenants (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261128225311_AddNotificationAttempts') THEN
    CREATE INDEX ix_notification_attempts_due ON notification_attempts (state, next_retry_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261128225311_AddNotificationAttempts') THEN
    CREATE INDEX ix_notification_attempts_state_created_at ON notification_attempts (state, created_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261128225311_AddNotificationAttempts') THEN
    CREATE INDEX ix_notification_attempts_tenant_id ON notification_attempts (tenant_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261128225311_AddNotificationAttempts') THEN
    CREATE UNIQUE INDEX uq_notification_attempts_dedupe_key ON notification_attempts (dedupe_key);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261128225311_AddNotificationAttempts') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261128225311_AddNotificationAttempts', '10.0.13');
    END IF;
END $EF$;
COMMIT;
