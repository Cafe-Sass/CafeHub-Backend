-- Realistic load seed: one year of an active cafe, generated in-database.
--
-- Run against a LOCAL or STAGING tenant database only, after the normal demo
-- seed has created branches, tables, products, and sizes:
--
--   psql "$TENANT_DB_URL" -v orders=65700 -v open_bills=2000 \
--     -f tests/load/seed-realistic.sql
--
-- Defaults model ~180 orders/day for 365 days across the existing branches
-- (65700 orders, ~131k order items, one closed bill + payment + receipt per
-- accepted order) plus an open-bill pool for bill-close load runs. Open bills
-- carry no table_id because uq_bills_table_open allows one open bill per
-- table, which would cap the pool at the table count.
--
-- Re-runnable: rows from a previous run are deleted first by their
-- 'loadseed-' reference prefix. No real customer data, no secrets.

\if :{?orders}
\else
\set orders 65700
\endif
\if :{?open_bills}
\else
\set open_bills 2000
\endif

BEGIN;

DELETE FROM receipt_lines WHERE receipt_id IN
  (SELECT r.id FROM receipts r JOIN bills b ON b.id = r.bill_id
   WHERE b.public_reference LIKE 'loadseed%');
DELETE FROM receipt_payments WHERE receipt_id IN
  (SELECT r.id FROM receipts r JOIN bills b ON b.id = r.bill_id
   WHERE b.public_reference LIKE 'loadseed%');
DELETE FROM receipts WHERE bill_id IN
  (SELECT id FROM bills WHERE public_reference LIKE 'loadseed%');
DELETE FROM payments WHERE idempotency_key LIKE 'loadseed-%';
DELETE FROM order_items WHERE order_id IN
  (SELECT id FROM orders WHERE public_reference LIKE 'loadseed%');
DELETE FROM orders WHERE public_reference LIKE 'loadseed%';
DELETE FROM bills WHERE public_reference LIKE 'loadseed%';

CREATE TEMP TABLE load_branches ON COMMIT DROP AS
SELECT id, row_number() OVER (ORDER BY name) - 1 AS rn,
       count(*) OVER () AS total
FROM branches;

CREATE TEMP TABLE load_tables ON COMMIT DROP AS
SELECT id, branch_id,
       row_number() OVER (PARTITION BY branch_id ORDER BY number) - 1 AS rn,
       count(*) OVER (PARTITION BY branch_id) AS total
FROM branch_tables;

CREATE TEMP TABLE load_sizes ON COMMIT DROP AS
SELECT s.id AS size_id, s.product_id, p.name AS product_name,
       s.name AS size_name, s.price, p.station_id,
       row_number() OVER (ORDER BY p.name, s.name) - 1 AS rn,
       count(*) OVER () AS total
FROM product_sizes s
JOIN products p ON p.id = s.product_id
WHERE s.status = 'Active' AND p.status = 'Active';

CREATE TEMP TABLE load_actor ON COMMIT DROP AS
SELECT id FROM tenant_users ORDER BY created_at LIMIT 1;

CREATE TEMP TABLE load_orders ON COMMIT DROP AS
SELECT
  i,
  md5('loadseed-order-' || i)::uuid AS id,
  b.id AS branch_id,
  t.id AS table_id,
  (CURRENT_DATE - (i % 365)) AS business_date,
  CASE WHEN i % 20 < 17 THEN 'Accepted'
       WHEN i % 20 = 17 THEN 'Rejected'
       ELSE 'Expired' END AS status,
  (CURRENT_DATE - (i % 365))::timestamptz
    + make_interval(hours => 8 + (i % 14), mins => i % 60) AS submitted_at
FROM generate_series(1, :orders) AS i
JOIN load_branches b ON b.rn = i % b.total
JOIN load_tables t ON t.branch_id = b.id AND t.rn = i % t.total;

INSERT INTO orders (
  id, branch_id, table_id, order_number, business_date, service_type, status,
  source, guest_display_name, guest_device_id, public_reference,
  idempotency_key, total_amount, submitted_at, response_deadline,
  responded_by_user_id, responded_at, created_at, updated_at)
SELECT
  o.id, o.branch_id, o.table_id,
  row_number() OVER (PARTITION BY o.branch_id, o.business_date ORDER BY o.i)
    + 1000,
  o.business_date, 'DineIn', o.status, 'Guest',
  'Load Guest ' || (o.i % 500), 'loadseed-device-' || lpad((o.i % 5000)::text, 4, '0'),
  'loadseed-o-' || lpad(o.i::text, 11, '0'), 'loadseed-o-' || o.i, 0,
  o.submitted_at, o.submitted_at + interval '5 minutes',
  (SELECT id FROM load_actor),
  o.submitted_at + interval '1 minute', o.submitted_at, o.submitted_at
FROM load_orders o;

INSERT INTO order_items (
  id, order_id, line_number, product_id, product_size_id, station_id,
  product_name, size_name, unit_price, quantity, line_total,
  created_at, updated_at)
SELECT
  md5('loadseed-item-' || o.i || '-' || line)::uuid,
  o.id, line, s.product_id, s.size_id, s.station_id,
  s.product_name, s.size_name, s.price, 1 + ((o.i + line) % 2),
  s.price * (1 + ((o.i + line) % 2)), o.submitted_at, o.submitted_at
FROM load_orders o
CROSS JOIN generate_series(1, 3) AS line
JOIN load_sizes s ON s.rn = (o.i * 7 + line * 13) % s.total
WHERE line <= 1 + (o.i % 3);

