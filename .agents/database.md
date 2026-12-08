# Database

The schema is DB-first on PostgreSQL 18. EF Core does not create or migrate it.
There are two databases with one `DbContext` each, in
[DataService/Contexts/](../SkinHolderAPI/DataService/Contexts/): business
(`skinholderdb`, `SkinHolderDbContext`, models in `Models/`) and log
(`skinholderlog`, `SkinHolderLogDbContext`, models in `Models/Logs/`).

- [skinholderdb.sql](../SkinHolderAPI/Utils/postgres/skinholderdb.sql) and
  [skinholderlog.sql](../SkinHolderAPI/Utils/postgres/skinholderlog.sql) are the
  full v2 baseline schema used for new databases and by the integration tests.
  They are schema-only and idempotent, with no `CREATE DATABASE`, transaction
  control or psql meta-commands.
- [Migrations/](../SkinHolderAPI/Utils/Migrations/) was reset for v2 (kept empty
  via `.gitkeep`). Future schema changes start numbering from this baseline.
- `skinholderlog` contains `logtype`, `logplace` and `logger` (`logger.userid`
  is `INTEGER NULL` with no foreign key; there is no `users` table). Log
  retention runs in `LogCleanupService`, not in a stored procedure.
- `items` is populated with the `import-catalog` CLI mode, not a
  static SQL insert file, and `users` with the `create-user` and
  `set-password` modes. The deployment guide is kept outside the repository.

## Changing the schema

1. Add a versioned script `SkinHolderAPI/Utils/Migrations/NNN_<snake_name>.sql`
   with the next number in [Migrations/](../SkinHolderAPI/Utils/Migrations/).
   It must be runnable once against an existing v2 database.
2. Apply the same change to the baseline scripts in
   [Utils/postgres/](../SkinHolderAPI/Utils/postgres/), keeping them idempotent.
3. Update the models and the `DbContext` by hand. Match the existing style:
   lowercase table and column names and scaffold-style PascalCase properties, as
   in the current models. Do not run `Scaffold-DbContext` with `-Force`; it
   would overwrite manual `CHECK` constraints, column types and collation
   configuration.
4. Add or adjust tests ([testing.md](testing.md)).

## Rules

- Never run a script, query or scaffold against the production database. Test
  against a local PostgreSQL ([testing.md](testing.md)).
- Access data only through EF Core; raw SQL is limited to the exceptions listed
  in [ADR 0005](decisions/0005-entity-framework-only.md).
- Never edit a migration script that has already been applied; add a new one.
- `items.markethashname` stores unencoded Steam names with the `C` collation
  (case-sensitive, byte order). `users.username` and `loginlockouts.username`
  use `ci_ai`, a nondeterministic ICU collation that ignores case and accents.
  In `SkinHolderDbContext`, declare `ci_ai` with `modelBuilder.HasCollation(...)`
  and set column collations with `UseCollation(...)`; see
  [ADR 0004](decisions/0004-postgresql.md).
- Madrid wall time and local log time (`registros.fechahora`, `users.createdat`,
  `logger.logdatetime`) are `timestamp(0) without time zone`; UTC values from
  `TimeProvider` (`sessions`, `loginlockouts`) are
  `timestamp(0) with time zone`. Set both with an explicit `HasColumnType`,
  because Npgsql maps `DateTime` to `timestamptz` by default, and do not enable
  Npgsql's legacy timestamp behavior. Npgsql rejects a `Utc` `DateTime` for a
  column without time zone and a non-`Utc` one for a column with time zone.
- Missing prices, totals and average purchase costs are `NULL`; never use `0` as
  a sentinel for missing data.
- Keep timestamps consistent with
  [ADR 0001](decisions/0001-registros-time-in-europe-madrid.md) and v2 schema
  decisions with [ADR 0003](decisions/0003-fresh-schema-v2.md) and
  [ADR 0004](decisions/0004-postgresql.md).
- Local commands: [commands.md](../SkinHolderAPI/commands.md). Its scaffold
  commands are reference-only; they are not the normal way to change models.
