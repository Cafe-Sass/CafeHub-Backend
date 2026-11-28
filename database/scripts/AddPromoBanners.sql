START TRANSACTION;

CREATE TABLE promo_banners (
    id uuid NOT NULL,
    title text NOT NULL,
    text text NOT NULL,
    image_media_key text NOT NULL,
    starts_at timestamptz,
    ends_at timestamptz,
    sort_order integer NOT NULL,
    status text NOT NULL,
    created_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL,
    created_by uuid,
    updated_by uuid,
    CONSTRAINT pk_promo_banners PRIMARY KEY (id),
    CONSTRAINT ck_promo_banners_image_media_key_length CHECK (char_length(image_media_key) BETWEEN 1 AND 512),
    CONSTRAINT ck_promo_banners_sort_order CHECK (sort_order >= 0),
    CONSTRAINT ck_promo_banners_status CHECK (status IN ('Active', 'Inactive')),
    CONSTRAINT ck_promo_banners_text_length CHECK (char_length(text) BETWEEN 1 AND 140),
    CONSTRAINT ck_promo_banners_title_length CHECK (char_length(title) BETWEEN 1 AND 64),
    CONSTRAINT ck_promo_banners_window CHECK (starts_at IS NULL OR ends_at IS NULL OR ends_at > starts_at),
    CONSTRAINT fk_promo_banners_created_by FOREIGN KEY (created_by) REFERENCES tenant_users (id) ON DELETE RESTRICT,
    CONSTRAINT fk_promo_banners_updated_by FOREIGN KEY (updated_by) REFERENCES tenant_users (id) ON DELETE RESTRICT
);

CREATE INDEX ix_promo_banners_created_by ON promo_banners (created_by);

CREATE INDEX ix_promo_banners_status_sort_order_id ON promo_banners (status, sort_order, id);

CREATE INDEX ix_promo_banners_updated_by ON promo_banners (updated_by);

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261128205555_AddPromoBanners', '10.0.13');

COMMIT;
