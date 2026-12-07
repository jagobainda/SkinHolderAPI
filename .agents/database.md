# Database

The schema is DB-first on MySQL. EF Core does not create or migrate it. There are
two databases with one `DbContext` each, in
[DataService/Contexts/](../SkinHolderAPI/DataService/Contexts/): business
(`SkinHolderDbContext`, models in `Models/`) and log (`SkinHolderLogDbContext`,
models in `Models/Logs/`).

- [create_db_mysql.sql](../SkinHolderAPI/Utils/create_db_mysql.sql) is the full
  v2 baseline schema used for new databases and by the integration tests.
- [Migrations/](../SkinHolderAPI/Utils/Migrations/) was reset for v2 (kept empty
  via `.gitkeep`). Future schema changes start numbering from this baseline.
- `SkinHolderLog` contains `logtype`, `logplace` and `logger` (`logger.userid`
  is `INTEGER NULL` with no foreign key; there is no `users` table). Log
  retention runs in `LogCleanupService`, not in a stored procedure.
- `SkinHolderDB.items` is populated with the `import-catalog` CLI mode, not a
  static SQL insert file; see [deployment.md](deployment.md).

## Changing the schema

1. Add a versioned script `SkinHolderAPI/Utils/Migrations/NNN_<snake_name>.sql`
   with the next number in [Migrations/](../SkinHolderAPI/Utils/Migrations/).
   It must be runnable once against an existing v2 database.
2. Apply the same change to
   [create_db_mysql.sql](../SkinHolderAPI/Utils/create_db_mysql.sql).
3. Update the models and the `DbContext` by hand. Match the existing style:
   lowercase table and column names and scaffold-style PascalCase properties, as
   in the current models. Do not run `Scaffold-DbContext` with `-Force`; it
   would overwrite manual `CHECK` constraints and collation configuration.
4. Add or adjust tests ([testing.md](testing.md)).

## Rules

- Never run a script, query or scaffold against the production database. Test
  against a local MySQL.
- Never edit a migration script that has already been applied; add a new one.
- `items.markethashname` stores unencoded Steam names with `utf8mb4_bin`
  collation (case-sensitive). In `SkinHolderDbContext`, configure column
  collation with
  `MySql.EntityFrameworkCore.Extensions.MySQLPropertyBuilderExtensions.ForMySQLHasCollation(...)`
  (fully qualified to avoid ambiguity with `modelBuilder.UseCollation`), because
  Oracle's `MySql.EntityFrameworkCore` ignores EF Core's `UseCollation` on
  properties.
- Missing prices, totals and average purchase costs are `NULL`; never use `0` as
  a sentinel for missing data.
- Keep timestamps consistent with
  [ADR 0001](decisions/0001-registros-time-in-europe-madrid.md) and v2 schema
  decisions with [ADR 0003](decisions/0003-fresh-schema-v2.md).
- Local commands: [commands.md](../SkinHolderAPI/commands.md). Its scaffold
  commands are reference-only; they are not the normal way to change models.
