# 0005. Data access through Entity Framework Core only

## Status

Accepted, 2026-12-07 (decided by the owner).

## Context

Raw SQL in the data services (session rotation and logout, login lockout) had
to be rewritten by hand for PostgreSQL ([0004](0004-postgresql.md)), is not
checked against the model and duplicates what EF Core already expresses with
LINQ and `ExecuteUpdateAsync`.

## Decision

- Application code in [SkinHolderAPI/](../../SkinHolderAPI/) accesses data only
  through EF Core: LINQ, `ExecuteUpdateAsync` and `ExecuteDeleteAsync`.
- `FromSql`, `FromSqlRaw`, `ExecuteSql*` and `SqlQuery*` are forbidden, except
  for the cases listed here:
  - `UserDataService` reads the user with `FromSql` and `FOR UPDATE` inside a
    `READ COMMITTED` transaction, because EF Core has no pessimistic locking
    API. Rejected alternatives: an `xmin` concurrency token (needs an
    artificial write to `users` on every login and makes simultaneous logins
    conflict), a `Serializable` transaction (aborts with 40001, needs a retry
    strategy around the transactions and changes waiting into failing) and an
    interceptor that appends `FOR UPDATE` (hidden raw SQL).
- A new exception requires updating this record.
- Out of scope: the schema scripts in `Utils/postgres/` and `Utils/Migrations/`,
  and data setup and checks in tests.

## Consequences

- Queries follow the model and its renames, and the engine-specific SQL stays
  in the schema scripts.
- Some operations take more round trips than a single hand-written statement;
  see the login lockout in [0004](0004-postgresql.md).
- Reviews reject new raw SQL in the application unless this record lists it.
