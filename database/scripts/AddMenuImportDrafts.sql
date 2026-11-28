START TRANSACTION;

CREATE TABLE menu_import_sessions (
    id uuid NOT NULL,
    media_key text NOT NULL,
    status text NOT NULL,
    failure_code text,
    created_by uuid NOT NULL,
    applied_by uuid,
    applied_at timestamptz,
    created_category_count integer NOT NULL,
    created_product_count integer NOT NULL,
    created_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL,
    CONSTRAINT pk_menu_import_sessions PRIMARY KEY (id),
    CONSTRAINT ck_menu_import_sessions_category_count CHECK (created_category_count >= 0),
    CONSTRAINT ck_menu_import_sessions_failure_code_length CHECK (failure_code IS NULL OR char_length(failure_code) BETWEEN 1 AND 128),
    CONSTRAINT ck_menu_import_sessions_media_key_length CHECK (char_length(media_key) BETWEEN 1 AND 512),
    CONSTRAINT ck_menu_import_sessions_product_count CHECK (created_product_count >= 0),
    CONSTRAINT ck_menu_import_sessions_status CHECK (status IN ('Uploaded', 'Extracted', 'Applied', 'Discarded', 'Failed')),
    CONSTRAINT fk_menu_import_sessions_applied_by FOREIGN KEY (applied_by) REFERENCES tenant_users (id) ON DELETE RESTRICT,
    CONSTRAINT fk_menu_import_sessions_created_by FOREIGN KEY (created_by) REFERENCES tenant_users (id) ON DELETE RESTRICT
);

CREATE TABLE menu_import_draft_items (
    id uuid NOT NULL,
    session_id uuid NOT NULL,
    category_name text,
    parent_category_name text,
    product_name text,
    size_name text,
    price numeric(12,2),
    status text NOT NULL,
    validation_errors text,
    created_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL,
    CONSTRAINT pk_menu_import_draft_items PRIMARY KEY (id),
    CONSTRAINT ck_menu_import_draft_items_category_name_length CHECK (category_name IS NULL OR char_length(category_name) BETWEEN 1 AND 64),
    CONSTRAINT ck_menu_import_draft_items_parent_category_name_length CHECK (parent_category_name IS NULL OR char_length(parent_category_name) BETWEEN 1 AND 64),
    CONSTRAINT ck_menu_import_draft_items_price_range CHECK (price IS NULL OR (price >= 0 AND price <= 99999999.99)),
    CONSTRAINT ck_menu_import_draft_items_product_name_length CHECK (product_name IS NULL OR char_length(product_name) BETWEEN 1 AND 96),
    CONSTRAINT ck_menu_import_draft_items_size_name_length CHECK (size_name IS NULL OR char_length(size_name) BETWEEN 1 AND 32),
    CONSTRAINT ck_menu_import_draft_items_status CHECK (status IN ('Active', 'Removed', 'Applied')),
    CONSTRAINT ck_menu_import_draft_items_validation_errors_length CHECK (validation_errors IS NULL OR char_length(validation_errors) BETWEEN 1 AND 2000),
    CONSTRAINT fk_menu_import_draft_items_session_id FOREIGN KEY (session_id) REFERENCES menu_import_sessions (id) ON DELETE RESTRICT
);

CREATE INDEX ix_menu_import_draft_items_session_id ON menu_import_draft_items (session_id);

CREATE INDEX ix_menu_import_sessions_applied_by ON menu_import_sessions (applied_by);

CREATE INDEX ix_menu_import_sessions_created_by ON menu_import_sessions (created_by);

CREATE INDEX ix_menu_import_sessions_status_created_at ON menu_import_sessions (status, created_at);

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261128150011_AddMenuImportDrafts', '10.0.13');

COMMIT;
