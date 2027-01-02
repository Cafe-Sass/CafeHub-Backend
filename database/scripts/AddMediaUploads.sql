START TRANSACTION;

CREATE TABLE media_uploads (
    id uuid NOT NULL,
    temporary_media_key text NOT NULL,
    final_media_key text NOT NULL,
    purpose text NOT NULL,
    content_type text NOT NULL,
    max_bytes bigint NOT NULL,
    status text NOT NULL,
    created_by_user_id uuid NOT NULL,
    created_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL,
    confirmed_at timestamptz,
    confirmed_size_bytes bigint,
    confirmed_sha256 text,
    CONSTRAINT pk_media_uploads PRIMARY KEY (id),
    CONSTRAINT ck_media_uploads_temporary_media_key_length CHECK (char_length(temporary_media_key) BETWEEN 1 AND 512),
    CONSTRAINT ck_media_uploads_final_media_key_length CHECK (char_length(final_media_key) BETWEEN 1 AND 512),
    CONSTRAINT ck_media_uploads_distinct_keys CHECK (temporary_media_key <> final_media_key),
    CONSTRAINT ck_media_uploads_purpose_length CHECK (char_length(purpose) BETWEEN 1 AND 64),
    CONSTRAINT ck_media_uploads_content_type_length CHECK (char_length(content_type) BETWEEN 1 AND 128),
    CONSTRAINT ck_media_uploads_max_bytes_positive CHECK (max_bytes > 0),
    CONSTRAINT ck_media_uploads_status CHECK (status IN ('Pending', 'Confirmed', 'Rejected')),
    CONSTRAINT ck_media_uploads_expiry_after_creation CHECK (expires_at > created_at),
    CONSTRAINT ck_media_uploads_confirmation_fields CHECK (
        (status = 'Confirmed' AND confirmed_at IS NOT NULL AND confirmed_size_bytes IS NOT NULL AND confirmed_size_bytes > 0 AND confirmed_sha256 ~ '^[0-9a-f]{64}$')
        OR (status <> 'Confirmed' AND confirmed_at IS NULL AND confirmed_size_bytes IS NULL AND confirmed_sha256 IS NULL)
    ),
    CONSTRAINT fk_media_uploads_created_by_user_id FOREIGN KEY (created_by_user_id) REFERENCES tenant_users (id) ON DELETE RESTRICT
);

CREATE INDEX ix_media_uploads_created_by_user_id ON media_uploads (created_by_user_id);

CREATE INDEX ix_media_uploads_status_expires_at ON media_uploads (status, expires_at);

CREATE UNIQUE INDEX uq_media_uploads_final_media_key ON media_uploads (final_media_key);

CREATE UNIQUE INDEX uq_media_uploads_temporary_media_key ON media_uploads (temporary_media_key);

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20270102183826_AddMediaUploads', '10.0.13');

COMMIT;
