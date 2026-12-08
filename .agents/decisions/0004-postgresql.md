# 0004. PostgreSQL 18 as the database engine

## Status

Accepted, 2026-12-07 (decided by the owner). Supersedes the database engine and
collation parts of [0003](0003-fresh-schema-v2.md).

## Context

`MySql.EntityFrameworkCore` 11 only exists as an Oracle preview, and MySQL 8.0
is out of support. MariaDB was ruled out: Oracle's connector does not support
it and Pomelo stopped at EF Core 9. v2 starts on fresh databases without data,
so changing the engine costs little now.

## Decision

- Use PostgreSQL 18 with the stable `Npgsql.EntityFrameworkCore.PostgreSQL`
  11.0.0, without dual-engine support.
- Two databases, `skinholderdb` and `skinholderlog`, created from schema-only,
  idempotent scripts in [Utils/postgres/](../../SkinHolderAPI/Utils/postgres/).
- Date types, without Npgsql's legacy timestamp mode:
  - Madrid wall time (`registros.fechahora`, `users.createdat`) and local log
    time (`logger.logdatetime`) are `timestamp(0) without time zone`.
  - UTC values written from `TimeProvider` (`sessions`, `loginlockouts`) are
    `timestamp(0) with time zone`.
  - `users.createdat` defaults explicitly to
    `now() AT TIME ZONE 'Europe/Madrid'`, whatever the server time zone.
- `items.markethashname` uses `C` for bytewise ordering and comparison.
  `users.username` and `loginlockouts.username` use `ci_ai`, a
  nondeterministic ICU collation that preserves case- and accent-insensitive
  comparison. `ci_ai` differs from `utf8mb4_unicode_ci` in its
  treatment of supplementary characters and trailing spaces. The API trims
  usernames with `Trim()`. These differences are accepted because v2 starts
  on fresh databases.
- A login failure runs one atomic row `UPDATE` that computes the new counter,
  the reset, the cap and the escalation in the server and never extends an
  active lock. If there is no row, it inserts one; if that insert collides with
  a concurrent one, it retries the `UPDATE` once. The new counter is defined
  once and inlined in every assignment, because every reference in an `UPDATE`
  sees the old row.
- Duplicates are detected by `SqlState` 23505 and the constraint name.
- PostgreSQL rejects U+0000 in text, so text fields that reach the database
  reject it with a 400 validation error.
- Raw SQL is limited to what EF Core cannot express: the `FOR UPDATE` row lock
  in `UserDataService` (EF Core has no pessimistic locking API); see
  [0005](0005-entity-framework-only.md).

## Consequences

- The default isolation is `READ COMMITTED` instead of InnoDB's
  `REPEATABLE READ`, without impact: the transactions read once before writing
  or lock with `FOR UPDATE`.
- Deployment uses least-privilege roles: an owner without login applies the
  scripts and the API role only reads and writes data. The deployment guide is
  kept outside the repository.
- Integration tests need a loopback PostgreSQL; see
  [testing.md](../testing.md).
- A first login failure takes up to three round trips (`UPDATE`, existence
  check, `INSERT`) and a failure during an active lock takes two. EF logs the
  failed insert of a race at Error level before it is handled.
- [0001](0001-registros-time-in-europe-madrid.md) remains in force.
