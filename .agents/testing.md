# Testing

Tests live in [SkinHolderAPI.Tests/](../SkinHolderAPI.Tests/), grouped by feature
(such as `Auth/`, `Stats/`, `Utils/`). They use xUnit v3 on
Microsoft.Testing.Platform; [global.json](../global.json) selects the runner.

- Run them with `dotnet test --solution SkinHolderAPI.sln` from the repository
  root. The `--solution` form is required; see
  [build-and-validation.md](build-and-validation.md).
- Unit tests must not need external services.
- Integration tests use a real MySQL and are gated by the environment variable
  `SKINHOLDER_TEST_MYSQL`: a connection string to a loopback MySQL without a
  database name. Without it they are skipped, so a green local run without it
  does not prove them. CI provides it with a MySQL service; the exact value is in
  [ci.yml](../.github/workflows/ci.yml).
- Each test host creates databases with unique names and drops them; follow
  [AuthTestHost.cs](../SkinHolderAPI.Tests/Auth/AuthTestHost.cs), which seeds
  users with the current PBKDF2 `PasswordHasher` (`AddUserAsync`) and provides
  `LoginAsync` and `UserIdAsync` for authenticated integration tests. The host
  loads the schema from `create_db_mysql.sql`, so keep it in sync
  ([database.md](database.md)).
- On Windows without administrator rights to start a MySQL service, you can run
  a temporary user-owned `mysqld` instance listening on `127.0.0.1:3307` with
  its own data directory outside the repository and point `SKINHOLDER_TEST_MYSQL`
  at it.
- Never point `SKINHOLDER_TEST_MYSQL` at a shared or production server.
- A behavior change needs a test that fails without it. Do not disable or skip
  tests to pass.
- No comments in tests ([general.md](general.md)).
