# Tenant Database ERD

Entity-relationship design for the per-cafe Tenant database at the baseline scope of `CFMD-254` (owner decision, 2026-10-21): owner and staff identity, the cafe profile, branches, and tenant audit. Modules outside this scope are designed later with their own stories (see `Explicitly out of scope (later stories)` below).

The Tenant model contains 60 tables, including `ai_insight_cards` and `ai_insight_runs` for AI insight cards and ingestion runs, `push_subscriptions` for staff web push browser subscriptions, `menu_categories` for the cafe-wide menu hierarchy, the product catalog (`products`, `product_sizes`, `product_addons`, `product_tags`), the reviewed menu import drafts (`menu_import_sessions`, `menu_import_draft_items`), the guest-facing promotional banners (`promo_banners`), per-branch product availability (`branch_product_availability`), the cafe currency used by menu prices, the order schema (`orders`, `order_items`, `order_item_addons`, `order_number_counters`), the missed-response record (`order_response_misses`, `order_response_miss_holders`), the guest device mutes (`guest_mutes`), the per-table settlement bill (`bills`), the money record of its payments (`payments`), cafe payment refund requests and their attachments and events (`refund_requests`, `refund_request_attachments`, `refund_request_events`), the digital receipt snapshot (`receipts`, `receipt_lines`, `receipt_payments`, `receipt_number_counters`), the cafe WiFi policy with its per-branch network details, paid packages, per-branch WiFi QR, and imported voucher pool (`wifi_settings`, `branch_wifi_networks`, `wifi_packages`, `branch_wifi_qr`, `wifi_vouchers`), the per-branch printer registry with its document routes (`printers`, `print_routes`), the print job queue (`print_jobs`), the per-branch connector registrations (`print_connectors`), the cafe-wide inventory item catalog (`inventory_items`), the per-branch stock batches received against those items (`inventory_batches`), and the append-only signed stock movements applied to those batches (`stock_movements`).

Derived from the decisions recorded in `architecture/database-conventions.md`, `architecture/database-schema-decisions.md`, `architecture/architecture-decisions.md`, and `architecture/erd-master.md`, cited through PRD requirement identifiers (the PRD v1.1 text stays untracked). Every naming, type, and deletion rule here follows `architecture/database-conventions.md`: logical deletion (PRD section 9, rule 23), no tenant discriminator column (one database per cafe), UUIDv7 keys, snake_case naming, `timestamptz` UTC timestamps, and text + CHECK status labels. Items marked **Proposed** await owner confirmation. This amendment adds the product schema and the cafe currency used by menu prices; the order schema (`orders`, `order_items`, `order_item_addons`, `order_number_counters`) is added by the same amendment for Story CFMD-404; later entities and migrations consume this ERD through their own stories. The bill schema (`bills` and the nullable `orders.bill_id`) is added by the amendment for Story CFMD-425 (CFMD-426). The payment schema (`payments`) is added by the amendment for Story CFMD-425 (CFMD-427). The receipt schema (`receipts`, `receipt_lines`, `receipt_payments`, `receipt_number_counters`) is added by the amendment for Story CFMD-433 (CFMD-434). The WiFi settings schema (`wifi_settings`, `branch_wifi_networks`) is added by the amendment for Story CFMD-436 (CFMD-437). The paid WiFi package schema (`wifi_packages`) is added by the same story (CFMD-438). The branch WiFi QR (`branch_wifi_qr`) is added by the same story (CFMD-439). The WiFi voucher pool (`wifi_vouchers`) is added by Story CFMD-440 (CFMD-441). The WiFi package order lines and the WiFi-only order shape are added by the same story (CFMD-442). Voucher assignment, the released code on guest status and receipt lines (`receipt_lines.wifi_code`), and the issued lookup are added by the same story (CFMD-443). The printer registry and its document routes (`printers`, `print_routes`) are added by Story CFMD-444 (CFMD-445). The print job queue (`print_jobs`) is added by the same story (CFMD-446). The connector registrations (`print_connectors`) are added by the same story (CFMD-447). The inventory item catalog (`inventory_items`) is added by Story CFMD-448 (CFMD-449). The per-branch stock batch schema (`inventory_batches`) is added by the same story (CFMD-450). The stock movement schema (`stock_movements`) is added by Story CFMD-452 (CFMD-453). The dashboard read indexes on `orders` and `payments` are added by Story CFMD-470 (CFMD-471). The menu import draft schema (`menu_import_sessions`, `menu_import_draft_items`) is added by Story CFMD-483 (CFMD-484); the extraction provider contract stays TBD-22. The promotional banner schema (`promo_banners`) is added by Story CFMD-487 (CFMD-489). The staff web push subscription table (`push_subscriptions`) is added by the WebPushNotifications story. The AI insight card and ingestion run tables (`ai_insight_cards`, `ai_insight_runs`) are added by the AiInsightIngestion story.

Note: the Mermaid diagram shows the tables and relationships with key columns only; the dictionary below is the complete column list (pervasive `created_at`/`updated_at` audit boilerplate is omitted from the diagram, and is stated per table in the dictionary). Every foreign key constraint receives a `fk_<table>_<column>` name and every index a `uq_` or `ix_` name through the mapping work for each table (CFMD-74); the dictionary names the ones whose definition is not obvious.

```mermaid
erDiagram
    tenant_users {
        uuid id PK
        text user_kind
        uuid branch_id FK
        text full_name
        text normalized_user_name UK
        text password_hash
        boolean lockout_enabled
        timestamptz deleted_at
        text concurrency_stamp
    }
    tenant_roles {
        uuid id PK
        text normalized_name UK
    }
    tenant_user_roles {
        uuid id PK
        uuid tenant_user_id FK
        uuid role_id FK
    }
    tenant_user_claims {
        uuid id PK
        uuid tenant_user_id FK
        text claim_type
    }
    tenant_role_claims {
        uuid id PK
        uuid role_id FK
        text claim_type
    }
    branches {
        uuid id PK
        text name
        text lifecycle_status
    }
    stations {
        uuid id PK
        uuid branch_id FK
        text name
        text status
    }
    menu_categories {
        uuid id PK
        uuid parent_id FK
        text name
        integer sort_order
        text status
    }
    products {
        uuid id PK
        uuid category_id FK
        uuid station_id FK
        text name
        text kind
        boolean caffeine
        integer preparation_minutes
        integer sort_order
        text status
    }
    product_sizes {
        uuid id PK
        uuid product_id FK
        text name
        numeric price
        boolean is_default
        text status
    }
    product_addons {
        uuid id PK
        uuid product_id FK
        text name
        numeric price
        text status
    }
    product_branch_station_slots {
        uuid product_id PK, FK
        uuid branch_id PK, FK
    }
    product_station_assignments {
        uuid id PK
        uuid product_id FK
        uuid branch_id FK
        uuid station_id FK
        timestamptz ended_at
    }
    product_routing_readiness {
        boolean singleton PK
        timestamptz verified_at
    }
    product_tags {
        uuid id PK
        uuid product_id FK
        text tag
    }
    menu_import_sessions {
        uuid id PK
        text media_key
        text status
        uuid created_by FK
        uuid applied_by FK
        timestamptz applied_at
        integer created_category_count
        integer created_product_count
    }
    menu_import_draft_items {
        uuid id PK
        uuid session_id FK
        text category_name
        text parent_category_name
        text product_name
        text size_name
        numeric price
        text status
    }
    promo_banners {
        uuid id PK
        text title
        text text
        text image_media_key
        timestamptz starts_at
        timestamptz ends_at
        integer sort_order
        text status
    }
    branch_product_availability {
        uuid branch_id PK, FK
        uuid product_id PK, FK
        boolean is_available
        text reason_code
    }
    branch_tables {
        uuid id PK
        uuid branch_id FK
        integer number
        text label
        text qr_code
        text status
    }
    tenant_user_stations {
        uuid tenant_user_id FK
        uuid station_id FK
    }
    cafe_settings {
        uuid id PK
        text cafe_name
        text timezone
        text currency_code
    }
    tenant_audit_records {
        uuid id PK
        uuid actor_user_id FK
        text actor_kind
        text action_code
        text subject_type
        uuid subject_id
        jsonb before_state
        jsonb after_state
    }
    refresh_tokens {
        uuid id PK
        uuid user_id FK
        uuid family_id
        text token_hash UK
        timestamptz issued_at
        timestamptz expires_at
        timestamptz rotated_at
        uuid replaced_by_id FK
        timestamptz revoked_at
        text revoked_reason
    }
    orders {
        uuid id PK
        uuid branch_id FK
        uuid table_id FK
        integer order_number
        date business_date
        text service_type
        text status
        text source
        text guest_display_name
        text public_reference UK
        numeric total_amount
        timestamptz submitted_at
        timestamptz response_deadline
    }
    order_items {
        uuid id PK
        uuid order_id FK
        uuid product_id FK
        uuid wifi_package_id FK
        uuid station_id FK
        text product_name
        text size_name
        numeric unit_price
        integer quantity
        numeric line_total
        integer wifi_duration_minutes
        numeric wifi_speed_mbps
    }
    order_item_addons {
        uuid id PK
        uuid order_item_id FK
        uuid product_addon_id FK
        text addon_name
        numeric price
    }
    order_number_counters {
        uuid branch_id PK, FK
        date business_date PK
        integer last_number
    }
    order_response_misses {
        uuid id PK
        uuid order_id FK, UK
        uuid branch_id FK
        timestamptz expired_at
    }
    order_response_miss_holders {
        uuid order_response_miss_id PK, FK
        uuid user_id PK, FK
    }
    guest_mutes {
        uuid id PK
        uuid branch_id FK
        uuid order_id FK
        text device_id
        uuid muted_by_user_id FK
        text reason
        timestamptz expires_at
        timestamptz lifted_at
        uuid lifted_by_user_id FK
    }
    refund_requests {
        uuid id PK
        uuid bill_id FK
        uuid payment_id FK
        uuid order_id FK
        uuid branch_id FK
        text public_reference UK
        text idempotency_key UK
        text status
        text reason
        text details
        numeric claimed_amount
        uuid assigned_user_id FK
        text resolution_note
        uuid decided_by_user_id FK
        timestamptz decided_at
    }
    refund_request_attachments {
        uuid id PK
        uuid refund_request_id FK
        text media_key
        text content_type
        bigint size_bytes
        text sha256
        timestamptz created_at
    }
    refund_request_events {
        uuid id PK
        uuid refund_request_id FK
        text kind
        text from_status
        text to_status
        text actor_kind
        uuid actor_user_id FK
        text note
        timestamptz occurred_at
    }
    receipts {
        uuid id PK
        uuid bill_id FK, UK
        uuid branch_id FK
        text receipt_number UK
        timestamptz issued_at
        numeric total_amount
        numeric paid_amount
        numeric remaining_amount
    }
    receipt_lines {
        uuid id PK
        uuid receipt_id FK
        integer order_number
        text guest_display_name
        text product_name
        text size_name
        text addons
        integer quantity
        numeric unit_price
        numeric line_total
        text wifi_code
    }
    receipt_payments {
        uuid id PK
        uuid receipt_id FK
        text method
        numeric amount
        timestamptz confirmed_at
    }
    receipt_number_counters {
        uuid branch_id PK, FK
        date business_date PK
        integer last_number
    }
    wifi_settings {
        uuid id PK
        text policy
    }
    branch_wifi_networks {
        uuid branch_id PK, FK
        text ssid
        text security
        text password
    }
    wifi_packages {
        uuid id PK
        text name
        integer duration_minutes
        numeric speed_mbps
        text data_mode
        integer quota_mb
        numeric price
        integer sort_order
        text status
    }
    branch_wifi_qr {
        uuid branch_id PK, FK
        text qr_code
        text status
    }
    wifi_vouchers {
        uuid id PK
        uuid package_id FK
        text code UK
        text status
        uuid assigned_order_item_id FK
        timestamptz assigned_at
        uuid imported_by FK
        timestamptz imported_at
    }
    printers {
        uuid id PK
        uuid branch_id FK
        uuid station_id FK
        text name
        text profile
        text connection_kind
        text status
    }
    print_routes {
        uuid id PK
        uuid branch_id FK
        uuid station_id FK
        text document_type
        uuid printer_id FK
    }
    print_jobs {
        uuid id PK
        uuid branch_id FK
        uuid printer_id FK
        text document_type
        text source_type
        uuid source_id
        text dedupe_key
        text status
        integer attempts
        integer max_attempts
        text last_error_code
        jsonb document_payload
        timestamptz lease_expires_at
    }
    print_connectors {
        uuid id PK
        uuid branch_id FK
        text name
        text key_hash UK
        text status
        timestamptz last_seen_at
    }
    inventory_items {
        uuid id PK
        text name
        text unit
        numeric low_stock_threshold
        boolean tracks_expiry
        integer near_expiry_days
        text status
    }
    inventory_batches {
        uuid id PK
        uuid item_id FK
        uuid branch_id FK
        numeric received_quantity
        numeric remaining_quantity
        date received_date
        date expiry_date
        uuid received_by_user_id FK
        text idempotency_key UK
    }
    stock_movements {
        uuid id PK
        uuid item_id FK
        uuid branch_id FK
        uuid batch_id FK
        text type
        numeric quantity
        text reason
        text idempotency_key UK
    }
    push_subscriptions {
        uuid id PK
        uuid user_id FK
        text endpoint UK
        text p256dh
        text auth
        timestamptz expires_at
    }
    ai_insight_cards {
        uuid id PK
        text card_key UK
        uuid branch_id FK
        jsonb evidence
        text status
        timestamptz valid_until
        uuid dismissed_by_user_id FK
    }
    ai_insight_runs {
        uuid id PK
        text run_id UK
        timestamptz processed_at
    }
    inventory_items ||--o{ inventory_batches : "stock"
    branches ||--o{ inventory_batches : "stock"
    tenant_users |o--o{ inventory_batches : "receiver"
    inventory_batches ||--o{ stock_movements : "movements"
    tenant_users ||--o{ tenant_user_roles : "membership"
    tenant_roles ||--o{ tenant_user_roles : "membership"
    tenant_users ||--o{ tenant_user_claims : "user claim"
    tenant_roles ||--o{ tenant_role_claims : "role claim"
    tenant_users |o--o{ tenant_audit_records : "actor"
    tenant_users ||--o{ refresh_tokens : "sessions"
    branches ||--o{ tenant_users : "staff branch"
    branches ||--o{ stations : "stations"
    menu_categories |o--o{ menu_categories : "parent"
    menu_categories ||--o{ products : "catalog"
    stations |o--o{ products : "legacy scalar before contract"
    products ||--o{ product_branch_station_slots : "routing versions"
    branches ||--o{ product_branch_station_slots : "branch routing"
    product_branch_station_slots ||--o{ product_station_assignments : "assignment history"
    stations ||--o{ product_station_assignments : "assigned station"
    products ||--o{ product_sizes : "sizes"
    products ||--o{ product_addons : "add-ons"
    products ||--o{ product_tags : "tags"
    tenant_users ||--o{ menu_import_sessions : "uploaded by"
    tenant_users |o--o{ menu_import_sessions : "applied by"
    menu_import_sessions ||--o{ menu_import_draft_items : "draft items"
    branches ||--o{ branch_product_availability : "availability"
    products ||--o{ branch_product_availability : "availability"
    branches ||--o{ branch_tables : "tables"
    tenant_users ||--o{ tenant_user_stations : "station assignments"
    stations ||--o{ tenant_user_stations : "assigned staff"
    branches ||--o{ orders : "orders"
    branch_tables ||--o{ orders : "orders"
    tenant_users |o--o{ orders : "captain or responder"
    orders ||--o{ order_items : "items"
    products |o--o{ order_items : "snapshot source"
    product_sizes |o--o{ order_items : "snapshot source"
    stations |o--o{ order_items : "routing snapshot"
    order_items ||--o{ order_item_addons : "add-ons"
    product_addons |o--o{ order_item_addons : "snapshot source"
    branches ||--o{ order_number_counters : "counters"
    orders |o--o| order_response_misses : "missed response"
    branches ||--o{ order_response_misses : "missed responses"
    order_response_misses ||--o{ order_response_miss_holders : "holders"
    tenant_users ||--o{ order_response_miss_holders : "holder"
    tenant_users ||--o{ push_subscriptions : "push subscriptions"
    branches |o--o{ ai_insight_cards : "branch insight cards"
    tenant_users |o--o{ ai_insight_cards : "dismissed by"
    branches ||--o{ guest_mutes : "device mutes"
    orders ||--o{ guest_mutes : "mute source order"
    tenant_users ||--o{ guest_mutes : "muted by"
    tenant_users |o--o{ guest_mutes : "lifted by"
    branches ||--o{ bills : "bills"
    branch_tables ||--o{ bills : "table bill"
    bills |o--o{ orders : "orders"
    bills ||--o{ payments : "payments"
    orders |o--o{ payments : "named settlement"
    tenant_users |o--o{ payments : "confirmed by"
    bills ||--o{ refund_requests : "refund requests"
    payments ||--o{ refund_requests : "refund requests"
    orders |o--o{ refund_requests : "optional order"
    branches ||--o{ refund_requests : "scope"
    tenant_users |o--o{ refund_requests : "assigned staff"
    tenant_users |o--o{ refund_requests : "decision and audit actors"
    refund_requests ||--o{ refund_request_attachments : "evidence"
    refund_requests ||--o{ refund_request_events : "events"
    tenant_users |o--o{ refund_request_events : "staff actor"
    bills |o--o| receipts : "receipt"
    branches ||--o{ receipts : "receipts"
    receipts ||--o{ receipt_lines : "lines"
    receipts ||--o{ receipt_payments : "payment snapshot"
    branches ||--o{ receipt_number_counters : "receipt counters"
    branches ||--o| branch_wifi_networks : "free wifi network"
    branches ||--o| branch_wifi_qr : "wifi qr"
    wifi_packages ||--o{ wifi_vouchers : "vouchers"
    order_items |o--o| wifi_vouchers : "assigned voucher"
    tenant_users |o--o{ wifi_vouchers : "imported by"
    branches ||--o{ printers : "printers"
    stations |o--o{ printers : "station printer"
    branches ||--o{ print_routes : "print routes"
    stations |o--o{ print_routes : "station route"
    printers ||--o{ print_routes : "routed printer"
    branches ||--o{ print_jobs : "print jobs"
    printers ||--o{ print_jobs : "job printer"
    branches ||--o{ print_connectors : "print connectors"
```

