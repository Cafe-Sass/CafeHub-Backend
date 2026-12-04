-- CafeHub SQL seed preflight
-- Target database: cafehub_sqlgen_target (Master)
-- Target server: the local PostgreSQL cluster used for the target environment (port 55433 in the verified setup).
-- Read-only. This file lists the state of the two demo tenants before any seed script is run.

BEGIN TRANSACTION READ ONLY;

SET LOCAL search_path = public;

DO $$
BEGIN
    IF current_database() <> 'cafehub_sqlgen_target' THEN
        RAISE EXCEPTION 'Wrong database: expected cafehub_sqlgen_target, connected to %', current_database();
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_catalog.pg_tables WHERE schemaname = 'public' AND tablename = 'tenants')
       OR NOT EXISTS (SELECT 1 FROM pg_catalog.pg_tables WHERE schemaname = 'public' AND tablename = 'tenant_databases')
       OR NOT EXISTS (SELECT 1 FROM pg_catalog.pg_tables WHERE schemaname = 'public' AND tablename = 'plans') THEN
        RAISE EXCEPTION 'Required Master tables are missing; apply Master migrations first';
    END IF;
END $$;

SELECT 'database' AS item, current_database() AS value
UNION ALL
SELECT 'server_port', current_setting('port')
UNION ALL
SELECT 'master_migration', (
    SELECT "MigrationId"
    FROM "__EFMigrationsHistory"
    ORDER BY "MigrationId" DESC
    LIMIT 1
)
UNION ALL
SELECT 'expected_tenant_migration', '20261128205555_AddPromoBanners';

SELECT
    s.slug,
    t.id AS tenant_id,
    t.lifecycle_status,
    td.status AS database_status,
    td.secret_reference,
    td.schema_migration_id,
    CASE
        WHEN t.id IS NULL THEN 'MISSING TENANT'
        WHEN t.lifecycle_status <> 'Active' THEN 'NOT ACTIVE'
        WHEN td.tenant_id IS NULL THEN 'MISSING DATABASE ROW'
        WHEN td.status <> 'Provisioned' THEN 'NOT PROVISIONED'
        WHEN td.secret_reference <> 'v1-' || replace(t.id::text, '-', '') THEN 'BAD CREDENTIAL REFERENCE'
        WHEN td.schema_migration_id IS NULL
          OR td.schema_migration_id < '20261128205555_AddPromoBanners' THEN 'SCHEMA BEHIND'
        ELSE 'READY'
    END AS readiness
FROM (VALUES ('demo-nagma'), ('demo-qamar')) AS s(slug)
LEFT JOIN tenants t ON t.slug = s.slug
LEFT JOIN tenant_databases td ON td.tenant_id = t.id
ORDER BY s.slug;

SELECT
    p.code AS plan_code,
    count(pv.id) FILTER (WHERE pv.status = 'Active') AS active_versions
FROM plans p
LEFT JOIN plan_versions pv ON pv.plan_id = p.id
WHERE p.code IN ('demo-basic', 'demo-pro')
GROUP BY p.code
ORDER BY p.code;

COMMIT;
