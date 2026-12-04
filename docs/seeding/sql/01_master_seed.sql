-- CafeHub demo Master seed
-- Target database: cafehub_sqlgen_target
-- Target server: the local PostgreSQL cluster used for the target environment (port 55433 in the verified setup).
-- Additive only. Run after the app has provisioned demo-nagma and demo-qamar.
-- This file does not create tenants, databases, roles, plans, or subscriptions owned by the app provisioning flow.
-- A conflict aborts the whole transaction without changing the conflicting row.

BEGIN;

SET LOCAL search_path = public;

DO $$
DECLARE
    expected_migration constant text := '20261128225311_AddNotificationAttempts';
    tenant_row record;
BEGIN
    IF current_database() <> 'cafehub_sqlgen_target' THEN
        RAISE EXCEPTION 'Wrong database: expected cafehub_sqlgen_target, connected to %', current_database();
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_catalog.pg_tables WHERE schemaname = 'public' AND tablename = 'tenants')
       OR NOT EXISTS (SELECT 1 FROM pg_catalog.pg_tables WHERE schemaname = 'public' AND tablename = 'tenant_databases')
       OR NOT EXISTS (SELECT 1 FROM pg_catalog.pg_tables WHERE schemaname = 'public' AND tablename = 'onboarding_requests')
       OR NOT EXISTS (SELECT 1 FROM pg_catalog.pg_tables WHERE schemaname = 'public' AND tablename = 'plans') THEN
        RAISE EXCEPTION 'Required Master tables are missing; apply Master migrations first';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = expected_migration) THEN
        RAISE EXCEPTION 'Master schema is behind: migration % is not applied', expected_migration;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM plans p JOIN plan_versions pv ON pv.plan_id = p.id WHERE p.code = 'demo-basic' AND pv.status = 'Active') THEN
        RAISE EXCEPTION 'Plan demo-basic has no active version; create the demo plans first';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM plans p JOIN plan_versions pv ON pv.plan_id = p.id WHERE p.code = 'demo-pro' AND pv.status = 'Active') THEN
        RAISE EXCEPTION 'Plan demo-pro has no active version; create the demo plans first';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM platform_admins WHERE normalized_email = 'admin-b@local.test') THEN
        RAISE EXCEPTION 'Target Super Admin admin-b@local.test is missing; start the target app with the supplied local configuration first';
    END IF;
    FOR tenant_row IN SELECT * FROM (VALUES ('demo-nagma'), ('demo-qamar')) AS v(slug) LOOP
        IF NOT EXISTS (
            SELECT 1
            FROM tenants t
            JOIN tenant_databases td ON td.tenant_id = t.id
            WHERE t.slug = tenant_row.slug
              AND t.lifecycle_status = 'Active'
              AND td.status = 'Provisioned'
              AND td.secret_reference = 'v1-' || replace(t.id::text, '-', '')
              AND td.schema_migration_id IS NOT NULL
              AND td.schema_migration_id >= '20261128205555_AddPromoBanners'
        ) THEN
            RAISE EXCEPTION 'Tenant % is missing, not Active, not Provisioned, has an invalid credential reference, or its schema is behind', tenant_row.slug;
        END IF;
    END LOOP;
END $$;

CREATE TEMP TABLE _seed_onboarding_requests (LIKE public.onboarding_requests INCLUDING DEFAULTS);
INSERT INTO _seed_onboarding_requests (id, created_via, created_by, plan_version_id, owner_email, owner_full_name, owner_phone_number, cafe_name, owner_password_hash, tenant_slug, onboarding_status, reviewed_by, reviewed_at, rejection_reason, created_at, updated_at, updated_by) VALUES ('01a23e1c-5802-77d2-8bea-04b4218f1216', 'PublicRegistration', NULL, (SELECT pv.id FROM public.plan_versions pv JOIN public.plans p ON p.id = pv.plan_id WHERE p.code = 'demo-basic' AND pv.status = 'Active' ORDER BY pv.version_number DESC LIMIT 1), 'pending@demo-cafehub.test', 'طلب قيد الدفع', NULL, 'مقهى قيد المراجعة', 'AQAAAAIAAYagAAAAEKpYoRXIpGJ7yZSGza6zCPM95P2Vlrko4PhiLhWfTiDA6SQ508E+NaXBzfKzJcMTng==', 'demo-pending', 'AwaitingPayment', NULL, NULL, NULL, '2026-12-04 00:52:52.782509+02', '2026-12-04 00:52:52.782509+02', NULL);
INSERT INTO _seed_onboarding_requests (id, created_via, created_by, plan_version_id, owner_email, owner_full_name, owner_phone_number, cafe_name, owner_password_hash, tenant_slug, onboarding_status, reviewed_by, reviewed_at, rejection_reason, created_at, updated_at, updated_by) VALUES ('01a23e1c-5880-75e0-850b-4e0891cd92c1', 'PublicRegistration', NULL, (SELECT pv.id FROM public.plan_versions pv JOIN public.plans p ON p.id = pv.plan_id WHERE p.code = 'demo-pro' AND pv.status = 'Active' ORDER BY pv.version_number DESC LIMIT 1), 'rejected@demo-cafehub.test', 'طلب مرفوض', NULL, 'مقهى مرفوض', 'AQAAAAIAAYagAAAAEG0GeGIyCIfdgfrNKPEs6E3SxA2PBqNEbonYMH5adD5c/cf95UxAgRa5TBNdsjSSdw==', 'demo-rejected', 'Rejected', (SELECT id FROM public.platform_admins WHERE normalized_email = 'admin-b@local.test'), '2026-12-04 00:52:52.782509+02', 'Example rejection for the admin review screen.', '2026-12-04 00:52:52.782509+02', '2026-12-04 00:52:52.782509+02', (SELECT id FROM public.platform_admins WHERE normalized_email = 'admin-b@local.test'));