UPDATE orders o
SET total_amount = totals.amount
FROM (SELECT order_id, sum(line_total) AS amount
      FROM order_items GROUP BY order_id) totals
WHERE totals.order_id = o.id AND o.public_reference LIKE 'loadseed%';

CREATE TEMP TABLE load_bills ON COMMIT DROP AS
SELECT
  o.i, o.id AS order_id, o.branch_id, o.table_id, o.submitted_at,
  md5('loadseed-bill-' || o.i)::uuid AS id
FROM load_orders o
WHERE o.status = 'Accepted';

INSERT INTO bills (
  id, branch_id, table_id, status, public_reference, opened_at, closed_at,
  closed_by_user_id, close_reason, created_at, updated_at)
SELECT
  id, branch_id, NULL, 'Closed', 'loadseed-b-' || lpad(i::text, 11, '0'),
  submitted_at, submitted_at + interval '45 minutes',
  (SELECT id FROM load_actor), 'Load seed', submitted_at, submitted_at + interval '45 minutes'
FROM load_bills;

UPDATE orders o SET bill_id = b.id
FROM load_bills b WHERE b.order_id = o.id;

INSERT INTO payments (
  id, bill_id, order_id, method, status, amount, confirmed_by_user_id,
  confirmed_at, idempotency_key, created_at, updated_at,
  media_reference, claimed_amount)
SELECT
  md5('loadseed-pay-' || b.i)::uuid, b.id, b.order_id,
  CASE WHEN b.i % 3 = 0 THEN 'Online' ELSE 'Cash' END, 'Confirmed',
  o.total_amount, (SELECT id FROM load_actor),
  b.submitted_at + interval '45 minutes',
  'loadseed-p-' || b.i,
  b.submitted_at + interval '45 minutes',
  b.submitted_at + interval '45 minutes',
  CASE WHEN b.i % 3 = 0 THEN 'loadseed-proof' END,
  CASE WHEN b.i % 3 = 0 THEN o.total_amount END
FROM load_bills b
JOIN orders o ON o.id = b.order_id;

INSERT INTO receipts (
  id, bill_id, branch_id, receipt_number, issued_at, total_amount,
  paid_amount, remaining_amount, created_at)
SELECT
  md5('loadseed-rcpt-' || b.i)::uuid, b.id, b.branch_id,
  'R-' || to_char(b.submitted_at, 'YYYYMMDD') || '-' || (100000 + b.i), b.submitted_at + interval '45 minutes',
  o.total_amount, o.total_amount, 0,
  b.submitted_at + interval '45 minutes'
FROM load_bills b
JOIN orders o ON o.id = b.order_id;

INSERT INTO receipt_lines (
  id, receipt_id, order_number, guest_display_name, product_name, size_name,
  quantity, unit_price, line_total, created_at)
SELECT
  md5('loadseed-rl-' || oi.id)::uuid,
  md5('loadseed-rcpt-' || b.i)::uuid,
  o.order_number, o.guest_display_name, oi.product_name, oi.size_name,
  oi.quantity, oi.unit_price, oi.line_total, o.submitted_at
FROM load_bills b
JOIN orders o ON o.id = b.order_id
JOIN order_items oi ON oi.order_id = o.id;

INSERT INTO receipt_payments (
  id, receipt_id, method, amount, confirmed_at, created_at)
SELECT
  md5('loadseed-rp-' || b.i)::uuid,
  md5('loadseed-rcpt-' || b.i)::uuid,
  CASE WHEN b.i % 3 = 0 THEN 'Online' ELSE 'Cash' END,
  o.total_amount, b.submitted_at + interval '45 minutes',
  b.submitted_at + interval '45 minutes'
FROM load_bills b
JOIN orders o ON o.id = b.order_id;

INSERT INTO bills (
  id, branch_id, table_id, status, public_reference, opened_at,
  created_at, updated_at)
SELECT
  md5('loadseed-open-' || lpad(i::text, 8, '0'))::uuid, b.id, NULL, 'Open',
  'loadseed-open-' || lpad(i::text, 8, '0'), now(), now(), now()
FROM generate_series(1, :open_bills) AS i
JOIN load_branches b ON b.rn = i % b.total;

-- Keep order numbering consistent with the seeded history, otherwise the
-- next live order collides with a seeded order_number for today.
INSERT INTO order_number_counters (branch_id, business_date, last_number, updated_at)
SELECT branch_id, business_date, max(order_number), now()
FROM orders
GROUP BY branch_id, business_date
ON CONFLICT (branch_id, business_date)
DO UPDATE SET last_number = GREATEST(
    order_number_counters.last_number, EXCLUDED.last_number),
  updated_at = now();

COMMIT;

ANALYZE orders;
ANALYZE order_items;
ANALYZE bills;
ANALYZE payments;
ANALYZE receipts;

SELECT 'orders' AS entity, count(*) FROM orders
  WHERE public_reference LIKE 'loadseed%'
UNION ALL SELECT 'order_items', count(*) FROM order_items oi
  JOIN orders o ON o.id = oi.order_id
  WHERE o.public_reference LIKE 'loadseed%'
UNION ALL SELECT 'closed_bills', count(*) FROM bills
  WHERE public_reference LIKE 'loadseed-b%'
UNION ALL SELECT 'open_bills', count(*) FROM bills
  WHERE public_reference LIKE 'loadseed-open%'
UNION ALL SELECT 'payments', count(*) FROM payments
  WHERE idempotency_key LIKE 'loadseed-%'
UNION ALL SELECT 'receipts', count(*) FROM receipts r
  JOIN bills b ON b.id = r.bill_id
  WHERE b.public_reference LIKE 'loadseed%';