**Proposed, pending owner confirmation (diagram conventions):** the diagram omits every table's audit columns (`created_at`, `updated_at`, `created_by`, `updated_by`) for readability; the dictionary states them per table. Cardinality markers follow the FK optionality in the dictionary: a non-null child FK draws the parent side as exactly-one, a nullable child FK draws it as zero-or-one, and a unique child FK caps the other side at zero-or-one.

## Tenant scoping and cross-database references

- Every table belongs to exactly one cafe: the connection itself establishes the tenant boundary (one Tenant DB per cafe, PRD section 9 rule 2), so **no tenant identifier column exists anywhere in this design** (`architecture/database-schema-decisions.md`); tenant-scoped work reaches the database only through the validated, fail-closed tenant context (FR-PLT-002, PRD section 10.2).
- No foreign key may cross to the Master database or any other tenant database (conventions): platform-side knowledge — the tenant's slug, subscription and plan versions, entitlement values, and lifecycle decisions — reaches the Tenant Application only through the provisioning path and validated platform metadata, never as a schema FK. Entitlement limits (FR-PLT-004) are enforced by the application from that delivered configuration; nothing in these tables encodes the retired 3-branch/15-table quotas (PRD section 9 rule 3). `What provisioning seeds into a new Tenant database` below documents the initial delivery.
- Customer-facing URL and QR identifier decisions (including the `t/{slug}` prefix and the QR resolution source) belong to the later stories that introduce those flows; this ERD models only the opaque `branch_tables.qr_code` value, never a URL or a resolution scheme.
- All references a tenant row holds stay inside this database, so every FK in this design is resolvable locally and never orphaned by another database.

## Identity model documentation

- Mechanism (**Proposed, pending owner confirmation**; consistent with the confirmed Master mechanism): ASP.NET Core Identity with explicitly customized GUID-keyed entities for owner and staff identity. "Customized" means the key type (UUID), snake_case table and column names, and the repository's explicit EF configuration; account behavior — password hashing through the framework's hasher, lockout enabled from creation, and the stamps — stays the framework's default. No custom password-hashing or authentication behavior is introduced (PRD section 11.1).
- Included for owner/staff authentication needs: users (`tenant_users`), roles (`tenant_roles`), user-role memberships (`tenant_user_roles`), per-user claims (`tenant_user_claims`), per-role claims (`tenant_role_claims`). The MVP role example set (e.g. `Owner`, `Manager`, `Captain`, `Barista`) is Proposed and grows as the later stories define roles (FR-IAM-002).
- Intentionally excluded because the MVP does not use them: external-login storage (no external login provider is approved; no `user_logins` table) and default token storage (the password-based flows persist no tokens; no `user_tokens` table — token issuance belongs to later Auth work and is added explicitly then). These exclusions are design statements only — no entity or migration change is made here.
- Staff lifecycle (FR-IAM-003): creation, role assignment, activation, deactivation, and credential management happen through approved workflows; deactivation uses the generic `deleted_at`/`deleted_by` marker and every authorization check treats a deactivated user as unauthorized, so an access change takes effect in authorization checks immediately; identity and role changes — including join-row removals under the documented assignment-state exception — are audited in `tenant_audit_records`.
- Deactivated users are never physically deleted, so every FK that references them — the audit actor and the provisioning/`created_by` references — stays historically resolvable.

## What provisioning seeds into a new Tenant database

Provisioning creates the database, applies migrations, and seeds required data (FR-ONB-006). Seed steps must stay safe under provisioning retries (FR-ONB-007): a resumed attempt must not duplicate seeded rows or reset owner-configured state. The seeds and the source of each row:

