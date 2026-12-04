# Database

The schema is DB-first on MySQL. EF Core does not create or migrate it. There are
two databases with one `DbContext` each, in
[DataService/Contexts/](../SkinHolderAPI/DataService/Contexts/): business
(`SkinHolderDbContext`, models in `Models/`) and log (`SkinHolderLogDbContext`,
models in `Models/Logs/`).

## Changing the schema

1. Add a versioned script `SkinHolderAPI/Utils/Migrations/NNN_<snake_name>.sql`
   with the next number, see [Migrations/](../SkinHolderAPI/Utils/Migrations/).
   It must be runnable once against an existing database.
2. Apply the same change to
   [create_db_mysql.sql](../SkinHolderAPI/Utils/create_db_mysql.sql), the full
   schema used for new databases and by the integration tests.
3. Update the models and the `DbContext` by hand. Match the existing style:
   lowercase table, column and property names, as in the current models.
   Do not run `Scaffold-DbContext` with `-Force`; it would overwrite them.
4. Add or adjust tests ([testing.md](testing.md)).

## Rules

- Never run a script, query or scaffold against the production database. Test
  against a local MySQL.
- Never edit a script that has already been applied; add a new one.
- Keep timestamps consistent with
  [ADR 0001](decisions/0001-registros-time-in-europe-madrid.md).
- Local scaffolding and MySQL commands: [commands.md](../SkinHolderAPI/commands.md).
  Its scaffold command regenerates the models; it is not the normal way to
  change them.