CREATE TEMP TABLE _seed_subscriptions (LIKE public.subscriptions INCLUDING DEFAULTS);
INSERT INTO _seed_subscriptions (id, onboarding_request_id, tenant_id, status, created_at, updated_at, created_by, updated_by) VALUES ('01a23e1c-58a0-7018-8fe7-4387521fbfce', '01a23e1c-5880-75e0-850b-4e0891cd92c1', NULL, 'Active', '2026-12-04 00:52:52.782509+02', '2026-12-04 00:52:52.782509+02', NULL, NULL);

CREATE TEMP TABLE _seed_platform_payment_transactions (LIKE public.platform_payment_transactions INCLUDING DEFAULTS);
INSERT INTO _seed_platform_payment_transactions (id, onboarding_request_id, renewal_request_id, idempotency_key, amount, currency_code, status, settled_at, failure_code, created_at, updated_at, created_by, updated_by) VALUES ('01a23e1c-589f-712d-b080-cf334e36f99d', '01a23e1c-5880-75e0-850b-4e0891cd92c1', NULL, 'seed-payment-01a23e1c588075e0850b4e0891cd92c1', '599.00', 'egp', 'Succeeded', '2026-12-04 00:52:52.782509+02', NULL, '2026-12-04 00:52:52.782509+02', '2026-12-04 00:52:52.782509+02', NULL, NULL);

DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM _seed_onboarding_requests s JOIN public.onboarding_requests t ON t.id = s.id WHERE ROW(s.id, s.created_via, s.created_by, s.plan_version_id, s.owner_email, s.owner_full_name, s.owner_phone_number, s.cafe_name, s.owner_password_hash, s.tenant_slug, s.onboarding_status, s.reviewed_by, s.reviewed_at, s.rejection_reason, s.created_at, s.updated_at, s.updated_by) IS DISTINCT FROM ROW(t.id, t.created_via, t.created_by, t.plan_version_id, t.owner_email, t.owner_full_name, t.owner_phone_number, t.cafe_name, t.owner_password_hash, t.tenant_slug, t.onboarding_status, t.reviewed_by, t.reviewed_at, t.rejection_reason, t.created_at, t.updated_at, t.updated_by)) THEN
        RAISE EXCEPTION 'Seed conflict in onboarding_requests: an existing row has the same key but different content';
    END IF;
    IF EXISTS (SELECT 1 FROM _seed_subscriptions s JOIN public.subscriptions t ON t.id = s.id WHERE ROW(s.id, s.onboarding_request_id, s.tenant_id, s.status, s.created_at, s.updated_at, s.created_by, s.updated_by) IS DISTINCT FROM ROW(t.id, t.onboarding_request_id, t.tenant_id, t.status, t.created_at, t.updated_at, t.created_by, t.updated_by)) THEN
        RAISE EXCEPTION 'Seed conflict in subscriptions: an existing row has the same key but different content';
    END IF;
    IF EXISTS (SELECT 1 FROM _seed_platform_payment_transactions s JOIN public.platform_payment_transactions t ON t.id = s.id WHERE ROW(s.id, s.onboarding_request_id, s.renewal_request_id, s.idempotency_key, s.amount, s.currency_code, s.status, s.settled_at, s.failure_code, s.created_at, s.updated_at, s.created_by, s.updated_by) IS DISTINCT FROM ROW(t.id, t.onboarding_request_id, t.renewal_request_id, t.idempotency_key, t.amount, t.currency_code, t.status, t.settled_at, t.failure_code, t.created_at, t.updated_at, t.created_by, t.updated_by)) THEN
        RAISE EXCEPTION 'Seed conflict in platform_payment_transactions: an existing row has the same key but different content';
    END IF;
    IF EXISTS (SELECT 1 FROM _seed_onboarding_requests s JOIN public.onboarding_requests t ON (t.owner_email = s.owner_email OR t.tenant_slug = s.tenant_slug) WHERE t.id <> s.id) THEN
        RAISE EXCEPTION 'Seed conflict: an onboarding request with the same email or slug already exists with a different id';
    END IF;
    IF EXISTS (SELECT 1 FROM _seed_subscriptions s JOIN public.subscriptions t ON t.onboarding_request_id = s.onboarding_request_id WHERE t.id <> s.id) THEN
        RAISE EXCEPTION 'Seed conflict: a subscription for the same onboarding request already exists with a different id';
    END IF;
    IF EXISTS (SELECT 1 FROM _seed_platform_payment_transactions s JOIN public.platform_payment_transactions t ON t.idempotency_key = s.idempotency_key WHERE t.id <> s.id) THEN
        RAISE EXCEPTION 'Seed conflict: a platform payment with the same idempotency key already exists with a different id';
    END IF;
END $$;

INSERT INTO public.onboarding_requests
SELECT s.* FROM _seed_onboarding_requests s
WHERE NOT EXISTS (SELECT 1 FROM public.onboarding_requests t WHERE t.id = s.id);

INSERT INTO public.subscriptions
SELECT s.* FROM _seed_subscriptions s
WHERE NOT EXISTS (SELECT 1 FROM public.subscriptions t WHERE t.id = s.id);

INSERT INTO public.platform_payment_transactions
SELECT s.* FROM _seed_platform_payment_transactions s
WHERE NOT EXISTS (SELECT 1 FROM public.platform_payment_transactions t WHERE t.id = s.id);

COMMIT;