- `cafe_settings` — the singleton profile row: `cafe_name` is copied from the approved onboarding request (Master source `onboarding_requests.cafe_name`; FR-CAF-001 for the profile row it initializes) as delivered by the provisioning pipeline; `timezone` receives the provisioning default (**Proposed** — the value and its derivation await owner confirmation); `currency_code` receives the owner-approved default `egp` (this story's owner decision); the cafe contact fields (`contact_phone`, `contact_email`, `contact_address`), the logo reference, and the template colors are **empty after seeding** — they have no registration-time source — and are filled by the owner through the cafe profile screen later (**Proposed, pending owner confirmation**; rejected alternative: collecting cafe contact fields on the public registration form and copying them, which widens the Master registration data and the public form — a product decision, not a schema detail); the row exists from seed with `created_by` NULL (no acting user).
- `tenant_roles` — the protected seeded `Owner` role. The active database Owner account receives every catalog permission without per-permission seed rows.
- `tenant_users` — the seeded Owner account, copied row by row from the approved onboarding request as delivered by the provisioning pipeline: `full_name` from its `owner_full_name`; `email` and the mechanism's `normalized_email` from its `owner_email` (the same value also seeds `user_name`/`normalized_user_name` — **Proposed**, matching the Master contract); `phone_number` from its `owner_phone_number`, NULL when the owner did not enter one; and `password_hash` from its `owner_password_hash`, copied as-is — a hasher-produced value, never transformed or decrypted; it is verified only through the mechanism's hasher (PRD section 11.1). Generated at seed with no Master source: `user_kind` (`'Owner'`), the `security_stamp`/`concurrency_stamp` mechanism stamps, and the lockout start state (enabled — the Identity default). The private slug (`tenant_slug`) is **not copied** — the Tenant database never stores it.
- `tenant_user_roles` — the membership row linking the seeded Owner user to the seeded Owner role, so the first login is authorized without manual setup.
- `tenant_audit_records` — the first audit record, written by the system (`actor_kind = 'System'`, `actor_user_id` NULL), capturing that the database was provisioned and seeded.

Nothing links back to the Master database: no foreign key crosses databases (conventions), so all seed values are copies in this database's own rows. The Master/Registry database keeps its own copy of the registration data — its onboarding request (FR-ONB-001 through FR-ONB-005) — together with its platform-owned references; the Tenant database never reads them through schema references.

## Table dictionary

### tenant_users

Purpose: owner and staff authentication and authorization subjects in this cafe's database (FR-IAM-001, FR-IAM-002); the lifecycle behaviors and included/excluded Identity tables are documented under `Identity model documentation` above.

- `id uuid NOT NULL` — entity identity; `pk_tenant_users` (Identity keyed by GUID; the default string key is intentionally not used because all identities are UUIDv7).
- `user_kind text NOT NULL` — `ck_tenant_users_kind` over `('Owner', 'Staff')`. The active Owner receives all catalog permissions; active staff receive the union of active role grants and additive personal grants. Deactivated accounts have no effective permissions.
- `branch_id uuid NULL FK branches.id` (`fk_tenant_users_branch_id`, ON DELETE RESTRICT) — the staff member's assigned branch; NULL for Owner accounts. Indexed via `ix_tenant_users_branch_id`. CHECK constraint `ck_tenant_users_branch_scope`: `((user_kind = 'Staff' AND branch_id IS NOT NULL) OR (user_kind = 'Owner' AND branch_id IS NULL))`.
- `user_name text NOT NULL` (CHECK length 1..256, `ck_tenant_users_user_name_length`); `normalized_user_name text NOT NULL` (CHECK length 1..256) with `uq_tenant_users_normalized_user_name` — the mechanism's own case-normalized column and the uniqueness enforcement.
- `full_name text NOT NULL` (CHECK length 1..256, `ck_tenant_users_full_name_length`) — **Proposed, pending owner confirmation**: every account holder (the Owner now, staff later) is a person whose name audit display and staff screens need (FR-IAM-005 audit attribution, FR-IAM-003 staff views). The rejected alternative is a nullable column: accounts could exist with no human-readable name, and both audit records and staff screens would need fallback rules instead. The Owner seed fills it from the onboarding request's `owner_full_name` (see the seeding section above).
- `email text NULL` (CHECK length 1..320) and `normalized_email text NULL` (CHECK length 1..320) — `uq_tenant_users_normalized_email` is unique for non-null tenant sign-in emails across owners and staff, including deactivated accounts. The normalized value uses invariant lowercase after trimming.
- `email_confirmed boolean NOT NULL` default `false`; `phone_number text NULL` (CHECK length 1..64), `phone_number_confirmed boolean NOT NULL` default `false`.
- `password_hash text NOT NULL` (CHECK length 1..512) — set and verified only by the mechanism's hasher (PRD section 11.1); the seeded owner's hash arrives with the provisioning copy (see the seeding section above).
- `two_factor_enabled boolean NOT NULL` default `false` (persisting second-factor data needs the excluded token tables and is designed explicitly when enabled).
- `lockout_enabled boolean NOT NULL` default `true` — the Identity default, so lockout protection against password guessing is active from creation (PRD section 11.1); `lockout_end_at timestamptz NULL`; `access_failed_count integer NOT NULL` default `0`.
- `security_stamp text NOT NULL` (CHECK length 1..64) and `concurrency_stamp text NOT NULL` (CHECK length 1..64) — mechanism columns; the mechanism's stamp-based concurrency is augmented with the PostgreSQL system column `xmin` mapped as a row version on `tenant_users` for optimistic concurrency on staff updates (Task 41).
- `deleted_at timestamptz NULL`, `deleted_by uuid NULL FK tenant_users.id` — the logical-deletion marker: a deactivated staff account keeps the row (FKs of history stay resolvable) while every authorization check treats a non-null `deleted_at` as unauthorized (FR-IAM-003 acceptance criteria).
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id` (the seeded owner account is bootstrapped outside a user action; `created_by` is NULL there).

### tenant_roles

Purpose: role catalog for owner/staff authorization (FR-IAM-002); the MVP role example values are Proposed (see `Identity model documentation` above) until the later staff story confirms the actual role values. The seeded value is the Owner role.

- `id uuid NOT NULL` — `pk_tenant_roles`.
- `name text NOT NULL` (CHECK length 1..256); `normalized_name text NOT NULL` (CHECK length 1..256) with `uq_tenant_roles_normalized_name`.
- `concurrency_stamp text NOT NULL` (CHECK length 1..64) — Identity stamp. PostgreSQL system column `xmin` is mapped as a row version for role updates, including permission-only changes.
- `deleted_at timestamptz NULL`, `deleted_by uuid NULL FK tenant_users.id` (indexed) mark retirement. Owner is protected. Any membership, including one held by a deactivated user, prevents retirement. Retired rows and their grants remain for history, and the unique normalized name stays reserved.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id` (the seeded Owner role is bootstrapped by provisioning with NULL actor).

### tenant_user_roles

Purpose: membership join between a user and a role; the mechanism's user-role table with snake_case naming and a surrogate key. Rows are current assignment state, not history — removable as the documented exception, and every removal is audited in `tenant_audit_records` (FR-IAM-003 acceptance criteria). The seeded membership (Owner user ↔ Owner role) is the first row.

- `id uuid NOT NULL` — `pk_tenant_user_roles`.
- `tenant_user_id uuid NOT NULL FK tenant_users.id`; `role_id uuid NOT NULL FK tenant_roles.id`; `uq_tenant_user_roles_user_role ON (tenant_user_id, role_id)`.
- `created_at timestamptz NOT NULL`.

### tenant_user_claims

Purpose: extra claims attached directly to a user (mechanism-shaped; future-proofing for granular permissions). Same assignment-state treatment as membership rows.

- `id uuid NOT NULL` — `pk_tenant_user_claims`; `tenant_user_id uuid NOT NULL FK tenant_users.id`; `claim_type text NOT NULL` (CHECK length 1..512); `claim_value text NULL` (CHECK length 0..1024 when present).
- `created_at timestamptz NOT NULL`.

### tenant_role_claims

Purpose: claims granted to every holder of a role. Same assignment-state treatment.

- `id uuid NOT NULL` — `pk_tenant_role_claims`; `role_id uuid NOT NULL FK tenant_roles.id`; `claim_type text NOT NULL` (CHECK length 1..512); `claim_value text NULL` (CHECK length 0..1024 when present).
- `created_at timestamptz NOT NULL`.

Role and personal permissions use claim type `cafehub.permission` and a non-null catalog code. Partial unique indexes `uq_tenant_role_claims_permission` and `uq_tenant_user_claims_permission` enforce one row per role or user and code. Only the Owner can assign grants. `roles.manage`, `branches.manage`, and `cafe-profile.manage` are reserved for the Owner. Replacing a grant set removes only permission rows of the relevant type and audits the before/after values.

### branches

Purpose: the cafe's branch(es) — branch state, opening hours, contact/address fields, and operational status are managed data, with no hard-coded quota (FR-CAF-002).

- `id uuid NOT NULL` — `pk_branches`.
- `name text NOT NULL` (CHECK length 1..256).
- `lifecycle_status text NOT NULL` — `ck_branches_lifecycle_status` over `('Active', 'Suspended', 'Retired')` (Proposed): operational status is a managed column; transitions are application-validated; a branch is never physically deleted (logical-deletion policy).
- `address text NULL` (CHECK length 1..512 when present), `contact_phone text NULL` (CHECK length 1..32 when present) — contact/address fields are recorded only where configured.
- `opening_hours_summary text NULL` (CHECK length 0..512) — freeform summary of configured opening hours; structured per-day hours are not PRD-mandated and are deferred until an approved shape exists (Proposed).
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`.

### stations

Purpose: preparation stations within one branch (FR-IAM-002) — named, ordered units such as Bar or Kitchen that limit which items a station sees. Stations are managed data and are never physically deleted.

- `id uuid NOT NULL` — `pk_stations`.
- `branch_id uuid NOT NULL` — `fk_stations_branch_id` foreign key to `branches.id` (ON DELETE RESTRICT); `ix_stations_branch_id` supports the per-branch list.
- `name text NOT NULL` (CHECK length 1..64, `ck_stations_name_length`) — application validation trims the value and rejects control characters.
- `status text NOT NULL` — `ck_stations_status` over `('Active', 'Inactive')`; deactivation changes the status instead of deleting the row, and staff assignments are ignored while a station is inactive.
- `sort_order integer NOT NULL` (CHECK `sort_order >= 0`, `ck_stations_sort_order`) — the branch station list orders by `sort_order`, then `name`, then `id`, so equal orders stay deterministic.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`.
- The PostgreSQL system column `xmin` is mapped as a row version for optimistic concurrency on station updates.
- `uq_stations_branch_active_name` — unique expression index on `(branch_id, lower(name))` WHERE `status = 'Active'`; a name is unique among a branch's active stations, case-insensitively, while an inactive duplicate stays allowed. The expression index is hand-written raw SQL in the migration, following `architecture/database-conventions.md`.

### tenant_user_stations

Purpose: the many-to-many assignment of staff to stations within one branch (FR-IAM-002) — a staff member sees only their assigned stations, while a staff member with no assignments sees every active station of their branch. Rows are never physically deleted; moving a staff member to another branch clears their assignments.

- `tenant_user_id uuid NOT NULL` — `fk_tenant_user_stations_tenant_user_id` foreign key to `tenant_users.id` (ON DELETE RESTRICT); the user must be a Staff user of the station's branch.
- `station_id uuid NOT NULL` — `fk_tenant_user_stations_station_id` foreign key to `stations.id` (ON DELETE RESTRICT); the station must be Active and belong to the same branch as the staff member.
- `created_at timestamptz NOT NULL` — when the assignment was made.
- `pk_tenant_user_stations` — composite primary key on `(tenant_user_id, station_id)`; a staff member is assigned to a given station at most once.
- `ix_tenant_user_stations_station_id` — index on `station_id` to support per-station staff lookups.
- `ix_tenant_user_stations_tenant_user_id` — index on `tenant_user_id` to support per-staff station lookups (covered by the PK in most engines but stated explicitly for the tenant upgrade path).

### branch_tables

Purpose: the numbered physical tables of one branch (FR-CAF-003), each carrying from creation a random QR code that later resolves the customer table journey (the resolution design belongs to a later story). Tables are managed data and are never physically deleted; deactivation keeps the row and frees its number.

- `id uuid NOT NULL` — `pk_branch_tables`.
- `branch_id uuid NOT NULL` — `fk_branch_tables_branch_id` foreign key to `branches.id` (ON DELETE RESTRICT); `ix_branch_tables_branch_id` supports the per-branch list.
- `number integer NOT NULL` (CHECK `number >= 1 AND number <= 9999`, `ck_branch_tables_number_range`) — the table number shown to the cafe; the application trims and validates nothing else, an integer is the whole value.
- `label text NULL` (CHECK `label IS NULL OR length(label) >= 1 AND length(label) <= 64`, `ck_branch_tables_label_length`) — an optional human label (for example "Terrace 3"); application validation trims the value and stores an empty result as NULL.
- `qr_code text NOT NULL` (CHECK `length(qr_code) = 22 AND qr_code ~ '^[A-Za-z0-9_-]{22}$'`, `ck_branch_tables_qr_code_format`) — 22 URL-safe base64url characters (about 128 bits) produced from `RandomNumberGenerator` by `ITableQrCodeGenerator`, never derived from the number or the branch id. `uq_branch_tables_qr_code` makes the code unique across the whole Tenant database.
- `status text NOT NULL` — `ck_branch_tables_status` over `('Active', 'Inactive')`; deactivation changes the status instead of deleting the row. New tables are created Active.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`.
- The PostgreSQL system column `xmin` is mapped as a row version for optimistic concurrency on table updates.
- `uq_branch_tables_branch_active_number` — unique partial index on `(branch_id, number)` WHERE `status = 'Active'`; a number is unique among a branch's active tables, while an inactive table frees its number. Reactivation fails when an active table already uses the number. The partial index is hand-written raw SQL in the migration, following `architecture/database-conventions.md`.

### menu_categories

Purpose: the cafe-wide, two-level category tree (FR-MENU-001).

- `id uuid NOT NULL` — app-generated UUIDv7, `pk_menu_categories`.
- `parent_id uuid NULL` — immutable; `fk_menu_categories_parent_id` references `menu_categories.id` with ON DELETE RESTRICT. `ck_menu_categories_parent_not_self` rejects self-parenting. The write path validates that a new child references an active root and takes the parent lock before checking parent state. `ix_menu_categories_parent_id_sort_order_id` on `(parent_id, sort_order, id)` supports the FK and sibling order.
- `name text NOT NULL` — trimmed, case-preserving, 1 to 64 Unicode scalars on UTF-8 (`ck_menu_categories_name_length`); no Unicode normalization.
- `sort_order integer NOT NULL` — `ck_menu_categories_sort_order` enforces nonnegative order. Ties are allowed; sibling reads sort by `sort_order, id`.
- `status text NOT NULL` — `ck_menu_categories_status` permits `Active` and `Inactive`. Parent lifecycle changes never change child status. A child is visible only when it and its parent are active.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL`, `updated_by uuid NULL`. Each actor FK references `tenant_users.id` with ON DELETE RESTRICT and its own index.
- PostgreSQL `xmin` is mapped as the row version.
- `uq_menu_categories_active_root_name` uniquely indexes `lower(name)` where `parent_id IS NULL AND status = 'Active'`. `uq_menu_categories_active_child_name` uniquely indexes `(parent_id, lower(name))` where `parent_id IS NOT NULL AND status = 'Active'`. An active child under an inactive root still reserves its name. Both expression indexes use the Tenant database's default collation. Run the [category-name preflight](../database/postgresql-commands.md#task-46-category-name-preflight) before applying the migration.

### products

Purpose: the cafe-wide sellable menu items (FR-MENU-002) with kind, caffeine signal, optional preparation routing, display order, and lifecycle. Products are managed data and are never physically deleted; deactivation keeps the row and its history.

- `id uuid NOT NULL` — app-generated UUIDv7, `pk_products`.
- `category_id uuid NOT NULL` — `fk_products_category_id` references `menu_categories.id` with ON DELETE RESTRICT; `ix_products_category_id` supports category filters and the foreign key. The category may be top-level or a sub-category; the write path requires an Active category.
- Legacy station_id stays nullable until the approved Contract phase. The migration may treat a scalar reference only as a candidate in the station's actual branch.
- `name text NOT NULL` (CHECK length 1..96, `ck_products_name_length`) — application validation trims the value and rejects control characters.
- `description text NULL` (CHECK `description IS NULL OR length(description) >= 1 AND length(description) <= 1000`, `ck_products_description_length`) — application validation trims the value and stores an empty result as NULL.
- `ingredients text NULL` (CHECK `ingredients IS NULL OR length(ingredients) >= 1 AND length(ingredients) <= 1000`, `ck_products_ingredients_length`) — application validation trims the value and stores an empty result as NULL.
- `kind text NOT NULL` — `ck_products_kind` over `('Food', 'Drink')`.
- `caffeine boolean NOT NULL` — whether the item contains caffeine; independent of `kind`.
- `preparation_minutes integer NULL` (CHECK `preparation_minutes IS NULL OR preparation_minutes >= 0 AND preparation_minutes <= 240`, `ck_products_preparation_minutes`) — optional preparation estimate.
- `sort_order integer NOT NULL` (CHECK `sort_order >= 0`, `ck_products_sort_order`) — menu ordering; ties are resolved by `id`.
- `status text NOT NULL` — `ck_products_status` over `('Active', 'Inactive')`; new products are Active, and deactivation/reactivation never physically deletes the row.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`. Each actor FK uses ON DELETE RESTRICT and its own index.
- PostgreSQL `xmin` is mapped as the row version for optimistic concurrency on product updates, including the whole size/add-on/tag replacement.
- The product aggregate enforces at least one Active size, exactly one Active default size, and unique Active size/add-on names. Child rows are retained and deactivated rather than deleted.

### Product station remediation (CFMD-397)

Product-to-station routing is branch-specific. The expansion retains the legacy scalar
until the approved contract phase. The new assignment history has at most one current
row per product and branch, with an end timestamp for explicit replacement or removal.
Branch and station lifecycle changes preserve assignment history. A current assignment
to an inactive station blocks guest ordering. Only a genuinely unassigned product in
a ready, active branch is routed to the manual queue. Existing order snapshots remain
immutable. Queue authorization and handling of affected existing orders belong to Task 50.

New routing is gated per Tenant after approved backfill, reconciliation and integrity
verification. The legacy scalar is a candidate only in the referenced station's actual
branch. Backfill execution and production cutover remain open. Product images remain
deferred under FR-MENU-002.

### product_sizes

Purpose: the selectable sizes of one product; every product has at least one, with exactly one Active default. Rows are never physically deleted; a removed size becomes Inactive so order history can keep referencing it.

- `id uuid NOT NULL` — app-generated UUIDv7, `pk_product_sizes`.
- `product_id uuid NOT NULL` — `fk_product_sizes_product_id` references `products.id` with ON DELETE RESTRICT; `ix_product_sizes_product_id` supports the per-product read and the foreign key.
- `name text NOT NULL` (CHECK length 1..32, `ck_product_sizes_name_length`) — trimmed by application validation, which also rejects control characters; a single-size product uses a neutral name such as `Regular`.
- `price numeric(12,2) NOT NULL` (CHECK `price >= 0 AND price <= 99999999.99`, `ck_product_sizes_price_range`) — application validation rejects negative values, more than two decimal places, and values above the maximum.
- `is_default boolean NOT NULL` — exactly one Active default per product is enforced by the aggregate; `uq_product_sizes_active_default` is a unique partial index on `(product_id)` WHERE `is_default AND status = 'Active'` that blocks a second active default at the data boundary.
- `status text NOT NULL` — `ck_product_sizes_status` over `('Active', 'Inactive')`; **Proposed, pending owner confirmation** because the story lists only name, price, and default: sub-task 2 requires missing sizes to be deactivated rather than deleted, and the name rule is stated only among active rows. Rejected alternative: physical deletion, which would break later order references.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`.
- `uq_product_sizes_active_name` — unique expression index on `(product_id, lower(name))` WHERE `status = 'Active'`; inactive duplicates stay allowed. The expression index is hand-written raw SQL in the migration, following `architecture/database-conventions.md`.
- No separate `xmin`: the parent `products` row version guards the aggregate update that replaces sizes.

### product_addons

Purpose: fixed-price extras that belong to one product (shared add-on groups are rejected for this story and recorded as an open item). Rows are never physically deleted; a removed add-on becomes Inactive.

- `id uuid NOT NULL` — app-generated UUIDv7, `pk_product_addons`.
- `product_id uuid NOT NULL` — `fk_product_addons_product_id` references `products.id` with ON DELETE RESTRICT; `ix_product_addons_product_id` supports the per-product read and the foreign key.
- `name text NOT NULL` (CHECK length 1..48, `ck_product_addons_name_length`) — trimmed by application validation, which also rejects control characters.
- `price numeric(12,2) NOT NULL` (CHECK `price >= 0 AND price <= 99999999.99`, `ck_product_addons_price_range`) — application validation rejects negative values, more than two decimal places, and values above the maximum.
- `status text NOT NULL` — `ck_product_addons_status` over `('Active', 'Inactive')`.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`.
- `uq_product_addons_active_name` — unique expression index on `(product_id, lower(name))` WHERE `status = 'Active'`; inactive duplicates stay allowed. The expression index is hand-written raw SQL in the migration.
- No separate `xmin`: the parent `products` row version guards the aggregate update that replaces add-ons.

### product_tags

Purpose: normalized filter tags for one product, at most 10 per product (application-enforced), stored as rows because tag filters are indexed; a filtered value must not live in `jsonb`.

- `product_id uuid NOT NULL` — `fk_product_tags_product_id` references `products.id` with ON DELETE RESTRICT.
- `tag text NOT NULL` — stored lower-case and trimmed, 1 to 32 characters (`ck_product_tags_tag_length`); `ck_product_tags_tag_lowercase` enforces `tag = lower(tag)` and `ck_product_tags_tag_format` permits lower-case ASCII letters, digits, hyphens, and spaces only (`^[a-z0-9 -]+$`).
- After verified backfill, the tag uses an application-generated UUIDv7 primary key. The active (product_id, tag) partial unique index allows logical history.
  Finalization adds the ck_product_tags_normalized_label constraint to enforce trimmed, nonempty labels.
- The active tag search index uses (tag, product_id). A separate index covers the product foreign key, including inactive tags.
- `created_at timestamptz NOT NULL`.
- Tag replacement uses stable IDs, preserves retained rows and logically deactivates omitted rows. The expansion adds nullable IDs without assigning identities to existing records.
- **Proposed, pending owner confirmation**: ASCII letters are used for the allowed character set because the tag is matched exactly and exposed as a simple filter; rejected alternative: Unicode letters, which widen normalization and matching rules without an approved need.

### menu_import_sessions

Purpose: one reviewed menu import attempt (FR-MENU-004, FR-MENU-005). The uploaded image or PDF is stored as media; the session records the stored file reference, the lifecycle status, and the applied counts, while the extracted rows live in `menu_import_draft_items`. Nothing reaches `menu_categories` or `products` before an explicit apply. Sessions are cafe-wide and are never physically deleted.

- `id uuid NOT NULL` — app-generated UUIDv7, `pk_menu_import_sessions`.
- `media_key text NOT NULL` (CHECK length 1..512, `ck_menu_import_sessions_media_key_length`) — the opaque stored-file reference returned by the media upload service; the extraction provider receives only this reference. The uploaded bytes are not duplicated in the database.
- `status text NOT NULL` — `ck_menu_import_sessions_status` over `('Uploaded', 'Extracted', 'Applied', 'Discarded', 'Failed')`. `Uploaded` is the creation state, `Extracted` means draft items were produced, `Applied` means the draft was committed through the menu commands, `Discarded` is terminal for the owner's review, and `Failed` records a closed extraction failure.
- `failure_code text NULL` (CHECK length 1..128 when present, `ck_menu_import_sessions_failure_code_length`) — **Proposed, pending owner confirmation**: the closed error code of a failed extraction so the review screen can explain the state without inventing a message. The rejected alternative is to leave `Failed` reasonless, which forces the owner to retry blindly.
- `created_by uuid NOT NULL` — `fk_menu_import_sessions_created_by` to `tenant_users.id` (ON DELETE RESTRICT); `ix_menu_import_sessions_created_by` supports the audit and the per-actor lookup.
- `applied_by uuid NULL` — `fk_menu_import_sessions_applied_by` to `tenant_users.id` (ON DELETE RESTRICT); `ix_menu_import_sessions_applied_by` supports the audit. `applied_at timestamptz NULL` records the apply moment.
- `created_category_count integer NOT NULL` default `0` (CHECK `created_category_count >= 0`, `ck_menu_import_sessions_category_count`) and `created_product_count integer NOT NULL` default `0` (CHECK `created_product_count >= 0`, `ck_menu_import_sessions_product_count`) — the applied counts reported to the owner and recorded in the audit entry.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`.
- `ix_menu_import_sessions_status_created_at` on `(status, created_at)` supports the cafe-wide session list.
- PostgreSQL `xmin` is mapped as the row version so concurrent review and apply decisions cannot silently overwrite each other.

### menu_import_draft_items

Purpose: the editable extracted rows of one import session (FR-MENU-004, FR-MENU-005). Each row is a plain-text product proposal with one default size and price line; nothing here is published. Draft rows are staging data and are replaced when extraction runs again, so physical replacement is the documented exception to the logical-deletion rule; applied rows remain for the session history.

- `id uuid NOT NULL` — app-generated UUIDv7, `pk_menu_import_draft_items`.
- `session_id uuid NOT NULL` — `fk_menu_import_draft_items_session_id` references `menu_import_sessions.id` (ON DELETE RESTRICT); `ix_menu_import_draft_items_session_id` supports the per-session read and the foreign key.
- `category_name text NULL` (CHECK `category_name IS NULL OR length(category_name) BETWEEN 1 AND 64`, `ck_menu_import_draft_items_category_name_length`) — the leaf category the product belongs to; NULL carries a missing value that validation reports.
- `parent_category_name text NULL` (CHECK `parent_category_name IS NULL OR length(parent_category_name) BETWEEN 1 AND 64`, `ck_menu_import_draft_items_parent_category_name_length`) — **Proposed, pending owner confirmation**: the optional root category when the extracted menu has two levels (FR-MENU-001). The rejected alternative is a single flat category name, which cannot create the required two-level tree at apply.
- `product_name text NULL` (CHECK `product_name IS NULL OR length(product_name) BETWEEN 1 AND 96`, `ck_menu_import_draft_items_product_name_length`) — the product name, matching the `products.name` limit; NULL is reported as a missing name.
- `size_name text NULL` (CHECK `size_name IS NULL OR length(size_name) BETWEEN 1 AND 32`, `ck_menu_import_draft_items_size_name_length`) — the single default size applied for the product; additional sizes are outside the import draft.
- `price numeric(12,2) NULL` (CHECK `price IS NULL OR price >= 0 AND price <= 99999999.99`, `ck_menu_import_draft_items_price_range`) — NULL is reported as a missing price; more than two decimals or a value above the maximum is reported as an invalid price.
- `status text NOT NULL` — `ck_menu_import_draft_items_status` over `('Active', 'Removed', 'Applied')`. `Removed` rows are kept out of apply; `Applied` rows stay as the record of what the session created.
- `validation_errors text NULL` (CHECK length 1..2000 when present, `ck_menu_import_draft_items_validation_errors_length`) — one validation message per line, produced by the draft validation; NULL means no error.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`.

### branch_product_availability

Purpose: per-branch availability of one product for the guest menu (FR-MENU-002). A missing row means the product is available in that branch, so a row exists only for a product made unavailable in a branch, and it is kept when the product is marked available again. Rows are never physically deleted; the change history lives in `tenant_audit_records`.

- `branch_id uuid NOT NULL` — `fk_branch_product_availability_branch_id` foreign key to `branches.id` (ON DELETE RESTRICT); the branch must be Active when availability is set.
- `product_id uuid NOT NULL` — `fk_branch_product_availability_product_id` foreign key to `products.id` (ON DELETE RESTRICT); only Active products can have availability set. `ix_branch_product_availability_product_id` supports the per-product lookup and the foreign key.
- `is_available boolean NOT NULL` — the effective availability in the branch; a restored product keeps its row with `true` so the row itself is the record that this product was once unavailable here.
- `reason_code text NOT NULL` — `ck_branch_product_availability_reason_code` over `('manual', 'out_of_stock', 'expired')`. `manual` is the only value the management API accepts in this story; `out_of_stock` and `expired` are reserved for the future inventory link so that it needs no migration.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`. Each actor FK uses ON DELETE RESTRICT and its own index.
- `pk_branch_product_availability` — composite primary key on `(branch_id, product_id)`, the unique key on branch and product that the idempotent upsert uses as its final guard.
- No separate `xmin`: every write is a single-row upsert, not a multi-row aggregate update.

### cafe_settings

Purpose: the cafe's profile and branding configuration (FR-CAF-001), the timezone used for explicit daily/hourly interpretations (PRD section 13 peak-hours precondition), and the currency unit for cafe-menu prices. A singleton row: created once by provisioning (see the seeding section above) with no acting user.

- `id uuid NOT NULL` — `pk_cafe_settings`. Singleton guarantee **(Proposed)**: `uq_cafe_settings_singleton` — a unique index over a constant expression (`CREATE UNIQUE INDEX uq_cafe_settings_singleton ON cafe_settings ((true))`), which PostgreSQL enforces as at most one row.
- `cafe_name text NOT NULL` (CHECK length 1..256) — seeded from the approved onboarding request's registration data (see the seeding section above).
- `logo_media_reference text NULL` — neutral media reference (CHECK length 1..512 when present); the blob-storage backing is not decided and no TBD number exists for it; only the reference lives here, never the binary.
- `primary_color text NULL`, `secondary_color text NULL`, `accent_color text NULL` (each CHECK `^#[0-9a-fA-F]{6}$` when present, `ck_cafe_settings_color_format`) — approved standard-template colors (FR-PLT-003, FR-CAF-001).
- `contact_phone text NULL` (CHECK length 1..32 when present), `contact_email text NULL` (CHECK length 1..320 when present), `contact_address text NULL` (CHECK length 1..512 when present) — **empty after seeding**: they carry no registration-time source (see the seeding section above); the owner configures them through the cafe profile screen later (FR-CAF-001).
- `timezone text NOT NULL` (CHECK length 1..64, `ck_cafe_settings_timezone`) — an IANA zone name; PG validity is application-validated (reporting hour/day grouping is explicit, PRD section 13); seeded with the Proposed provisioning default (see the seeding section above).
- `currency_code text NOT NULL DEFAULT 'egp'` (CHECK `currency_code ~ '^[a-z]{3}$'`, `ck_cafe_settings_currency_code_format`) — the unit for every cafe-menu price, seeded with the owner-approved default `egp` (2026-11-16 decision) and returned read-only by the cafe profile in this story; the change workflow is later work. This is the intentional money-convention shape for a single-cafe Tenant database: `product_sizes.price` and `product_addons.price` carry no per-row currency because this database holds exactly one cafe, and the singleton settings row is its unit. Rejected alternative: a currency column on every product price row, which would duplicate one immutable-per-database value.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id` (NULL at provisioning seed), `updated_by uuid NULL FK tenant_users.id`.

### cafe_payment_settings

Purpose: the cafe's online payment option (FR-PAY-003, FR-PAY-006, Story CFMD-429): whether online payment is enabled and what the frontend turns into a QR. One row per cafe, seeded by the `AddCafePaymentSettings` migration with the disabled defaults (Proposed, pending owner confirmation; the rejected alternatives are seeding through the provisioning seeder, which would duplicate the row creation, or creating the row lazily on the first update, which leaves a first-write race the singleton index resolves only by failing one writer). The seed carries no acting user and no audit record; every later configuration change is audited. The link and address are business data, not secrets, and are audited on change.

- `id uuid NOT NULL` â€” `pk_cafe_payment_settings`. Singleton guarantee: `uq_cafe_payment_settings_singleton` â€” a unique index over a constant expression (`CREATE UNIQUE INDEX uq_cafe_payment_settings_singleton ON cafe_payment_settings ((true))`), the same shape as `cafe_settings`.
- `online_enabled boolean NOT NULL DEFAULT false` â€” the enabled flag; the application refuses to enable without at least one of `payment_link` or `payment_address` (`ck_cafe_payment_settings_enable_needs_destination CHECK (NOT online_enabled OR payment_link IS NOT NULL OR payment_address IS NOT NULL)`).
- `method_label text NOT NULL DEFAULT 'InstaPay'` â€” `ck_cafe_payment_settings_method_label_length CHECK (length(method_label) >= 1 AND length(method_label) <= 32)`; free text, formats vary by bank.
- `payment_link text NULL` â€” `ck_cafe_payment_settings_payment_link_format CHECK (payment_link IS NULL OR (payment_link ~ '^https://' AND length(payment_link) <= 512))`; absolute-URL validity is application-validated, the database enforces the scheme and length.
- `payment_address text NULL` â€” `ck_cafe_payment_settings_payment_address_format CHECK (payment_address IS NULL OR (length(payment_address) >= 1 AND length(payment_address) <= 128 AND payment_address !~ '[[:cntrl:]]'))`; the format is not validated beyond length and characters (formats vary by bank).
- `display_name text NULL` â€” `ck_cafe_payment_settings_display_name_format CHECK (display_name IS NULL OR (length(display_name) >= 1 AND length(display_name) <= 128 AND display_name !~ '[[:cntrl:]]'))` (Proposed, pending owner confirmation: optional, shown to guests next to the payment option).
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id` (`fk_cafe_payment_settings_created_by`, ON DELETE RESTRICT, `ix_cafe_payment_settings_created_by`), `updated_by uuid NULL FK tenant_users.id` (`fk_cafe_payment_settings_updated_by`, ON DELETE RESTRICT, `ix_cafe_payment_settings_updated_by`).
- `xmin` row version â€” the aggregate concurrency token.

### promo_banners

Purpose: the cafe-wide promotional banners shown to guests on the QR journey (FR-MENU-006). Each row carries a title, short text, one image, an optional active window, display order, and lifecycle status; only Active rows inside their window are shown, and advanced offer or discount rules are out of scope (TBD-15). Banners are cafe-wide in this story; branch-specific banners remain an open item. Rows are never physically deleted; deactivation is the retirement path.

- `id uuid NOT NULL` — app-generated UUIDv7, `pk_promo_banners`.
- `title text NOT NULL` (CHECK length 1..64, `ck_promo_banners_title_length`) — trimmed, control characters rejected; the guest-facing headline.
- `text text NOT NULL` (CHECK length 1..140, `ck_promo_banners_text_length`) — trimmed short promotion text; no HTML is rendered from it.
- `image_media_key text NOT NULL` (CHECK length 1..512, `ck_promo_banners_image_media_key_length`) — the stored media reference produced by the branding-image upload; only this reference lives here, never the binary. It is served only through the anonymous guest media endpoint after ownership is verified.
- `starts_at timestamptz NULL`, `ends_at timestamptz NULL` — the optional active window; NULL on either side means unbounded on that side. `ck_promo_banners_window CHECK (starts_at IS NULL OR ends_at IS NULL OR ends_at > starts_at)`.
- `sort_order integer NOT NULL` (CHECK `sort_order >= 0`, `ck_promo_banners_sort_order`) — display order; reorder assigns consecutive values, and ties resolve by id.
- `status text NOT NULL` — `ck_promo_banners_status` over `('Active', 'Inactive')`; new banners are Active, and deactivation/reactivation never physically deletes the row. At most 10 Active rows are allowed (Proposed, pending owner confirmation; the rejected alternative is an unbounded list, which the guest experience cannot present).
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id` (`fk_promo_banners_created_by`, ON DELETE RESTRICT, `ix_promo_banners_created_by`), `updated_by uuid NULL FK tenant_users.id` (`fk_promo_banners_updated_by`, ON DELETE RESTRICT, `ix_promo_banners_updated_by`).
- `xmin` row version — the aggregate concurrency token.
- `ix_promo_banners_status_sort_order_id` on `(status, sort_order, id)` supports the management list and the guest read (active rows, display order).

### tenant_audit_records

Purpose: append-only record of sensitive tenant actions (FR-IAM-005, FR-AUD-001): actor, action, target, timestamp, and where applicable before/after values. Within the current scope of this database, the minimum audited subjects are staff identity and role/claim changes (FR-IAM-003) and sensitive settings/configuration changes (branches, `cafe_settings`); the PRD's other minimum subjects (FR-AUD-001) belong to modules designed in later stories and will use this same record shape there. The first record is the provisioning seed record (see the seeding section above).

- `id uuid NOT NULL` — `pk_tenant_audit_records`.
- `recorded_at timestamptz NOT NULL` — the UTC timestamp of the event (append-only; no `updated_at`).
- `actor_user_id uuid NULL FK tenant_users.id` — set when an authenticated person acts; NULL for system writes. `actor_kind text NOT NULL` — `ck_tenant_audit_records_kind` over `('User', 'System')` (Proposed): `'System'` for automated/system writes (actor NULL, such as the provisioning seed), `'User'` when an authenticated human acts. Owner versus staff is not stored redundantly — it is derived through `actor_user_id` and `tenant_users.user_kind`.
- `action_code text NOT NULL` (CHECK length 1..128) — a stable code following the `<Module>.<Reason>` style (Proposed).
- `subject_type text NOT NULL` (CHECK length 1..64) and `subject_id uuid NULL` — generic target pointer retained without a foreign key (append-only, Proposed).
- `before_state jsonb NULL`, `after_state jsonb NULL` — structured old/new snapshots where applicable (FR-AUD-001); `jsonb` without filtering/queries by content.
- Append-only: rows are inserted once and ordinary application workflows can neither update nor delete them (`architecture/database-conventions.md`); retention duration and tamper-resistance follow TBD-20.

### refresh_tokens

Purpose: long-lived refresh-token sessions for tenant owners and staff (FR-IAM-001); one row per issued token, one family per sign-in, rotation on every use, and family-wide revocation on reuse. The table stores only token hashes, never raw token values. The table is created in each Tenant database; it has no cross-database references and is not seeded.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_refresh_tokens`.
- `user_id uuid NOT NULL FK tenant_users.id` (`fk_refresh_tokens_user_id`, `ON DELETE RESTRICT`) — the owning tenant user; `ix_refresh_tokens_user_id` supports per-user lookups. Logical user deactivation does not delete this row; rejecting that user's tokens is a service-layer check consistent with FR-IAM-002.
- `family_id uuid NOT NULL` — sign-in family identifier shared by tokens in one session; no separate family row exists. `ix_refresh_tokens_family_id` supports family-wide revocation.
- `token_hash text NOT NULL` (CHECK length 64 and format `^[0-9a-f]{64}$`, `ck_refresh_tokens_token_hash_format`) — lowercase hex SHA-256 of the raw token; `uq_refresh_tokens_token_hash` is the unique lookup key.
- `issued_at timestamptz NOT NULL`; `expires_at timestamptz NOT NULL` with `ck_refresh_tokens_expiry_after_issue CHECK (expires_at > issued_at)`. Lifetime is configured by `RefreshTokens:LifetimeDays`, following the Master refresh-token service option.
- `rotated_at timestamptz NULL` — set once at rotation; a set value marks the token as rotated and further presentation as reuse.
- `replaced_by_id uuid NULL` self foreign key to `refresh_tokens.id` (`fk_refresh_tokens_replaced_by_id`, `ON DELETE RESTRICT`) — set with `rotated_at` and points to the successor in the same family. **Proposed, pending owner confirmation**: `uq_refresh_tokens_replaced_by_id` ensures a successor has at most one predecessor, matching the Master design; rejected alternative: a non-unique index that permits multiple predecessors to claim one successor.
- `revoked_at timestamptz NULL`; `revoked_reason text NULL` (CHECK length 1..64 when present) — `ck_refresh_tokens_revoked_reason_labels` limits values to the Master design's proposed closed list `('logout', 'reuse_detected', 'admin_revoked')`. **Proposed, pending owner confirmation**: `ck_refresh_tokens_revocation_pair CHECK ((revoked_at IS NULL AND revoked_reason IS NULL) OR (revoked_at IS NOT NULL AND revoked_reason IS NOT NULL))`, matching the Master design; rejected alternative: a one-directional check that allows a reason without a revocation time.
- State is derived from `rotated_at`, `revoked_at`, and `expires_at`; no status column is stored. Rows are retained as security history and are not physically deleted by ordinary workflows (PRD section 9, rule 23); cleanup of expired families is later work.

### orders

Purpose: one guest or captain submission from a table QR or from a branch WiFi QR (FR-ORD-001 through FR-ORD-010, FR-WIFI-004) with its branch, optional table, cafe-local business date, per-branch order number, service type, status, server-computed total, opaque public reference, and the decision fields the later handling story fills. Rows are never physically deleted; the status column carries the lifecycle. A WiFi-only purchase has no table, is accepted automatically, and attaches to its own bill.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_orders`.
- `branch_id uuid NOT NULL` — `fk_orders_branch_id` to `branches.id` (ON DELETE RESTRICT). The branch is the first column of both `uq_orders_branch_business_date_number` and `ix_orders_branch_id_status_submitted_at`, so the foreign key is covered by those indexes.
- `table_id uuid NULL` — `fk_orders_table_id` to `branch_tables.id` (ON DELETE RESTRICT); `ix_orders_table_id`. A Takeaway order still starts from a table QR, so its table is never null and never comes from the request body; only a `WifiOnly` order has no table, and `ck_orders_service_table CHECK ((service_type = 'WifiOnly' AND table_id IS NULL) OR (service_type <> 'WifiOnly' AND table_id IS NOT NULL))` enforces that pairing.
- `order_number integer NOT NULL` — `ck_orders_order_number CHECK (order_number >= 1)`. One number per branch per business date, shared by every item of the order (Proposed, pending owner confirmation: it resets each cafe-local day; rejected alternatives: one global sequence shared by all dates, and an hourly reset). `IOrderNumberAllocator` assigns it before insert.
- `business_date date NOT NULL` — the cafe-local calendar date derived from `cafe_settings.timezone` and `TimeProvider` at submission; it is part of the numbering key, never a client value.
- `service_type text NOT NULL` — `ck_orders_service_type` over `('DineIn', 'Takeaway', 'WifiOnly')`.
- `status text NOT NULL DEFAULT 'Pending'` — `ck_orders_status` over `('Pending', 'Accepted', 'Rejected', 'Expired')`.
- `source text NOT NULL` — `ck_orders_source` over `('Guest', 'Captain')`; the same use case serves both, and only the Captain flow sets `placed_by_user_id`.
- `guest_display_name text NOT NULL` — `ck_orders_guest_display_name_length CHECK (char_length(guest_display_name) BETWEEN 1 AND 64)`; trimmed, no control characters, and the only personal data a guest supplies (FR-IAM-004; guest data minimization TBD-10).
- `guest_device_id text NULL` — `ck_orders_guest_device_id_format CHECK (guest_device_id IS NULL OR (char_length(guest_device_id) BETWEEN 16 AND 64 AND guest_device_id ~ '^[A-Za-z0-9_-]+$'))`; an untrusted client identifier that no authorization decision reads and that is never logged.
- `placed_by_user_id uuid NULL` — `fk_orders_placed_by_user_id` to `tenant_users.id` (ON DELETE RESTRICT); `ix_orders_placed_by_user_id`. NULL for a guest submission.
- `public_reference text NOT NULL` — `ck_orders_public_reference_format CHECK (char_length(public_reference) = 22 AND public_reference ~ '^[A-Za-z0-9_-]{22}$')`; 16 random bytes encoded base64url, and `uq_orders_public_reference` keeps it unique. It is the only identifier a guest receives back.
- `idempotency_key text NOT NULL` — `ck_orders_idempotency_key_length CHECK (char_length(idempotency_key) BETWEEN 1 AND 128)`; `uq_orders_branch_idempotency_key` on `(branch_id, idempotency_key)` makes a replay return the stored order.
- `request_hash text NULL` — `ck_orders_request_hash_format CHECK (request_hash IS NULL OR request_hash ~ '^[0-9a-f]{64}$')`; the lowercase hex SHA-256 of the normalized submission, so a repeat under the same idempotency key with a different payload is refused instead of returning the wrong order (CFMD-406). Present from this migration so the idempotency story needs no second schema change.
- `total_amount numeric(12,2) NOT NULL` — `ck_orders_total_amount_range CHECK (total_amount >= 0)`; always recomputed on the server from current sizes and add-ons.
- `submitted_at timestamptz NOT NULL`, `response_deadline timestamptz NOT NULL` — `ck_orders_response_deadline CHECK (response_deadline > submitted_at)`. The deadline is the submission time plus the `Orders:ResponseWindowSeconds` window (Proposed default 300, pending owner confirmation).
- `responded_by_user_id uuid NULL`, `responded_at timestamptz NULL`, `rejection_reason text NULL` — the decision fields of the later handling story. `ix_orders_responded_by_user_id` covers the foreign key to `tenant_users.id` (ON DELETE RESTRICT). `ix_orders_branch_id_status_responded_at` on `(branch_id, status, responded_at)` supports the dashboard's accepted-order range scan (Story CFMD-470, CFMD-471). `ck_orders_decision_pair CHECK ((responded_at IS NULL AND responded_by_user_id IS NULL) OR (responded_at IS NOT NULL AND responded_by_user_id IS NOT NULL))` keeps the pair consistent, and `ck_orders_rejection_reason CHECK (rejection_reason IS NULL OR (status = 'Rejected' AND char_length(rejection_reason) BETWEEN 1 AND 256))` limits a reason to a rejected order.
- `bill_id uuid NULL` — `fk_orders_bill_id` to `bills.id` (ON DELETE RESTRICT); `ix_orders_bill_id`. The accept use case sets it in the same transaction as the decision (CFMD-426); orders accepted before the bill amendment keep NULL, and development data is never backfilled.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`, each actor foreign key named `fk_orders_created_by` / `fk_orders_updated_by` with ON DELETE RESTRICT and its own index.
- `xmin` row version — the aggregate concurrency token.
- Unique keys: `uq_orders_branch_business_date_number` on `(branch_id, business_date, order_number)`, `uq_orders_public_reference`, `uq_orders_branch_idempotency_key` on `(branch_id, idempotency_key)`. Lookup index: `ix_orders_branch_id_status_submitted_at` on `(branch_id, status, submitted_at)` for the staff queue.

### order_items

Purpose: the immutable priced snapshot of one submitted line, so later catalog edits never rewrite history and the kitchen keeps the exact name, size, price, quantity, and routing it received. Rows are never updated after submission.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_order_items`.
- `order_id uuid NOT NULL` — `fk_order_items_order_id` to `orders.id` (ON DELETE RESTRICT); `ix_order_items_order_id`.
- `line_number integer NOT NULL` — `ck_order_items_line_number CHECK (line_number >= 1)`; `uq_order_items_order_id_line_number` on `(order_id, line_number)` keeps the submitted order stable when the guest and the kitchen read it.
- `product_id uuid NULL`, `product_size_id uuid NULL` — nullable reporting references to `products.id` and `product_sizes.id` (`fk_order_items_product_id`, `fk_order_items_product_size_id`, both ON DELETE RESTRICT, each indexed). Catalogs deactivate rather than delete, so these references never block a deactivation, and a snapshot survives even if a reference is cleared.
- `wifi_package_id uuid NULL` — `fk_order_items_wifi_package_id` to `wifi_packages.id` (ON DELETE RESTRICT); `ix_order_items_wifi_package_id`. `ck_order_items_product_or_wifi CHECK ((product_id IS NULL) <> (wifi_package_id IS NULL))` makes a line exactly one of a product line or a WiFi package line.
- `wifi_duration_minutes integer NULL`, `wifi_speed_mbps numeric(9,2) NULL` — the package snapshots copied at submission; `ck_order_items_wifi_snapshot CHECK (wifi_package_id IS NULL OR (wifi_duration_minutes IS NOT NULL AND wifi_duration_minutes BETWEEN 1 AND 43200))`. A package line stores the package name in `product_name`, `WiFi` in `size_name`, and the package price in `unit_price`/`line_total`, so the receipt copy and the totals stay generic.
- `station_id uuid NULL` — the preparation station captured at submission (`fk_order_items_station_id`, ON DELETE RESTRICT); `ix_order_items_station_id`. NULL when the product had no routing when the order was placed and always NULL for a WiFi package line.
- `product_name text NOT NULL` (CHECK 1..96, `ck_order_items_product_name_length`), `size_name text NOT NULL` (CHECK 1..32, `ck_order_items_size_name_length`) — the snapshot labels.
- `unit_price numeric(12,2) NOT NULL` — `ck_order_items_unit_price_range CHECK (unit_price >= 0)`; the size price at submission.
- `quantity integer NOT NULL` — `ck_order_items_quantity_range CHECK (quantity BETWEEN 1 AND 50)`.
- `line_total numeric(12,2) NOT NULL` — `ck_order_items_line_total_range CHECK (line_total >= 0)`; `quantity * unit_price` plus that line's add-on prices, computed on the server.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`, each indexed with ON DELETE RESTRICT.

### order_item_addons

Purpose: the immutable snapshot of one add-on chosen for an order line.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_order_item_addons`.
- `order_item_id uuid NOT NULL` — `fk_order_item_addons_order_item_id` to `order_items.id` (ON DELETE RESTRICT); `ix_order_item_addons_order_item_id`.
- `product_addon_id uuid NULL` — nullable reporting reference to `product_addons.id` (`fk_order_item_addons_product_addon_id`, ON DELETE RESTRICT, indexed); it never blocks an add-on deactivation.
- `addon_name text NOT NULL` — the snapshot label (CHECK 1..48, `ck_order_item_addons_name_length`).
- `price numeric(12,2) NOT NULL` — `ck_order_item_addons_price_range CHECK (price >= 0)`; the add-on price at submission.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`, each indexed with ON DELETE RESTRICT.

### order_number_counters

Purpose: the per-branch, per-business-date counter that hands out order numbers (Proposed). It exists so numbering is atomic without scanning `orders`, and it is the only mutable row the submission path locks.

- `branch_id uuid NOT NULL` — `fk_order_number_counters_branch_id` to `branches.id` (ON DELETE RESTRICT).
- `business_date date NOT NULL` — the cafe-local date; together with the branch it forms `pk_order_number_counters`.
- `last_number integer NOT NULL` — `ck_order_number_counters_last_number CHECK (last_number >= 1)`; the highest number already handed out for that branch and date.
- `updated_at timestamptz NOT NULL` — the moment of the last increment.
- No `created_at`, `created_by`, or `updated_by`: the counter is derived infrastructure state, not an audited business row.
- Allocation is one statement inside the order transaction: `INSERT INTO order_number_counters (branch_id, business_date, last_number, updated_at) VALUES (..., 1, ...) ON CONFLICT (branch_id, business_date) DO UPDATE SET last_number = order_number_counters.last_number + 1, updated_at = EXCLUDED.updated_at RETURNING last_number`. The conflicting insert holds the row lock until the transaction commits, so concurrent submissions serialize and committed orders never share a number.

### order_response_misses

Purpose: the missed-response record written once when a pending order crosses its response deadline without a decision (CFMD-411, FR-ORD-008) — the branch and the expiry moment, so unanswered orders stay attributable per branch. Payroll, penalties, and deductions are out of scope. A miss is immutable after insertion; the unique key on `order_id` makes a repeat expiry harmless.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_order_response_misses`.
- `order_id uuid NOT NULL` — `uq_order_response_misses_order_id` keeps exactly one miss per order and covers `fk_order_response_misses_order_id` to `orders.id` (ON DELETE RESTRICT).
- `branch_id uuid NOT NULL` — `fk_order_response_misses_branch_id` to `branches.id` (ON DELETE RESTRICT); the first column of `ix_order_response_misses_branch_expired_at`.
- `expired_at timestamptz NOT NULL` — the moment the lazy expiry first recorded the miss; the second column of `ix_order_response_misses_branch_expired_at`, which serves the missed-response summaries.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`, each actor foreign key named `fk_order_response_misses_created_by` / `fk_order_response_misses_updated_by` with ON DELETE RESTRICT and its own index. The expiry command writes rows without an acting user, so both actor columns stay NULL.

### order_response_miss_holders

Purpose: the snapshot of the branch's active staff who held `orders.decide` at the moment a miss was first recorded (CFMD-411) — the attribution record behind the missed-response summaries. Off-shift staff are included because no attendance data exists yet (Proposed, pending owner confirmation; attendance integration is later work).

- `order_response_miss_id uuid NOT NULL` — `fk_order_response_miss_holders_miss_id` to `order_response_misses.id` (ON DELETE RESTRICT); the first column of `pk_order_response_miss_holders`.
- `user_id uuid NOT NULL` — `fk_order_response_miss_holders_user_id` to `tenant_users.id` (ON DELETE RESTRICT); the second column of the composite primary key, with `ix_order_response_miss_holders_user_id` covering the per-staff counts.
- `created_at timestamptz NOT NULL` — the moment the snapshot row was written; the join-table audit exception (no `updated_at`, `created_by`, or `updated_by`), matching the other pure join tables.

### push_subscriptions

Purpose: staff browser Web Push subscriptions for new customer order notifications. One row per browser push endpoint; an endpoint is unique and registering an existing endpoint reassigns it to the current user. Rows are removed on explicit unsubscribe, on a push service `404` or `410`, and when an expired `expires_at` is encountered while loading subscriptions.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_push_subscriptions`.
- `user_id uuid NOT NULL` — `fk_push_subscriptions_user_id` to `tenant_users.id` (ON DELETE RESTRICT); `ix_push_subscriptions_user_id` supports loading a staff member's subscriptions.
- `endpoint text NOT NULL` — `ck_push_subscriptions_endpoint_length CHECK (char_length(endpoint) BETWEEN 1 AND 2048)`; `uq_push_subscriptions_endpoint` keeps the push endpoint unique for upsert reassignment. The endpoint is a subscription secret and is never logged, audited, or returned by the API.
- `p256dh text NOT NULL` — `ck_push_subscriptions_p256dh_length CHECK (char_length(p256dh) BETWEEN 1 AND 512)`; the browser public encryption key, never logged, audited, or returned.
- `auth text NOT NULL` — `ck_push_subscriptions_auth_length CHECK (char_length(auth) BETWEEN 1 AND 512)`; the browser auth secret, never logged, audited, or returned.
- `expires_at timestamptz NULL` — optional browser-provided expiry; expired rows are deleted when subscriptions are loaded for delivery.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`, with `fk_push_subscriptions_created_by` / `fk_push_subscriptions_updated_by` (ON DELETE RESTRICT) and `ix_push_subscriptions_created_by` / `ix_push_subscriptions_updated_by`.

### ai_insight_cards

Purpose: the stored business insight cards published by the AI service for one cafe (FR-AI-001). A card is keyed by the stable `card_key` sent by the AI and upserted by later runs; a dismissed key stays hidden and is skipped by later runs; an expired card keeps its row and is reactivated by the next run. Reads ignore cards once `valid_until` has passed, with no background job.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_ai_insight_cards`.
- `card_key text NOT NULL` — `ck_ai_insight_cards_card_key_length CHECK (char_length(card_key) BETWEEN 1 AND 64)`, lowercase letters, digits, `.`, `_`, `-`; unique through `uq_ai_insight_cards_card_key`.
- `branch_id uuid NULL` — `fk_ai_insight_cards_branch_id` to `branches.id` (ON DELETE RESTRICT); `ix_ai_insight_cards_branch_id`. NULL means tenant-wide; staff see and dismiss only their own branch's cards, and the owner sees and dismisses tenant-wide cards.
- `title`, `observation`, `why_it_matters`, `suggested_action` — `text NOT NULL` with length checks 1..160, 1..1000, 1..600, 1..600 (`ck_ai_insight_cards_*_length`). These are untrusted AI text and are never written to the audit log or SignalR payloads.
- `evidence jsonb NOT NULL` — array of `{key, value}` rows, 1..10 per card, validated before storage.
- `evidence_strength text NOT NULL` — `ck_ai_insight_cards_evidence_strength` over `('Low', 'Medium', 'High')`; maps to confidence 0.4, 0.7, 0.9 in the existing response field.
- `severity text NOT NULL` — `ck_ai_insight_cards_severity` over `('Low', 'Medium', 'High', 'Critical')`.
- `link_target text NOT NULL` — `ck_ai_insight_cards_link_target_length CHECK (char_length(link_target) BETWEEN 1 AND 64)`; one of the 12 allowlisted page tokens returned as `link`, never a free URL.
- `status text NOT NULL` — `ck_ai_insight_cards_status` over `('Open', 'Dismissed', 'Expired')`; an Open card past `valid_until` behaves as Expired, is hidden on read, and is reactivated on the same row by the next run.
- `valid_until timestamptz NOT NULL` — default 24 hours after ingestion, capped at 30 days; `ix_ai_insight_cards_status_valid_until` supports the active-card read.
- `last_run_id text NOT NULL` — `ck_ai_insight_cards_last_run_id_length CHECK (char_length(last_run_id) BETWEEN 1 AND 64)`; the run that last created or replaced the card.
- `dismissed_at timestamptz NULL`, `dismissed_by_user_id uuid NULL` — `fk_ai_insight_cards_dismissed_by_user_id` to `tenant_users.id` (ON DELETE RESTRICT) and `ix_ai_insight_cards_dismissed_by_user_id`; both are NULL while the card is not dismissed.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`.

### ai_insight_runs

Purpose: one row per accepted AI insight run, used for replay statistics and duplicate protection. A repeated `run_id` returns the stored counts with no writes; concurrent identical runs produce one row and no 500.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_ai_insight_runs`.
- `run_id text NOT NULL` — `ck_ai_insight_runs_run_id_length CHECK (char_length(run_id) BETWEEN 1 AND 64)`; unique through `uq_ai_insight_runs_run_id`.
- `processed_at timestamptz NOT NULL`.
- `received`, `created`, `updated`, `skipped_dismissed`, `expired` — `integer NOT NULL` with non-negative checks (`ck_ai_insight_runs_*_non_negative`); `expired` counts cards that had passed `valid_until` or were Expired and were reactivated on the same row by the run.

### guest_mutes

Purpose: the accountable record of a guest device muted by staff (FR-ORD-010, PRD section 8.7). A mute never deletes or rejects orders; it only hides the device's orders from the default staff feed until it is lifted or expires, and the register shows who muted and who lifted each device (CFMD-415, CFMD-416). The device identifier is never returned to staff outside the audit register and never audited.

- `id uuid NOT NULL` — app-generated UUIDv7, `pk_guest_mutes`.
- `branch_id uuid NOT NULL` — `fk_guest_mutes_branch_id` references `branches.id` (ON DELETE RESTRICT); a mute is branch-scoped, so a mute in one branch never hides another branch's orders. `ix_guest_mutes_branch_device` on `(branch_id, device_id)` supports the active-mute lookup the feed performs.
- `order_id uuid NOT NULL` — `fk_guest_mutes_order_id` references `orders.id` (ON DELETE RESTRICT); the order the mute was raised from, which is how staff select a device without typing the raw identifier, and the reference the register shows. **Proposed, pending owner confirmation**: the rejected alternative is storing only the device id, which leaves the register without a human-readable reference because device ids are never returned by the feed.
- `device_id text NOT NULL` (CHECK length 16..64 and `^[A-Za-z0-9_-]+$`, `ck_guest_mutes_device_id_format`) — the stored guest device id of the source order, read from `orders.guest_device_id`; it is never accepted from a staff payload, never audited, and is returned only to `guests.mute.audit` holders.
- `muted_by_user_id uuid NOT NULL` — `fk_guest_mutes_muted_by_user_id` references `tenant_users.id` (ON DELETE RESTRICT); `ix_guest_mutes_muted_by_user_id` supports the per-acting-staff counts of the mute summary.
- `reason text NOT NULL` (CHECK length 3..256 after trimming, `ck_guest_mutes_reason_length`) — the mandatory justification recorded for the mute.
- `expires_at timestamptz NOT NULL` — the mute's expiry; the default is 24 hours after creation and the maximum is 7 days (**Proposed, pending owner confirmation**). A mute without `lifted_at` is active while `expires_at` is in the future.
- `lifted_at timestamptz NULL` and `lifted_by_user_id uuid NULL FK tenant_users.id` (`fk_guest_mutes_lifted_by_user_id`, ON DELETE RESTRICT) — the early-lift record; both are NULL while the mute is not lifted. An expired mute is inactive without being lifted, and no index enforces one active mute per device because the active window is time-dependent: the write path returns the existing active mute instead of creating a second one.
- `created_at timestamptz NOT NULL` — the mute time; `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id` with `ix_guest_mutes_created_by` and `ix_guest_mutes_updated_by`.

### bills

Purpose: the per-table settlement bill (FR-PAY-001 through FR-PAY-005, Story CFMD-425, CFMD-426). One open bill per table: every accepted order attaches to it, and the bill total is the sum of its accepted orders' totals, derived at read time and never stored. Payment state is independent of order state and belongs to the later payments story; this table carries only the bill lifecycle.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_bills`.
- `branch_id uuid NOT NULL` — `fk_bills_branch_id` to `branches.id` (ON DELETE RESTRICT); `ix_bills_branch_id`.
- `table_id uuid NULL` — `fk_bills_table_id` to `branch_tables.id` (ON DELETE RESTRICT); `ix_bills_table_id`. `uq_bills_table_open`, the unique partial index on `table_id` where `status = 'Open'`, allows at most one open bill per table; a concurrent accept that loses the insert race re-reads the winning open bill and never surfaces the database error. A WiFi-only purchase has no table and always receives its own new bill, so NULL table bills are never reused.
- `status text NOT NULL` — `ck_bills_status` over `('Open', 'Closed')`.
- `public_reference text NOT NULL` — `ck_bills_public_reference_format CHECK (char_length(public_reference) = 22 AND public_reference ~ '^[A-Za-z0-9_-]{22}$')`; 16 random bytes encoded base64url, unique through `uq_bills_public_reference`. It is the only bill identifier a guest ever receives (**Proposed, pending owner confirmation**; the rejected alternative is exposing the internal UUID).
- `opened_at timestamptz NOT NULL` — the moment the first accepted order opened the bill.
- `closed_at timestamptz NULL`, `closed_by_user_id uuid NULL` (`fk_bills_closed_by_user_id` to `tenant_users.id`, ON DELETE RESTRICT; `ix_bills_closed_by_user_id`), `close_reason text NULL` — the closing record, filled by the close use case of the later sub-task; all three are NULL while the bill is open. `ck_bills_close_pair` keeps them consistent, and `ck_bills_close_reason` limits a reason to a closed bill (3 to 256 characters after trimming).
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`, each actor foreign key named `fk_bills_created_by` / `fk_bills_updated_by` with ON DELETE RESTRICT and its own index.
- `xmin` row version — the aggregate concurrency token.

### payments

Purpose: the money record of one confirmed or pending payment against a bill (FR-PAY-001 through FR-PAY-005, Story CFMD-425, CFMD-427, CFMD-431). A payment never writes to the order status and an order decision never marks money as paid: payment state is independent of order state. Paid and remaining amounts are computed from `Confirmed` payments only, and Cash, Online, and Hybrid settlement types are derived from the payment methods present and never stored. An Online payment is a guest-submitted proof in `PendingReview` with its screenshot reference, claimed amount, and note; staff review (CFMD-432) confirms or rejects it and never changes the order status.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_payments`.
- `bill_id uuid NOT NULL` — `fk_payments_bill_id` to `bills.id` (ON DELETE RESTRICT). The foreign key is covered by `uq_payments_bill_idempotency_key`, whose first column is `bill_id`.
- `order_id uuid NULL` — `fk_payments_order_id` to `orders.id` (ON DELETE RESTRICT); `ix_payments_order_id`. A payment may settle one named order of the same bill; NULL applies it to the bill as a whole. A payment linked to an order of another bill is refused by the application.
- `method text NOT NULL` — `ck_payments_method` over `('Cash', 'Online')`.
- `status text NOT NULL` — `ck_payments_status` over `('Confirmed', 'PendingReview', 'Rejected')`. Cash payments are created as `Confirmed` because the authorized staff confirmation is the act (CFMD-427); the online payment story reuses the same closed set.
- `amount numeric(12,2) NOT NULL` — `ck_payments_amount_range CHECK (amount > 0)`; an amount above the remaining amount of the bill or of the linked order is refused by the application.
- `confirmed_by_user_id uuid NULL` — `fk_payments_confirmed_by_user_id` to `tenant_users.id` (ON DELETE RESTRICT); `ix_payments_confirmed_by_user_id`.
- `confirmed_at timestamptz NULL` — the confirmation moment recorded by the server through `TimeProvider`; `ck_payments_confirmation_pair CHECK ((status = 'Confirmed') = (confirmed_at IS NOT NULL AND confirmed_by_user_id IS NOT NULL))` keeps the pair consistent with the status. `ix_payments_status_confirmed_at` on `(status, confirmed_at)` supports the dashboard's confirmed-payment range scan (Story CFMD-470, CFMD-471); the branch filter resolves through `bills`.
- `idempotency_key text NOT NULL` — `ck_payments_idempotency_key_length CHECK (char_length(idempotency_key) BETWEEN 1 AND 128)`; `uq_payments_bill_idempotency_key` on `(bill_id, idempotency_key)` makes a repeat with the same key return the stored payment and never count twice.
- `media_reference text NULL` — the neutral media storage key of the uploaded payment screenshot (Story CFMD-431): `ck_payments_media_reference_length CHECK (media_reference IS NULL OR length(media_reference) <= 512)`; only the reference lives here, never the binary, and the key is never audited or logged.
- `claimed_amount numeric(12,2) NULL` — the amount the guest claimed with the proof (Story CFMD-431): `ck_payments_claimed_amount_range CHECK (claimed_amount IS NULL OR claimed_amount > 0)`; it is the pending payment's `amount` until staff confirm a different one (CFMD-432), so the guest's claim survives a partial confirmation.
- `note text NULL` — the guest's optional free-text note of up to 140 characters (Story CFMD-431): `ck_payments_note_length CHECK (note IS NULL OR (length(note) >= 1 AND length(note) <= 140 AND note !~ '[[:cntrl:]]'))`; guest-typed text that must never include personal data and is never audited or logged.
- `ck_payments_online_proof CHECK (method <> 'Online' OR (media_reference IS NOT NULL AND claimed_amount IS NOT NULL))` — an Online payment always carries its proof and claim (Proposed, pending owner confirmation; the rejected alternative is a separate proof table, which would duplicate the payment identity and idempotency key the workflow already needs).
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`, each actor foreign key named `fk_payments_created_by` / `fk_payments_updated_by` with ON DELETE RESTRICT and its own index.
- Payment rows are never physically deleted; settlement history is immutable financial history.

### refund_requests

Purpose: a cafe's request record for a guest asking the cafe to consider returning part or all of a confirmed bill payment. Approval records only the cafe's agreement; no payment provider is called and no payment, bill, order, or receipt is changed (CFMD-466). Refund money movement and chargeback behavior remain TBD-02, TBD-05, and TBD-06.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_refund_requests`.
- `bill_id uuid NOT NULL` — `fk_refund_requests_bill_id` references `bills.id` (ON DELETE RESTRICT); `ix_refund_requests_bill_id`.
- `payment_id uuid NOT NULL` — `fk_refund_requests_payment_id` references `payments.id` (ON DELETE RESTRICT); `ix_refund_requests_payment_id`. The domain requires that the payment is Confirmed and belongs to `bill_id`; existing payment and bill tables are unchanged.
- `order_id uuid NULL` — `fk_refund_requests_order_id` references `orders.id` (ON DELETE RESTRICT); `ix_refund_requests_order_id`. It is copied from the selected payment's optional order.
- `branch_id uuid NOT NULL` — `fk_refund_requests_branch_id` references `branches.id` (ON DELETE RESTRICT); `ix_refund_requests_branch_id`. It is copied from the bill and is used for staff scope checks.
- `public_reference text NOT NULL` — `ck_refund_requests_public_reference_format CHECK (char_length(public_reference) = 22 AND public_reference ~ '^[A-Za-z0-9_-]{22}$')`; 16 random bytes encoded base64url, unique through `uq_refund_requests_public_reference`.
- `idempotency_key text NOT NULL` — `ck_refund_requests_idempotency_key_format CHECK (char_length(idempotency_key) BETWEEN 8 AND 64 AND idempotency_key ~ '^[A-Za-z0-9_-]+$')`; `uq_refund_requests_branch_idempotency_key` on `(branch_id, idempotency_key)` makes a replay within the bill's branch unique.
- `status text NOT NULL` — `ck_refund_requests_status` over `('Open', 'InReview', 'Approved', 'Rejected')`.
- `reason text NOT NULL` — `ck_refund_requests_reason_length CHECK (char_length(btrim(reason)) BETWEEN 3 AND 256)`.
- `details text NULL` — `ck_refund_requests_details_length CHECK (details IS NULL OR char_length(details) <= 2000)`.
- `claimed_amount numeric(12,2) NOT NULL` — `ck_refund_requests_claimed_amount CHECK (claimed_amount > 0)`; the domain also rejects an amount greater than the payment's amount less refunds already Approved for it.
- `guest_display_name text NULL` — the only optional guest contact-like field stored by the request.
- `assigned_user_id uuid NULL` — `fk_refund_requests_assigned_user_id` references `tenant_users.id` (ON DELETE RESTRICT); `ix_refund_requests_assigned_user_id`.
- `resolution_note text NULL`, `decided_by_user_id uuid NULL`, and `decided_at timestamptz NULL` — `fk_refund_requests_decided_by_user_id` references `tenant_users.id` (ON DELETE RESTRICT); `ix_refund_requests_decided_by_user_id`. `ck_refund_requests_decision_pair` requires all three to be populated with a nonblank note for Approved/Rejected, and NULL for Open/InReview.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, and `updated_by uuid NULL FK tenant_users.id`, named `fk_refund_requests_created_by` and `fk_refund_requests_updated_by` with ON DELETE RESTRICT and indexes `ix_refund_requests_created_by` and `ix_refund_requests_updated_by`.
- `xmin` row version — the aggregate concurrency token.

### refund_request_attachments

Purpose: metadata connecting a request to validated evidence in the tenant media store. Binary content stays in media storage; only its scoped key and validation metadata are stored here.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_refund_request_attachments`.
- `refund_request_id uuid NOT NULL` — `fk_refund_request_attachments_refund_request_id` references `refund_requests.id` (ON DELETE RESTRICT); `ix_refund_request_attachments_refund_request_id`.
- `media_key text NOT NULL` — `ck_refund_request_attachments_media_key_length CHECK (char_length(media_key) BETWEEN 1 AND 512)`; this is the tenant-scoped media key, never the file contents.
- `content_type text NOT NULL` — `ck_refund_request_attachments_content_type` over `('image/jpeg', 'image/png', 'image/webp', 'application/pdf')`, matching `MediaPurpose.RefundEvidence`.
- `size_bytes bigint NOT NULL` — `ck_refund_request_attachments_size CHECK (size_bytes > 0)`.
- `sha256 text NOT NULL` — `ck_refund_request_attachments_sha256 CHECK (sha256 ~ '^[0-9a-f]{64}$')`.
- `created_at timestamptz NOT NULL` — time the validated media was attached.

### refund_request_events

Purpose: append-only request lifecycle and staff-action history. Notes are the event/resolution note only; request details and file keys are not audit snapshots.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_refund_request_events`.
- `refund_request_id uuid NOT NULL` — `fk_refund_request_events_refund_request_id` references `refund_requests.id` (ON DELETE RESTRICT); `ix_refund_request_events_refund_request_id`.
- `kind text NOT NULL` — `ck_refund_request_events_kind` over `('Submitted', 'Assigned', 'StatusChanged')`.
- `from_status text NULL` and `to_status text NULL` — `ck_refund_request_events_from_status` and `ck_refund_request_events_to_status` each allow only `('Open', 'InReview', 'Approved', 'Rejected')` when present.
- `actor_kind text NOT NULL` — `ck_refund_request_events_actor_kind` over `('Guest', 'Staff')`; `ck_refund_request_events_actor_pair` requires `actor_user_id` NULL for Guest and non-NULL for Staff.
- `actor_user_id uuid NULL` — `fk_refund_request_events_actor_user_id` references `tenant_users.id` (ON DELETE RESTRICT); `ix_refund_request_events_actor_user_id`.
- `note text NULL` — optional event note; never contains request details or file metadata.
- `occurred_at timestamptz NOT NULL` — event time from `TimeProvider`.

### receipts

Purpose: the immutable digital receipt created exactly once when a bill becomes fully paid (FR-REC-001, Story CFMD-433, CFMD-434). It is a convenience record of what was bought and paid and is never presented as tax-compliance proof (FR-REC-002). A bill force-closed while money is still owed has no receipt. The receipt and its lines and payment snapshots are append-only: application workflows never update or delete them after insertion, so a later product price or order change cannot rewrite history.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_receipts`.
- `bill_id uuid NOT NULL` — `fk_receipts_bill_id` to `bills.id` (ON DELETE RESTRICT); `uq_receipts_bill_id` makes the bill unique, so exactly one receipt exists per fully paid bill and a repeated completion attempts nothing new.
- `branch_id uuid NOT NULL` — `fk_receipts_branch_id` to `branches.id` (ON DELETE RESTRICT); the first column of `ix_receipts_branch_issued_at` on `(branch_id, issued_at)`, which serves the staff reads.
- `receipt_number text NOT NULL` — the stable per-branch number formatted `R-<yyyyMMdd>-<number>` from the cafe-local business date and the daily counter: `ck_receipts_receipt_number_format` over `char_length(receipt_number) BETWEEN 11 AND 32 AND receipt_number ~ '^R-[0-9]{8}-[0-9]+$'`; `uq_receipts_branch_receipt_number` on `(branch_id, receipt_number)`.
- `issued_at timestamptz NOT NULL` — the server time of the completion recorded through `TimeProvider`.
- `total_amount numeric(12,2) NOT NULL` — the bill total at issue: `ck_receipts_total_amount_range CHECK (total_amount >= 0)`.
- `paid_amount numeric(12,2) NOT NULL` — the confirmed amount paid at issue: `ck_receipts_paid_amount_range CHECK (paid_amount > 0)`.
- `remaining_amount numeric(12,2) NOT NULL` — `ck_receipts_fully_paid CHECK (remaining_amount = 0)`; only a bill with zero remaining and no payment awaiting review reaches this table.
- `created_at timestamptz NOT NULL` and `created_by uuid NULL` (`fk_receipts_created_by` to `tenant_users.id`, ON DELETE RESTRICT; `ix_receipts_created_by`) — the completing actor. There is no `updated_at` or `updated_by` because the row is append-only by design.

### receipt_lines

Purpose: the immutable line snapshot copied from the accepted orders' item snapshots when the receipt is issued (Story CFMD-434). WiFi lines are copied the same generic way, and a WiFi line also snapshots the voucher code that was released to the guest (Story CFMD-440, CFMD-443), so the copy never depends on the line type.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_receipt_lines`.
- `receipt_id uuid NOT NULL` — `fk_receipt_lines_receipt_id` to `receipts.id` (ON DELETE RESTRICT); `ix_receipt_lines_receipt_id`.
- `order_number integer NOT NULL` — `ck_receipt_lines_order_number CHECK (order_number >= 1)`; the source order number keeps the grouping and ordering stable.
- `guest_display_name text NOT NULL` — `ck_receipt_lines_guest_name CHECK (char_length(guest_display_name) BETWEEN 1 AND 64 AND guest_display_name !~ '[[:cntrl:]]')`; copied from the order and normalized to `Guest` when the order carried no name. No other personal data is copied.
- `product_name text NOT NULL` — `ck_receipt_lines_product_name CHECK (char_length(product_name) BETWEEN 1 AND 96)`.
- `size_name text NOT NULL` — `ck_receipt_lines_size_name CHECK (char_length(size_name) BETWEEN 1 AND 32)`.
- `addons text NULL` — the comma-joined add-on names copied from the line snapshot: `ck_receipt_lines_addons CHECK (addons IS NULL OR (char_length(addons) BETWEEN 1 AND 512 AND addons !~ '[[:cntrl:]]'))`.
- `quantity integer NOT NULL` — `ck_receipt_lines_quantity CHECK (quantity BETWEEN 1 AND 50)`.
- `unit_price numeric(12,2) NOT NULL` — `ck_receipt_lines_unit_price CHECK (unit_price >= 0 AND unit_price <= 99999999.99)`.
- `line_total numeric(12,2) NOT NULL` — `ck_receipt_lines_line_total CHECK (line_total >= 0 AND line_total <= 99999999.99)`.
- `wifi_code text NULL` — the voucher code released for a WiFi line when the bill was paid: `ck_receipt_lines_wifi_code CHECK (wifi_code IS NULL OR (char_length(wifi_code) BETWEEN 4 AND 64 AND wifi_code ~ '^[A-Za-z0-9-]+$'))`; never present on a product line, never logged, and snapshotted here because a paid receipt may show it.
- `created_at timestamptz NOT NULL` — the issue time. There are no actor or update columns: a line inherits the receipt's actor and is never updated.

### receipt_payments

Purpose: the immutable payment snapshot of the receipt (Story CFMD-434): one row per `Confirmed` payment, carrying only the method, amount, and confirmation time.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_receipt_payments`.
- `receipt_id uuid NOT NULL` — `fk_receipt_payments_receipt_id` to `receipts.id` (ON DELETE RESTRICT); `ix_receipt_payments_receipt_id`.
- `method text NOT NULL` — `ck_receipt_payments_method CHECK (method IN ('Cash', 'Online'))`.
- `amount numeric(12,2) NOT NULL` — `ck_receipt_payments_amount_range CHECK (amount > 0)`.
- `confirmed_at timestamptz NOT NULL` — the payment's stored confirmation time; no staff identity is copied.
- `created_at timestamptz NOT NULL` — the issue time. There is no `payment_id` foreign key because the row is the immutable snapshot itself; the rejected alternative is a reference to `payments`, which would couple the printed record to a mutable payment row.
- There are no actor or update columns: a snapshot inherits the receipt's actor and is never updated.

### receipt_number_counters

Purpose: the per-branch, per-business-date counter that hands out receipt numbers (Proposed). It mirrors `order_number_counters` so numbering is atomic without scanning `receipts` and restarts each cafe-local day.

- `branch_id uuid NOT NULL` — `fk_receipt_number_counters_branch_id` to `branches.id` (ON DELETE RESTRICT).
- `business_date date NOT NULL` — the cafe-local date; together with the branch it forms `pk_receipt_number_counters`.
- `last_number integer NOT NULL` — `ck_receipt_number_counters_last_number CHECK (last_number >= 1)`.
- `updated_at timestamptz NOT NULL` — the moment of the last increment.
- No `created_at`, `created_by`, or `updated_by`: the counter is derived infrastructure state, not an audited business row.
- Allocation uses the same single-statement upsert pattern as order numbers: `INSERT INTO receipt_number_counters (branch_id, business_date, last_number, updated_at) VALUES (..., 1, ...) ON CONFLICT (branch_id, business_date) DO UPDATE SET last_number = receipt_number_counters.last_number + 1, updated_at = EXCLUDED.updated_at RETURNING last_number`, inside the transaction that closes the bill. The receipt number prefixes the counter with `R-` and the business date.

### wifi_settings

Purpose: the cafe's single WiFi policy (FR-WIFI-001, Story CFMD-436, CFMD-437), one row per cafe. `Free` means guests receive the branch network details and no package or token record is ever created; `Paid` enables the package catalog of CFMD-438. The policy is cafe-level and identical for every branch. Switching the policy never deletes the free network details or the packages, so switching back restores the previous state.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_wifi_settings`.
- `policy text NOT NULL DEFAULT 'Free'` — `ck_wifi_settings_policy CHECK (policy IN ('Free', 'Paid'))`.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`, each actor foreign key named `fk_wifi_settings_created_by` / `fk_wifi_settings_updated_by` with ON DELETE RESTRICT and its own index.
- `xmin` row version — the settings concurrency token.
- `uq_wifi_settings_singleton` on `((true))` enforces the single row; the migration seeds it with the default `Free` policy so every cafe starts from the same effective default.

### branch_wifi_networks

Purpose: the optional free WiFi network details of one branch (FR-WIFI-002, Story CFMD-437): network name, security type, and password. The password is guest-visible by design, so it is returned through the future WiFi QR resolution; it is never logged, and the audit deny rule drops it so an audit entry can say only that it changed. The row is kept while the cafe is on the Paid policy, so switching back to Free restores it, and clearing the network removes the row.

- `branch_id uuid NOT NULL` — `fk_branch_wifi_networks_branch_id` to `branches.id` (ON DELETE RESTRICT); it is also `pk_branch_wifi_networks`, so a branch has at most one free network row.
- `ssid text NOT NULL` — `ck_branch_wifi_networks_ssid CHECK (char_length(ssid) BETWEEN 1 AND 32 AND ssid !~ '[[:cntrl:]]')`.
- `security text NOT NULL` — `ck_branch_wifi_networks_security CHECK (security IN ('None', 'WPA', 'WEP'))`.
- `password text NULL` — `ck_branch_wifi_networks_password CHECK (password IS NULL OR (char_length(password) BETWEEN 1 AND 63 AND password !~ '[[:cntrl:]]'))`; the application treats it as optional guest-visible data and never returns it in any audit snapshot.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`, each actor foreign key named `fk_branch_wifi_networks_created_by` / `fk_branch_wifi_networks_updated_by` with ON DELETE RESTRICT and its own index.

### wifi_packages

Purpose: the cafe's paid WiFi packages (FR-WIFI-003, Story CFMD-436, CFMD-438), managed only while the cafe policy is `Paid`. Each package describes one purchasable duration, an optional speed limit, and either unlimited data or a quota. Packages are never physically deleted: deactivation flips the status, and only `Active` packages are selectable by guests. The policy and package catalog are independent: switching the policy never deletes packages.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_wifi_packages`.
- `name text NOT NULL` — `ck_wifi_packages_name CHECK (char_length(name) BETWEEN 1 AND 48 AND name !~ '[[:cntrl:]]')`.
- `duration_minutes integer NOT NULL` — `ck_wifi_packages_duration CHECK (duration_minutes BETWEEN 1 AND 43200)`.
- `speed_mbps numeric(9,2) NULL` — `ck_wifi_packages_speed CHECK (speed_mbps IS NULL OR (speed_mbps > 0 AND speed_mbps <= 999999.99))`; NULL means no speed limit.
- `data_mode text NOT NULL` — `ck_wifi_packages_data_mode CHECK (data_mode IN ('Unlimited', 'Limited'))`.
- `quota_mb integer NULL` — `ck_wifi_packages_quota CHECK (quota_mb IS NULL OR quota_mb BETWEEN 1 AND 1000000)`, and `ck_wifi_packages_quota_mode CHECK ((data_mode = 'Limited') = (quota_mb IS NOT NULL))` keeps the quota and the data mode consistent.
- `price numeric(12,2) NOT NULL` — `ck_wifi_packages_price CHECK (price >= 0)`; a zero price is allowed.
- `sort_order integer NOT NULL` — `ck_wifi_packages_sort_order CHECK (sort_order >= 0)`; the list orders by it and then `id`.
- `status text NOT NULL` — `ck_wifi_packages_status CHECK (status IN ('Active', 'Inactive'))`.
- `uq_wifi_packages_active_name` on `lower(name)` where `status = 'Active'` — two active packages can never share a name, while an inactive one may keep a name that a later active package reuses.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`, each actor foreign key named `fk_wifi_packages_created_by` / `fk_wifi_packages_updated_by` with ON DELETE RESTRICT and its own index.
- `xmin` row version — the package concurrency token.
- Rows are never physically deleted; deactivation is the retirement path.

### branch_wifi_qr

Purpose: the branch's own unguessable WiFi QR code (FR-WIFI-002/003, Story CFMD-436, CFMD-439), separate from the table QR column. The management endpoint reads it and regeneration replaces the code in place, so an old code stops resolving immediately; the code is never logged and never appears in an audit snapshot. One row per branch; the row is created lazily on the first management read or regeneration.

- `branch_id uuid NOT NULL` — `fk_branch_wifi_qr_branch_id` to `branches.id` (ON DELETE RESTRICT); it is also `pk_branch_wifi_qr`, so a branch has at most one WiFi QR row.
- `qr_code text NOT NULL` — `ck_branch_wifi_qr_code_format CHECK (char_length(qr_code) = 22 AND qr_code ~ '^[A-Za-z0-9_-]{22}$')`; `uq_branch_wifi_qr_code` makes every code unique. The same 128-bit URL-safe generator contract as the table QR produces it.
- `status text NOT NULL` — `ck_branch_wifi_qr_status CHECK (status IN ('Active', 'Inactive'))`; only an Active row resolves for guests. This story always stores `Active`; a later story can retire a code without replacing it.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`, each actor foreign key named `fk_branch_wifi_qr_created_by` / `fk_branch_wifi_qr_updated_by` with ON DELETE RESTRICT and its own index.

### wifi_vouchers

Purpose: the imported WiFi voucher pool (FR-WIFI-004, Story CFMD-440, CFMD-441) per paid package. Codes come from the cafe's own router or hotspot system; the platform never invents them. A code is secret-like: it is never logged, never stored in an audit snapshot, and never returned by a list or summary — only the authorized issued lookup of CFMD-443 returns assigned codes. Rows are never physically deleted; voiding is the retirement path.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_wifi_vouchers`.
- `package_id uuid NOT NULL` — `fk_wifi_vouchers_package_id` to `wifi_packages.id` (ON DELETE RESTRICT); the first column of `uq_wifi_vouchers_package_id_code` also serves the package lookup, so no separate index is needed.
- `code text NOT NULL` — `ck_wifi_vouchers_code CHECK (char_length(code) BETWEEN 4 AND 64 AND code ~ '^[A-Za-z0-9-]+$')`; `uq_wifi_vouchers_package_id_code` keeps a code unique inside its package while allowing the same code under another package. Codes are compared exactly (case-sensitive) and stored trimmed.
- `status text NOT NULL` — `ck_wifi_vouchers_status CHECK (status IN ('Available', 'Assigned', 'Void'))`.
- `assigned_order_item_id uuid NULL` — `fk_wifi_vouchers_assigned_order_item_id` to `order_items.id` (ON DELETE RESTRICT); `uq_wifi_vouchers_assigned_order_item_id` (unique, NULLs allowed) is the final guard that one order item never holds two vouchers. It is filled only when the status becomes `Assigned`.
- `assigned_at timestamptz NULL` — the assignment moment; `ck_wifi_vouchers_assignment_pair CHECK ((status = 'Assigned') = (assigned_order_item_id IS NOT NULL AND assigned_at IS NOT NULL))` keeps the pair consistent with the status.
- `imported_by uuid NULL` — `fk_wifi_vouchers_imported_by` to `tenant_users.id` (ON DELETE RESTRICT); `imported_at timestamptz NOT NULL` — who imported the batch and when.
- `updated_at timestamptz NOT NULL` — the last void or assignment; there is no `created_at` because `imported_at` is the creation moment.
- Import and void are audited with counts only (`Added`, `Duplicate`, `Invalid`, `Voided`); the code value never enters an audit entry or a log.

### printers

Purpose: the per-branch printer registry (FR-PRN-001, FR-PRN-003, Story CFMD-444, CFMD-445). A printer belongs to one branch and optionally to one station, carries a closed ESC/POS profile, an informational connection kind, and an Active/Inactive status. The profile's line width and code page are code constants, not stored; adding a profile is a code change.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_printers`.
- `branch_id uuid NOT NULL` — `fk_printers_branch_id` to `branches.id` (ON DELETE RESTRICT); `ix_printers_branch_id`.
- `station_id uuid NULL` — `fk_printers_station_id` to `stations.id` (ON DELETE RESTRICT); `ix_printers_station_id`; the application refuses a station from another branch. NULL means a branch-wide printer.
- `name text NOT NULL` — `ck_printers_name CHECK (char_length(name) BETWEEN 1 AND 64 AND name !~ '[[:cntrl:]]')`.
- `profile text NOT NULL` — `ck_printers_profile CHECK (profile IN ('Escpos80mm', 'Escpos58mm'))`; the closed set is defined in code with its line width and code page.
- `connection_kind text NOT NULL` — `ck_printers_connection_kind CHECK (char_length(connection_kind) BETWEEN 1 AND 32 AND connection_kind !~ '[[:cntrl:]]')`; informational only (for example `Network`, `USB`, `Bluetooth`).
- `status text NOT NULL` — `ck_printers_status CHECK (status IN ('Active', 'Inactive'))`; only an Active printer may be routed.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`, each actor foreign key named `fk_printers_created_by` / `fk_printers_updated_by` with ON DELETE RESTRICT and its own index.
- `xmin` row version — the printer concurrency token.

### print_routes

Purpose: one primary printer per branch, optional station, and document type (FR-PRN-003, Story CFMD-445). The route is configuration, not history: setting a route changes the printer and is audited with the old and new printer; a route to an Inactive printer is refused. A NULL station is the branch-wide default route; the unique index treats NULLs as one value.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_print_routes`.
- `branch_id uuid NOT NULL` — `fk_print_routes_branch_id` to `branches.id` (ON DELETE RESTRICT); `ix_print_routes_branch_id`.
- `station_id uuid NULL` — `fk_print_routes_station_id` to `stations.id` (ON DELETE RESTRICT); `ix_print_routes_station_id`; NULL is the branch-wide default.
- `document_type text NOT NULL` — `ck_print_routes_document_type CHECK (document_type IN ('OrderTicket', 'Receipt'))`.
- `printer_id uuid NOT NULL` — `fk_print_routes_printer_id` to `printers.id` (ON DELETE RESTRICT); `ix_print_routes_printer_id`; the printer must belong to the same branch and be Active.
- `uq_print_routes_branch_station_document` on `(branch_id, station_id, document_type) NULLS NOT DISTINCT` keeps one primary route per branch, station, and document type, including the NULL station default.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`, each actor foreign key named `fk_print_routes_created_by` / `fk_print_routes_updated_by` with ON DELETE RESTRICT and its own index.

### print_jobs

Purpose: the per-branch print queue created by business events (FR-PRN-004, Story CFMD-444, CFMD-446). A job carries a structured document payload, a dedupe key unique per branch, the status lifecycle, bounded attempts, the last closed-list error code, and the connector lease expiry. The payload is a list of text lines with alignment and emphasis, never printer commands, payment proof, or voucher codes. A job is queued only when an Active printer has the matching route; an Inactive printer or a missing route creates no job and never blocks the business event.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_print_jobs`.
- `branch_id uuid NOT NULL` — `fk_print_jobs_branch_id` to `branches.id` (ON DELETE RESTRICT); `ix_print_jobs_branch_id`.
- `printer_id uuid NOT NULL` — `fk_print_jobs_printer_id` to `printers.id` (ON DELETE RESTRICT); `ix_print_jobs_printer_id`.
- `document_type text NOT NULL` — `ck_print_jobs_document_type CHECK (document_type IN ('OrderTicket', 'Receipt'))`.
- `source_type text NOT NULL` — `ck_print_jobs_source_type CHECK (source_type IN ('Order', 'Bill'))`; the business record that created the job.
- `source_id uuid NOT NULL` — the source record id; deliberately not a foreign key because one column serves two source types.
- `dedupe_key text NOT NULL` — `ck_print_jobs_dedupe_key_length CHECK (char_length(dedupe_key) BETWEEN 1 AND 160)`; `<document type>:<source id>:<printer id>`.
- `status text NOT NULL` — `ck_print_jobs_status CHECK (status IN ('Queued', 'Claimed', 'Succeeded', 'Failed', 'Cancelled'))`.
- `attempts integer NOT NULL` — `ck_print_jobs_attempts CHECK (attempts >= 0)`; incremented by a failed connector report.
- `max_attempts integer NOT NULL` — `ck_print_jobs_max_attempts CHECK (max_attempts BETWEEN 1 AND 3)`; the Proposed bound of 3 attempts.
- `last_error_code text NULL` — `ck_print_jobs_last_error_code CHECK (last_error_code IS NULL OR last_error_code IN ('PrinterOffline', 'PaperOut', 'PayloadRejected', 'Unknown'))`.
- `document_payload jsonb NOT NULL` — the structured line list; never filtered or joined.
- `lease_expires_at timestamptz NULL` — the claim lease; the default is 60 seconds and an expired lease returns the job to Queued without counting an attempt (Proposed, pending owner confirmation).
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`.
- `uq_print_jobs_branch_dedupe_key` on `(branch_id, dedupe_key)` makes a repeated business event a no-op.
- Lifecycle (Story CFMD-447): a connector claims the oldest Queued job of its branch and the claim sets `status = 'Claimed'` with `lease_expires_at`; a success report is the only path to `Succeeded`; a failure report increments `attempts`, stores the closed-list `last_error_code`, and returns the job to `Queued`, or to `Failed` once `attempts` reaches `max_attempts`; staff cancel a Queued, Claimed, or Failed job to `Cancelled`; requeueing a Failed job returns it to `Queued` with `attempts = 0` and `last_error_code = NULL` (Proposed, pending owner confirmation).

### print_connectors

Purpose: the per-branch local connector registrations that print the queue (FR-PRN-005, Story CFMD-444, CFMD-447). A connector key is returned once at creation and stored only as a SHA-256 hash; the raw key, the hash, and any prefix of either are never logged, audited, or returned again. A key authenticates only its own branch.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_print_connectors`.
- `branch_id uuid NOT NULL` — `fk_print_connectors_branch_id` to `branches.id` (ON DELETE RESTRICT); `ix_print_connectors_branch_id`.
- `name text NOT NULL` — `ck_print_connectors_name CHECK (char_length(name) BETWEEN 1 AND 64 AND name !~ '[[:cntrl:]]')`; operator-facing label for the machine.
- `key_hash text NOT NULL` — `ck_print_connectors_key_hash CHECK (char_length(key_hash) = 64)`; `uq_print_connectors_key_hash` is unique because the hash is the credential lookup key. Only the hash is stored; the key exists in the creation response only.
- `status text NOT NULL` — `ck_print_connectors_status CHECK (status IN ('Active', 'Revoked'))`; a Revoked connector is refused exactly like an unknown key.
- `last_seen_at timestamptz NULL` — the last successful authenticated claim; a request that is refused never updates it.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`, each actor foreign key named `fk_print_connectors_created_by` / `fk_print_connectors_updated_by` with ON DELETE RESTRICT and its own index.

### inventory_items

Purpose: the cafe-wide inventory item catalog (FR-INV-001, FR-INV-002, Story CFMD-448, CFMD-449). Items are shared by every branch and carry no branch column; stock quantities live in the per-branch batches defined under `inventory_batches` below. Inventory is operational stock only: no recipes, purchasing, suppliers, or accounting (FR-INV-007). Deactivation keeps the row and its history, and the unique name index covers only `Active` rows, so a retired name can be reused.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_inventory_items`.
- `name text NOT NULL` — `ck_inventory_items_name CHECK (char_length(name) BETWEEN 1 AND 96 AND name !~ '[[:cntrl:]]')`; trimmed, original spelling preserved.
- `unit text NOT NULL` — `ck_inventory_items_unit CHECK (unit IN ('Kg', 'G', 'L', 'Ml', 'Piece', 'Pack'))`; a closed set in code, not a configurable catalog.
- `low_stock_threshold numeric(12,3) NOT NULL` — `ck_inventory_items_low_stock_threshold CHECK (low_stock_threshold >= 0)`; the fixed quantity precision shared with the later stock columns.
- `tracks_expiry boolean NOT NULL` — when false the item's batches carry no expiry date.
- `near_expiry_days integer NOT NULL DEFAULT 7` — `ck_inventory_items_near_expiry_days CHECK (near_expiry_days >= 0)`; the Proposed default of 7 days (pending owner confirmation).
- `status text NOT NULL` — `ck_inventory_items_status CHECK (status IN ('Active', 'Inactive'))`; only an Active item accepts a new receipt.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`, each actor foreign key named `fk_inventory_items_created_by` / `fk_inventory_items_updated_by` with ON DELETE RESTRICT and its own index.
- `xmin` row version — the item concurrency token.
- `uq_inventory_items_active_name` on `lower(name)` where `status = 'Active'` (a raw expression index written in the migration, as `architecture/database-conventions.md` requires) keeps active item names unique case-insensitively; inactive rows stay outside the index.

### inventory_batches

Purpose: one stock receipt for a cafe-wide inventory item at one branch (FR-INV-001, FR-INV-002, FR-INV-007, Story CFMD-448, CFMD-450). A batch records the quantity received, the quantity still remaining, the received date, the expiry date when the item tracks expiry, and the receiver. Rows are never hard-deleted and a receipt is never edited, so a deactivated item keeps its history and corrections arrive as movements in a later story.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_inventory_batches`.
- `item_id uuid NOT NULL` — `fk_inventory_batches_item_id` to `inventory_items.id` (ON DELETE RESTRICT); `ix_inventory_batches_item_id`.
- `branch_id uuid NOT NULL` — `fk_inventory_batches_branch_id` to `branches.id` (ON DELETE RESTRICT). The branch is the first column of `uq_inventory_batches_branch_idempotency_key`, so the foreign key is covered by that index.
- `received_quantity numeric(12,3) NOT NULL` — `ck_inventory_batches_received_quantity CHECK (received_quantity >= 0)`; the same fixed precision as `inventory_items.low_stock_threshold`.
- `remaining_quantity numeric(12,3) NOT NULL` — `ck_inventory_batches_remaining_quantity CHECK (remaining_quantity >= 0 AND remaining_quantity <= received_quantity)`; it equals the received quantity at creation and only a later movement reduces it.
- `received_date date NOT NULL` — the calendar date the branch received the stock, supplied by the receiver (Proposed, pending owner confirmation: a `date` rather than a `timestamptz`, because the expiry rule compares calendar dates and the rejected alternative would make that comparison depend on the cafe timezone for no operational gain).
- `expiry_date date NULL` — `ck_inventory_batches_expiry_not_before_received CHECK (expiry_date IS NULL OR expiry_date >= received_date)`. It is required when the item tracks expiry and refused when it does not, so an item without expiry tracking always stores NULL.
- `received_by_user_id uuid NOT NULL` — `fk_inventory_batches_received_by_user_id` to `tenant_users.id` (ON DELETE RESTRICT); `ix_inventory_batches_received_by_user_id`.
- `idempotency_key text NOT NULL` — `ck_inventory_batches_idempotency_key_length CHECK (char_length(idempotency_key) BETWEEN 8 AND 64)`; `uq_inventory_batches_branch_idempotency_key` on `(branch_id, idempotency_key)` makes a retried receipt return the stored batch instead of receiving the stock twice.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`, each actor foreign key named `fk_inventory_batches_created_by` / `fk_inventory_batches_updated_by` with ON DELETE RESTRICT and its own index.
- `xmin` row version — retained for the later movement updates that reduce `remaining_quantity`; a receipt itself never edits the row.

### stock_movements

Purpose: one signed change applied to a branch stock batch (FR-INV-003, FR-INV-004, FR-INV-005, Story CFMD-452, CFMD-453). Every new receipt writes a matching `Receive` row in the same transaction; `Consume`, `Waste`, and `Adjust` rows are recorded manually. A `Consume` or `Waste` command that spans several batches produces one row per touched batch. Rows are append-only and never hard-deleted, and `inventory_batches.remaining_quantity` changes only through these rows and the creating receipt.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_stock_movements`.
- `item_id uuid NOT NULL` — `fk_stock_movements_item_id` to `inventory_items.id` (ON DELETE RESTRICT); `ix_stock_movements_item_id`.
- `branch_id uuid NOT NULL` — `fk_stock_movements_branch_id` to `branches.id` (ON DELETE RESTRICT); `ix_stock_movements_branch_id`.
- `batch_id uuid NOT NULL` — `fk_stock_movements_batch_id` to `inventory_batches.id` (ON DELETE RESTRICT); `ix_stock_movements_batch_id`.
- `type text NOT NULL` — `ck_stock_movements_type CHECK (type IN ('Receive', 'Consume', 'Waste', 'Adjust'))`; `Receive` is written only by the receipt path and the three other labels only by a manual movement command.
- `quantity numeric(12,3) NOT NULL` — signed with the same fixed precision as every other stock quantity; `ck_stock_movements_quantity CHECK (quantity <> 0 AND quantity >= -999999999.999 AND quantity <= 999999999.999)` and `ck_stock_movements_quantity_sign CHECK ((type = 'Receive' AND quantity > 0) OR (type IN ('Consume', 'Waste') AND quantity < 0) OR (type = 'Adjust' AND quantity <> 0))`.
- `reason text NULL` — `ck_stock_movements_reason CHECK (reason IS NULL OR (char_length(btrim(reason)) BETWEEN 1 AND 500 AND reason !~ '[[:cntrl:]]'))`; `ck_stock_movements_reason_required CHECK (type = 'Receive' OR reason IS NOT NULL)` keeps a user-supplied reason on every manual movement and leaves the generated receipt row without one.
- `idempotency_key text NOT NULL` — `ck_stock_movements_idempotency_key_length CHECK (char_length(idempotency_key) BETWEEN 8 AND 64)`; `uq_stock_movements_branch_key_batch` on `(branch_id, idempotency_key, batch_id)` makes a retried command return the stored rows instead of applying the stock twice, while one command that spans several batches keeps one row per batch under the same key.
- `created_at timestamptz NOT NULL` — the movement time. `created_by uuid NULL FK tenant_users.id` is the actor, named `fk_stock_movements_created_by` with ON DELETE RESTRICT and its own index. Rows are never updated, so the table carries no `updated_at`, `updated_by`, or `xmin`.

### inventory_alerts

Purpose: one open or resolved stock condition at one branch (FR-INV-005, FR-INV-006, Story CFMD-452, CFMD-455). A low-stock alert is raised by the check that runs after a receipt or a movement; near-expiry and expired alerts are raised by the check that runs when the alert list or the stock overview is read. An unchanged condition never raises a second open alert, a cleared condition resolves the existing row, and resolved rows are kept so the history of a condition survives. Automatic menu availability from stock is not built and `out_of_stock` and `expired` stay reserved (FR-MENU-004 boundary); the notification provider and channel stay open (TBD-09), so the row records only whether its single send succeeded.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_inventory_alerts`.
- `item_id uuid NOT NULL` — `fk_inventory_alerts_item_id` to `inventory_items.id` (ON DELETE RESTRICT); `ix_inventory_alerts_item_id`.
- `branch_id uuid NOT NULL` — `fk_inventory_alerts_branch_id` to `branches.id` (ON DELETE RESTRICT); `ix_inventory_alerts_branch_id`.
- `batch_id uuid NULL` — `fk_inventory_alerts_batch_id` to `inventory_batches.id` (ON DELETE RESTRICT); `ix_inventory_alerts_batch_id`. It names the batch for `NearExpiry` and `Expired` and stays NULL for the item-wide `LowStock` alert.
- `kind text NOT NULL` — `ck_inventory_alerts_kind CHECK (kind IN ('LowStock', 'NearExpiry', 'Expired'))`.
- `state text NOT NULL` — `ck_inventory_alerts_state CHECK (state IN ('Open', 'Resolved'))`.
- `raised_at timestamptz NOT NULL` — when the condition was first observed; a repeated evaluation of the same open condition never changes it.
- `resolved_at timestamptz NULL` — `ck_inventory_alerts_resolved CHECK ((state = 'Open' AND resolved_at IS NULL) OR (state = 'Resolved' AND resolved_at IS NOT NULL))` and `ck_inventory_alerts_resolved_not_before_raised CHECK (resolved_at IS NULL OR resolved_at >= raised_at)`.
- `notified_at timestamptz NULL` — the one successful send of a raised alert through the notification boundary; it stays NULL when the send fails, so the alert is kept and marked unsent; `ck_inventory_alerts_notified_not_before_raised CHECK (notified_at IS NULL OR notified_at >= raised_at)`.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`, each actor foreign key named `fk_inventory_alerts_created_by` / `fk_inventory_alerts_updated_by` with ON DELETE RESTRICT and its own index. Resolving an open row updates it in place, so a resolved alert keeps its replaceable snapshot but never changes its kind, batch, or raise time.
- `uq_inventory_alerts_open_batch` on `(item_id, branch_id, kind, batch_id)` where `state = 'Open' AND batch_id IS NOT NULL` and `uq_inventory_alerts_open_item` on `(item_id, branch_id, kind)` where `state = 'Open' AND batch_id IS NULL` raise the open-condition rule in the database. Two partial indexes are required because PostgreSQL treats NULL values as distinct in a unique index, so one index over the nullable `batch_id` would not stop a second open item-wide alert.

### attendance_settings

Purpose: the cafe-wide attendance mode (FR-ATT-001, FR-ATT-002, Story CFMD-456, CFMD-457). One row per tenant database, seeded as `Off` by the migration, so attendance stays disabled until a cafe opts in. `Qr` uses the rotating branch sessions defined under `attendance_qr_sessions` below, and `Device` is reserved for the device ingestion of the later task. Only a holder of `cafe.attendance.manage` changes the mode, and every change is audited with the changed field only.

- `id uuid NOT NULL` — the single row's app-generated UUID; `pk_attendance_settings`.
- `mode text NOT NULL DEFAULT 'Off'` — `ck_attendance_settings_mode CHECK (mode IN ('Off', 'Qr', 'Device'))`.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`, each actor foreign key named `fk_attendance_settings_created_by` / `fk_attendance_settings_updated_by` with ON DELETE RESTRICT and its own index.
- `xmin` row version — the settings change concurrency token.
- `uq_attendance_settings_singleton` on `((true))` keeps the row single; it is a raw expression index written in the migration as `architecture/database-conventions.md` requires.

### attendance_qr_sessions

Purpose: one rotating attendance QR token for one branch (FR-ATT-002, FR-ATT-003, Story CFMD-456, CFMD-457). A holder of `attendance.qr.manage` issues the current token for their branch; a still-valid session is returned again instead of a new one, and a new token is issued only after the previous window closed. The token is 32 random bytes as 43 base64url characters, unique, tied to the branch, and valid for 10 minutes (Proposed, pending owner confirmation). It appears only in the issuing response and is never logged or audited; a later scan is checked server-side against the window.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_attendance_qr_sessions`.
- `branch_id uuid NOT NULL` — `fk_attendance_qr_sessions_branch_id` to `branches.id` (ON DELETE RESTRICT); `ix_attendance_qr_sessions_branch_valid_to` on `(branch_id, valid_to)` finds the current or latest session of a branch.
- `token text NOT NULL` — `ck_attendance_qr_sessions_token CHECK (token ~ '^[A-Za-z0-9_-]{43}$')`; `uq_attendance_qr_sessions_token` is unique so one token never belongs to two branches.
- `valid_from timestamptz NOT NULL`, `valid_to timestamptz NOT NULL` — `ck_attendance_qr_sessions_window CHECK (valid_to > valid_from)`. The window is fixed at creation; a session is never extended.
- `created_at timestamptz NOT NULL` and `created_by uuid NOT NULL FK tenant_users.id`, the actor foreign key named `fk_attendance_qr_sessions_created_by` with ON DELETE RESTRICT and its own index. Rows are never updated or deleted by the application.

### attendance_records

Purpose: one staff attendance entry per check-in with its pairing check-out (FR-ATT-003, FR-ATT-004, Story CFMD-456, CFMD-458, CFMD-461). A scan of a valid branch session, or a matched device event, creates a check-in when the staff member has no open record and closes the open record otherwise. Identity always comes from the account or the branch's mapped device code, never from a raw token or code alone, and a record belongs to one branch. Replays are refused twice over: `uq_attendance_records_staff_check_in_session` and `uq_attendance_records_staff_check_out_session` keep one use of a QR session per staff member and direction, and `uq_attendance_records_open_staff` keeps at most one open record per staff member. A `Qr` record carries the scanned sessions; a `Device` record carries no session and is traced by the referencing `attendance_device_events.record_id`.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_attendance_records`.
- `branch_id uuid NOT NULL` — the branch whose QR session was scanned or whose device posted the event; `fk_attendance_records_branch_id` to `branches.id` (ON DELETE RESTRICT).
- `staff_id uuid NOT NULL` — the signed-in account that scanned or the account mapped to the device code; `fk_attendance_records_staff_id` to `tenant_users.id` (ON DELETE RESTRICT).
- `check_in_at timestamptz NOT NULL` — the server time of a QR check-in or the validated device event time of a device check-in; `ck_attendance_records_window CHECK (check_out_at IS NULL OR check_out_at > check_in_at)` applies to both.
- `check_out_at timestamptz NULL` — null while the record is open.
- `check_in_session_id uuid NULL` — the scanned session of a QR check-in, and NULL for a Device check-in; `fk_attendance_records_check_in_session_id` to `attendance_qr_sessions.id` (ON DELETE RESTRICT).
- `check_out_session_id uuid NULL` — the later scanned session of a QR check-out, never the check-in session, and NULL for a Device check-out; `fk_attendance_records_check_out_session_id` to `attendance_qr_sessions.id` (ON DELETE RESTRICT).
- `source text NOT NULL DEFAULT 'Qr'` — `ck_attendance_records_source CHECK (source IN ('Qr', 'Device'))` and `ck_attendance_records_source_shape CHECK ((source = 'Qr' AND check_in_session_id IS NOT NULL) OR (source = 'Device' AND check_in_session_id IS NULL AND check_out_session_id IS NULL))`. The shape check is how the ERD represents the Prompt 61 conflict: the earlier NOT NULL session column could not hold a Device record.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`.
- `uq_attendance_records_staff_check_in_session` on `(staff_id, check_in_session_id)` is unique, so a staff member never checks in twice with one session; Device rows have a NULL session and stay outside this rule.
- `uq_attendance_records_staff_check_out_session` on `(staff_id, check_out_session_id)` is unique for rows where `check_out_session_id IS NOT NULL`, so one session never checks out the same staff member twice.
- `uq_attendance_records_open_staff` on `(staff_id)` is unique for rows where `check_out_at IS NULL`, so a staff member never has two open records whatever the source.
- `ix_attendance_records_branch_check_in_at` on `(branch_id, check_in_at)` serves the branch-scoped history; `ix_attendance_records_staff_check_in_at` on `(staff_id, check_in_at)` serves the staff filter and the open-record lookup.

### attendance_devices

Purpose: the per-branch fingerprint device registrations used by Device attendance (FR-ATT-004, Story CFMD-459, CFMD-460). A device key is returned once at creation and stored only as a SHA-256 hash; the raw key, the hash, and any prefix of either are never logged, audited, or returned again. A key authenticates only its own branch. The device protocols and connector software stay outside this API boundary.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_attendance_devices`.
- `branch_id uuid NOT NULL` — `fk_attendance_devices_branch_id` to `branches.id` (ON DELETE RESTRICT); `ix_attendance_devices_branch_id`.
- `name text NOT NULL` — `ck_attendance_devices_name CHECK (char_length(name) BETWEEN 1 AND 64 AND name !~ '[[:cntrl:]]')`; the operator-facing label for the device.
- `key_hash text NOT NULL` — `ck_attendance_devices_key_hash CHECK (char_length(key_hash) = 64)`; `uq_attendance_devices_key_hash` is unique because the hash is the credential lookup key. Only the hash is stored; the key exists in the creation response only.
- `status text NOT NULL` — `ck_attendance_devices_status CHECK (status IN ('Active', 'Revoked'))`; a Revoked device is refused exactly like an unknown key.
- `last_seen_at timestamptz NULL` — the last successfully authenticated event post; a refused request never updates it.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`, each actor foreign key named `fk_attendance_devices_created_by` / `fk_attendance_devices_updated_by` with ON DELETE RESTRICT and its own index.

### attendance_device_codes

Purpose: the per-branch mapping from a device's user code to exactly one staff account (FR-ATT-004, Story CFMD-459, CFMD-460). A code belongs to one staff member and a staff member has at most one code in a branch, so the branch and code pair and the branch and staff pair are both unique. A device event whose code has no row is kept unmatched for review instead of creating a record.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_attendance_device_codes`.
- `branch_id uuid NOT NULL` — `fk_attendance_device_codes_branch_id` to `branches.id` (ON DELETE RESTRICT); `ix_attendance_device_codes_branch_id`.
- `staff_id uuid NOT NULL` — `fk_attendance_device_codes_staff_id` to `tenant_users.id` (ON DELETE RESTRICT); `ix_attendance_device_codes_staff_id`.
- `device_code text NOT NULL` — `ck_attendance_device_codes_value CHECK (char_length(device_code) BETWEEN 1 AND 64 AND device_code !~ '[[:cntrl:]]')`; the code the device sends for this staff member, stored as entered and never used as a credential by itself.
- `uq_attendance_device_codes_branch_code` on `(branch_id, device_code)` is unique, so one code never maps to two staff members in the same branch.
- `uq_attendance_device_codes_branch_staff` on `(branch_id, staff_id)` is unique, so a staff member never has two codes in the same branch.
- `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL`, `created_by uuid NULL FK tenant_users.id`, `updated_by uuid NULL FK tenant_users.id`, each actor foreign key named `fk_attendance_device_codes_created_by` / `fk_attendance_device_codes_updated_by` with ON DELETE RESTRICT and its own index.

### attendance_device_events

Purpose: one received fingerprint event (FR-ATT-004, Story CFMD-459, CFMD-461). The device connector posts it with the device key; the idempotency key is the device and its event id, so a repeated event is a duplicate and creates nothing. A matched code creates a check-in or closes the open record exactly like the QR pairing; an unknown or unusable code is kept `Unmatched` with no record and can be reprocessed after mapping. An event outside the acceptance window is rejected at ingestion and never stored, and a rejected or duplicate event produces no row. The row references the record it produced. Events have no staff actor column because they arrive from the device; the staff reprocess action is audited separately.

- `id uuid NOT NULL` — app-generated UUIDv7; `pk_attendance_device_events`.
- `device_id uuid NOT NULL` — `fk_attendance_device_events_device_id` to `attendance_devices.id` (ON DELETE RESTRICT); `ix_attendance_device_events_device_status_occurred_at` on `(device_id, status, occurred_at)` serves the device history, the unmatched review, and reprocessing.
- `device_event_id text NOT NULL` — `ck_attendance_device_events_event_id CHECK (char_length(device_event_id) BETWEEN 1 AND 128 AND device_event_id !~ '[[:cntrl:]]')`; `uq_attendance_device_events_device_event` on `(device_id, device_event_id)` is unique, which is the idempotency rule.
- `device_code text NOT NULL` — `ck_attendance_device_events_code CHECK (char_length(device_code) BETWEEN 1 AND 64 AND device_code !~ '[[:cntrl:]]')`; the code exactly as the device sent it, matched to `attendance_device_codes` when the event is processed.
- `occurred_at timestamptz NOT NULL` — the device event time; accepted only within the 7 day backfill and 5 minute future tolerance (Proposed, pending owner confirmation). The value becomes the check-in or check-out time.
- `direction text NULL` — `ck_attendance_device_events_direction CHECK (direction IN ('In', 'Out'))`; recorded for review, while pairing follows the QR rule regardless of the hint (Proposed, pending owner confirmation).
- `status text NOT NULL` — `ck_attendance_device_events_status CHECK (status IN ('Processed', 'Unmatched'))`; a later reprocess moves an Unmatched row to Processed with its record reference.
- `record_id uuid NULL` — `fk_attendance_device_events_record_id` to `attendance_records.id` (ON DELETE RESTRICT) and its own index; set only when the event produced or closed a record, so it is never used as a replay key.
- `received_at timestamptz NOT NULL` — the server receipt time; `created_at timestamptz NOT NULL`, `updated_at timestamptz NOT NULL` changes when a reprocess marks the event Processed. The event rows carry no `created_by` or `updated_by`; the device key is the origin and the staff reprocess is audited on the actor.


- Per-user branch limits (FR-IAM-002 configured branch restrictions) remain out of scope; station catalogs are defined under `stations` above.
- Cafe tables and QR codes — the `branch_tables` schema and QR column are defined above; the customer table QR journeys and reprint flows remain later work (FR-CAF-004).
- Product images (FR-MENU-002); the product catalog and per-branch availability schemas are defined above. The reviewed menu import draft is modeled by `menu_import_sessions` and `menu_import_draft_items` above, while the extraction provider contract remains TBD-22 and the AI team's API. Promotional banners are modeled by `promo_banners` above; branch-specific banners remain an open item, and advanced offer or discount rules stay out of scope (TBD-15).
- Ordering beyond the schema — guest status reads, captain (assisted) ordering, staff accept/reject handling, expiry of unanswered orders, and guest device mutes shipped with their own stories (FR-ORD-001 through FR-ORD-010), and the `orders`, `order_items`, `order_item_addons`, `order_number_counters`, `order_response_misses`, `order_response_miss_holders`, and `guest_mutes` schemas are defined above. Customer identity stays absent by design (FR-IAM-004; guest data minimization TBD-10); blocking by IP address is not modeled (FR-ORD-010).
- Online payment provider settlement and refund money movement — cafe refund requests are recorded separately in `refund_requests`, `refund_request_attachments`, and `refund_request_events`; approval records the cafe's decision and does not change payments, bills, orders, or receipts. Provider settlement and chargeback behavior remains TBD-02, TBD-05, and TBD-06.
- Paid WiFi purchases and redemption — package order lines, voucher assignment and release, issued lookup, and router/captive-portal integration (FR-WIFI-004 through FR-WIFI-006; TBD-07, TBD-08); the `wifi_settings`, `branch_wifi_networks`, `wifi_packages`, `branch_wifi_qr`, and `wifi_vouchers` schemas are defined above.
- Attendance beyond the settings, the QR sessions, the check-in/check-out records, the registered devices, and the received device events — attendance reporting and payroll exports (FR-ATT-001 through FR-ATT-004); the `attendance_settings`, `attendance_qr_sessions`, `attendance_records`, `attendance_devices`, `attendance_device_codes`, and `attendance_device_events` schemas are defined above.
- Printing beyond the registry, routes, queue, and connector API — the Windows and Android connector applications and the printer drivers themselves (FR-PRN-001 through FR-PRN-005; the PRD marks the hardware/protocol matrix TBD-13); the `printers`, `print_routes`, `print_jobs`, and `print_connectors` schemas and the connector HTTP API are defined above and in `architecture/api-and-configuration-reference.md`.
- Inventory beyond the item catalog, its receipts, their movements, and their alerts — stock counts and scheduled alert evaluation (FR-INV-001 through FR-INV-007; rule 18 keeps automatic deduction out, and stock-driven menu availability stays unbuilt); the `inventory_items`, `inventory_batches`, `stock_movements`, and `inventory_alerts` schemas are defined above.
- Reporting and analytics — read-model queries over the later operational tables (FR-ANL-001 through FR-ANL-004; revenue definitions TBD-16).
- AI insights beyond stored card ingestion — open-ended owner chat and other insight structures (FR-AI-001, FR-AI-002; provider decisions TBD-22); the `ai_insight_cards` and `ai_insight_runs` schemas are defined above.
- Notifications — tenant-borne event delivery and its traceable attempts (FR-NOT-001, FR-NOT-002; TBD-09). The attempts are recorded platform-side in `notification_attempts` (`architecture/erd-master.md`) because the same boundary also serves platform events; `inventory_alerts.notified_at` keeps the tenant-side send result, and no Tenant notification-attempt table exists; `push_subscriptions` stores staff web push browser subscriptions only.
- Google Review — external final journey step; nothing hosted here (PRD section 9 rule 22).
- Tax eReceipt/eInvoice integration (TBD-14) — printing is not tax compliance (rule 16).
- Backup retention/frequency specifics (TBD-19) — per-database backups are operational work, not schema.
- Structured per-day opening-hours tables (FR-CAF-002 keeps a summary column until an approved shape exists).

## TBD register

| PRD ID | Neutral title |
|---|---|
| TBD-20 | Audit log retention and tamper-resistance requirements |
| TBD-22 | AI provider and extraction contract for menu imports |
| — | Media object storage provider and cleanup policy (references only are modeled — the `cafe_settings` logo; no PRD TBD number exists; physical media deletion is the approved exception, rule 23) |

`CFMD-74` consumes this ERD for entity classes and migrations. Story CFMD-323 adds the refresh-token table in a later Tenant migration. Tenant databases provisioned before that migration need it applied; the mechanism for applying migrations to existing tenant databases remains an open item.
