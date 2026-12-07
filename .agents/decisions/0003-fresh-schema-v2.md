# 0003. Fresh v2 schema, Buff market and catalog importer

## Status

Accepted, 2026-12-07 (decided by the owner). Supersedes
[0002](0002-gamerpay-historical-market.md). Database engine and collation
superseded by [0004](0004-postgresql.md), 2026-12-07.
The baseline script `create_db_mysql.sql` was retired with [0004](0004-postgresql.md).

## Context

The v1 schema had accumulated structural issues: a closed market (GamerPay) with
zero values acting as missing data, `itemprecio` rows linked to mutable
`useritems` instead of `items` (blocking position deletion and making historical
valuation approximate), non-atomic record creation, URL-encoded item names
causing double encoding, a broken static SQL catalog file, an unpopulated
`SkinHolderLog.users` table with a foreign key from `logger`, legacy SHA-512
password migration code, and a server-side CSFloat price proxy that clients no
longer need.

## Decision

Start v2 on a fresh MySQL database without migrating existing data:

- **Schema baseline and migrations:** Rewrite
  [create_db_mysql.sql](../../SkinHolderAPI/Utils/create_db_mysql.sql) as the v2
  baseline and remove pre-v2 migration scripts from
  [Migrations/](../../SkinHolderAPI/Utils/Migrations/) (kept empty via
  `.gitkeep` for future v2+ migrations).
- **Markets and nulls:** Remove GamerPay completely (including as a historical
  market in `/stats`) and add Buff (`steam`, `csfloat`, `buff`). Keep one
  nullable column per market on `registros` and `itemprecio`; a normalized
  market table was rejected by the owner. Missing prices, totals and average
  costs are `NULL`; `0` is no longer a sentinel for missing data.
- **Historical snapshots and atomic records:** Point `itemprecio` to `itemid`
  instead of `useritemid` and copy `cantidad` and `preciomediocompra` at record
  creation time so positions can be deleted without losing history and
  historical statistics stay exact. Create each record and all its prices
  atomically in a single `POST /Registros` transaction, with server-computed
  totals `Σ round(price × quantity, 2)` (`MidpointRounding.AwayFromZero`) across
  items with a price in each market (`NULL` when none has a price).
- **Catalog storage and importer:** Store unencoded Steam names in
  `items.markethashname` with `utf8mb4_bin` collation because Steam has distinct
  items that differ only by case (for example `NiKo` vs `niko`). In
  `SkinHolderDbContext`, apply the collation with
  `MySQLPropertyBuilderExtensions.ForMySQLHasCollation` because Oracle's
  `MySql.EntityFrameworkCore` ignores EF Core's `UseCollation` on properties.
  Replace the static SQL insert script with an idempotent CLI mode
  (`import-catalog`) that reads `cs2-marketplace-ids` (preferring
  `doublespace_name` when present) plus CSFloat's public price list for missing
  items.
- **Log database:** Remove `SkinHolderLog.users` and its foreign key so
  `logger.userid` is `INTEGER NULL`. Remove the `deletelogsantiguos` stored
  procedure because `LogCleanupService` already handles retention.
- **Legacy removal:** Remove legacy SHA-512 password verification and startup
  migration, the server-side CSFloat price proxy and its key setting, and the
  standalone item-price endpoint.
- **Timestamps:** Keep `registros.fechahora` in Europe/Madrid wall time; moving
  to UTC was rejected by the owner, so
  [0001](0001-registros-time-in-europe-madrid.md) remains in force.

## Consequences

- v2 API and v2 clients must be deployed together on fresh databases; v1 clients
  are incompatible.
- Future schema changes add new numbered scripts under
  [Migrations/](../../SkinHolderAPI/Utils/Migrations/) starting from the v2
  baseline.
- `items` must be populated with `import-catalog` after creating the databases;
  see [deployment.md](../deployment.md).
- No zero-to-null price coercion remains anywhere in the API or `/stats`.
