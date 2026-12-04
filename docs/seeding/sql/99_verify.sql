-- CafeHub SQL seed verification
-- Target database: the database currently connected.
-- Target server: the local PostgreSQL cluster used for the target environment (port 55433 in the verified setup).
-- Read-only. Run once against cafehub_sqlgen_target, once against cafehub_tenant_demo_nagma,
-- and once against cafehub_tenant_demo_qamar. Each run verifies only the current database.
-- Expected counts are for the clean target prepared by README.md, including the app-provisioned
-- bootstrap owner and Owner role. A database with extra unrelated rows will fail the exact-count
-- checks by design; use the preservation check in SQL_VERIFICATION.md for that scenario.

BEGIN TRANSACTION READ ONLY;

SET LOCAL search_path = public;

DO $$
DECLARE
    db text := current_database();
    actual bigint;
    r record;
    fk record;
    join_cond text;
    not_null_cond text;
    parent_null_cond text;
    orphan_count bigint;
    i int;
BEGIN
    IF db = 'cafehub_sqlgen_target' THEN
        IF NOT EXISTS (SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261128225311_AddNotificationAttempts') THEN
            RAISE EXCEPTION 'Master schema is behind';
        END IF;

        FOR r IN SELECT * FROM (VALUES
            ('plans', 2),
            ('plan_versions', 2),
            ('plan_entitlements', 4),
            ('onboarding_requests', 4),
            ('tenants', 2),
            ('tenant_databases', 2),
            ('subscriptions', 3),
            ('platform_payment_transactions', 3),
            ('provisioning_jobs', 2)
        ) AS v(table_name, expected) LOOP
            EXECUTE format('SELECT count(*) FROM %I', r.table_name) INTO actual;
            IF actual <> r.expected THEN
                RAISE EXCEPTION 'Master count mismatch for %: expected %, got %', r.table_name, r.expected, actual;
            END IF;
            RAISE NOTICE 'Master %: %', r.table_name, actual;
        END LOOP;

        FOR r IN SELECT * FROM (VALUES ('demo-nagma'), ('demo-qamar')) AS v(slug) LOOP
            IF NOT EXISTS (
                SELECT 1
                FROM tenants t
                JOIN tenant_databases td ON td.tenant_id = t.id
                WHERE t.slug = r.slug
                  AND t.lifecycle_status = 'Active'
                  AND td.status = 'Provisioned'
                  AND td.secret_reference = 'v1-' || replace(t.id::text, '-', '')
                  AND td.schema_migration_id IS NOT NULL
                  AND td.schema_migration_id >= '20261128205555_AddPromoBanners'
            ) THEN
                RAISE EXCEPTION 'Tenant % is not ready', r.slug;
            END IF;
            RAISE NOTICE 'Tenant %: ready', r.slug;
        END LOOP;

        IF NOT EXISTS (SELECT 1 FROM plans WHERE code = 'demo-basic')
           OR NOT EXISTS (SELECT 1 FROM plans WHERE code = 'demo-pro') THEN
            RAISE EXCEPTION 'Demo plans are missing';
        END IF;

    ELSIF db IN ('cafehub_tenant_demo_nagma', 'cafehub_tenant_demo_qamar') THEN
        IF NOT EXISTS (SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261128205555_AddPromoBanners') THEN
            RAISE EXCEPTION 'Tenant schema is behind';
        END IF;

        IF db = 'cafehub_tenant_demo_nagma' THEN
            FOR r IN SELECT * FROM (VALUES
                ('tenant_users', 7),
                ('tenant_roles', 6),
                ('tenant_user_roles', 7),
                ('tenant_role_claims', 55),
                ('tenant_user_claims', 1),
                ('cafe_settings', 1),
                ('branches', 2),
                ('stations', 4),
                ('branch_tables', 24),
                ('menu_categories', 7),
                ('products', 25),
                ('product_sizes', 57),
                ('product_addons', 57),
                ('product_tags', 41),
                ('branch_product_availability', 2),
                ('promo_banners', 3),
                ('menu_import_sessions', 1),
                ('menu_import_draft_items', 1),
                ('inventory_items', 6),
                ('inventory_batches', 12),
                ('stock_movements', 16),
                ('inventory_alerts', 7),
                ('orders', 210),
                ('order_items', 210),
                ('order_number_counters', 14),
                ('order_response_misses', 170),
                ('order_response_miss_holders', 680),
                ('bills', 4),
                ('payments', 6),
                ('receipts', 4),
                ('receipt_lines', 10),
                ('receipt_payments', 5),
                ('receipt_number_counters', 2),
                ('refund_requests', 4),
                ('refund_request_events', 7),
                ('guest_mutes', 1),
                ('printers', 2),
                ('print_routes', 3),
                ('print_connectors', 1),
                ('print_jobs', 4),
                ('attendance_settings', 1),
                ('attendance_records', 14),
                ('attendance_qr_sessions', 28),
                ('cafe_payment_settings', 1),
                ('wifi_settings', 1),
                ('branch_wifi_networks', 2)
            ) AS v(table_name, expected) LOOP
                EXECUTE format('SELECT count(*) FROM %I', r.table_name) INTO actual;
                IF actual <> r.expected THEN
                    RAISE EXCEPTION 'Tenant count mismatch for %: expected %, got %', r.table_name, r.expected, actual;
                END IF;
                RAISE NOTICE 'Tenant %: %', r.table_name, actual;
            END LOOP;
        ELSE
            FOR r IN SELECT * FROM (VALUES
                ('tenant_users', 7),
                ('tenant_roles', 6),
                ('tenant_user_roles', 7),
                ('tenant_role_claims', 55),
                ('tenant_user_claims', 1),
                ('cafe_settings', 1),
                ('branches', 2),
                ('stations', 4),
                ('branch_tables', 24),
                ('menu_categories', 7),
                ('products', 25),
                ('product_sizes', 57),
                ('product_addons', 57),
                ('product_tags', 41),
                ('branch_product_availability', 2),
                ('promo_banners', 3),
                ('menu_import_sessions', 1),
                ('menu_import_draft_items', 1),
                ('inventory_items', 6),
                ('inventory_batches', 12),
                ('stock_movements', 16),
                ('inventory_alerts', 7),
                ('orders', 210),
                ('order_items', 210),
                ('order_number_counters', 14),
                ('order_response_misses', 158),
                ('order_response_miss_holders', 632),
                ('bills', 17),
                ('payments', 18),
                ('receipts', 17),
                ('receipt_lines', 23),
                ('receipt_payments', 18),
                ('receipt_number_counters', 14),
                ('refund_requests', 4),
                ('refund_request_events', 7),
                ('guest_mutes', 1),
                ('printers', 2),
                ('print_routes', 3),
                ('print_connectors', 1),
                ('print_jobs', 17),
                ('attendance_settings', 1),
                ('attendance_records', 28),
                ('attendance_devices', 1),
                ('attendance_device_codes', 2),
                ('attendance_device_events', 56),
                ('cafe_payment_settings', 1),
                ('wifi_settings', 1),
                ('branch_wifi_qr', 1),
                ('wifi_packages', 2),
                ('wifi_vouchers', 40)
            ) AS v(table_name, expected) LOOP
                EXECUTE format('SELECT count(*) FROM %I', r.table_name) INTO actual;
                IF actual <> r.expected THEN
                    RAISE EXCEPTION 'Tenant count mismatch for %: expected %, got %', r.table_name, r.expected, actual;
                END IF;
                RAISE NOTICE 'Tenant %: %', r.table_name, actual;
            END LOOP;
        END IF;

        EXECUTE 'SELECT count(*) FROM tenant_audit_records' INTO actual;
        IF actual = 0 THEN
            RAISE EXCEPTION 'Tenant audit records are missing';
        END IF;
        RAISE NOTICE 'Tenant tenant_audit_records: %', actual;

        IF NOT EXISTS (SELECT 1 FROM tenant_roles WHERE normalized_name = 'owner') THEN
            RAISE EXCEPTION 'Owner role is missing';
        END IF;

        IF db = 'cafehub_tenant_demo_nagma' THEN
            IF NOT EXISTS (SELECT 1 FROM tenant_users WHERE normalized_email = 'owner@demo-nagma.test') THEN
                RAISE EXCEPTION 'Demo owner for demo-nagma is missing';
            END IF;
            IF NOT EXISTS (
                SELECT 1
                FROM tenant_user_roles ur
                JOIN tenant_roles role_row ON role_row.id = ur.role_id
                JOIN tenant_users user_row ON user_row.id = ur.tenant_user_id
                WHERE role_row.normalized_name = 'owner'
                  AND user_row.normalized_email = 'owner@demo-nagma.test'
            ) THEN
                RAISE EXCEPTION 'Demo owner for demo-nagma is not in the Owner role';
            END IF;
        ELSE
            IF NOT EXISTS (SELECT 1 FROM tenant_users WHERE normalized_email = 'owner@demo-qamar.test') THEN
                RAISE EXCEPTION 'Demo owner for demo-qamar is missing';
            END IF;
            IF NOT EXISTS (
                SELECT 1
                FROM tenant_user_roles ur
                JOIN tenant_roles role_row ON role_row.id = ur.role_id
                JOIN tenant_users user_row ON user_row.id = ur.tenant_user_id
                WHERE role_row.normalized_name = 'owner'
                  AND user_row.normalized_email = 'owner@demo-qamar.test'
            ) THEN
                RAISE EXCEPTION 'Demo owner for demo-qamar is not in the Owner role';
            END IF;
        END IF;

    ELSE
        RAISE EXCEPTION 'Unknown database %; expected cafehub_sqlgen_target or one of the two demo tenant databases', db;
    END IF;

    FOR fk IN
        SELECT c.conname,
               c.conrelid::regclass::text AS child,
               c.confrelid::regclass::text AS parent,
               array_agg(a.attname ORDER BY k.ord) AS child_cols,
               array_agg(pa.attname ORDER BY k.ord) AS parent_cols
        FROM pg_constraint c
        JOIN unnest(c.conkey) WITH ORDINALITY k(attnum, ord) ON true
        JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = k.attnum
        JOIN unnest(c.confkey) WITH ORDINALITY pk(attnum, ord) ON pk.ord = k.ord
        JOIN pg_attribute pa ON pa.attrelid = c.confrelid AND pa.attnum = pk.attnum
        WHERE c.contype = 'f'
          AND c.connamespace = 'public'::regnamespace
        GROUP BY c.conname, c.conrelid, c.confrelid
    LOOP
        join_cond := '';
        not_null_cond := '';
        parent_null_cond := '';
        FOR i IN 1..array_length(fk.child_cols, 1) LOOP
            IF i > 1 THEN
                join_cond := join_cond || ' AND ';
                not_null_cond := not_null_cond || ' AND ';
                parent_null_cond := parent_null_cond || ' OR ';
            END IF;
            join_cond := join_cond || format('c.%I = p.%I', fk.child_cols[i], fk.parent_cols[i]);
            not_null_cond := not_null_cond || format('c.%I IS NOT NULL', fk.child_cols[i]);
            parent_null_cond := parent_null_cond || format('p.%I IS NULL', fk.parent_cols[i]);
        END LOOP;

        EXECUTE format(
            'SELECT count(*) FROM %s c LEFT JOIN %s p ON %s WHERE %s AND (%s)',
            fk.child,
            fk.parent,
            join_cond,
            not_null_cond,
            parent_null_cond)
        INTO orphan_count;

        IF orphan_count > 0 THEN
            RAISE EXCEPTION 'Foreign key % on % has % orphan row(s)', fk.conname, fk.child, orphan_count;
        END IF;
    END LOOP;

    RAISE NOTICE 'All foreign keys are consistent in %', db;
END $$;

COMMIT;
