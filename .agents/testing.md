# Testing

Tests live in [SkinHolderAPI.Tests/](../SkinHolderAPI.Tests/), grouped by feature
(such as `Auth/`, `Stats/`, `Utils/`). They use xUnit v3 on
Microsoft.Testing.Platform; [global.json](../global.json) selects the runner.

- Run them with `dotnet test --solution SkinHolderAPI.sln` from the repository
  root. The `--solution` form is required; see
  [build-and-validation.md](build-and-validation.md).
- Unit tests must not need external services.
- Integration tests use a real PostgreSQL 18 and are gated by the environment
  variable `SKINHOLDER_TEST_POSTGRES`: an Npgsql connection string to a loopback
  server (`Host` is `127.0.0.1`, `::1` or `localhost`) without `Database`, such
  as `Host=127.0.0.1;Port=5433;Username=postgres`. Any other host or a database
  name throws. Without it they are skipped, so a green local run without it
  does not prove them. CI provides it with a `postgres:18` service; the exact
  value is in [ci.yml](../.github/workflows/ci.yml).
- Each test host creates databases with unique names and drops them; follow
  [AuthTestHost.cs](../SkinHolderAPI.Tests/Auth/AuthTestHost.cs), which seeds
  users with the current PBKDF2 `PasswordHasher` (`AddUserAsync`) and provides
  `LoginAsync` and `UserIdAsync` for authenticated integration tests. The host
  connects to the `postgres` database, creates its databases from `template0`,
  loads the schema from the scripts in
  [Utils/postgres/](../SkinHolderAPI/Utils/postgres/), so keep them in sync
  ([database.md](database.md)), and drops the databases `WITH (FORCE)`.
- Run them locally against a temporary cluster outside the repository:
  `initdb -U postgres --auth=trust --encoding=UTF8` in a temporary directory,
  `pg_ctl` listening only on `127.0.0.1` on a free port such as 5433, and
  `pg_ctl stop -m fast` plus deleting the directory when done. Commands are in
  [commands.md](../SkinHolderAPI/commands.md). Never touch the installed
  PostgreSQL service (`postgresql-x64-18` on Windows) or its port 5432.
- Under Git Bash on Windows, `pg_ctl start` stays attached to the output: start
  it in the background or with PowerShell `Start-Process` and check it with
  `pg_isready`. `psql` launched from Git Bash corrupts non-ASCII `-c`
  arguments; put such SQL in a UTF-8 file, run it with `-f` and set
  `PGCLIENTENCODING=UTF8`.
- Never point `SKINHOLDER_TEST_POSTGRES` at a shared or production server.
- A behavior change needs a test that fails without it. Do not disable or skip
  tests to pass.
- No comments in tests ([general.md](general.md)).
