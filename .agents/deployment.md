# Deployment

Never run any command in this document against a production or shared server unless the user explicitly asks for it.

## Coordinated v2 rollout

- Deploy the v2 API at the same time as the v2 clients (Desktop, Android and Web). Older clients are incompatible with the v2 contract and stop working once the v2 API is live.
- v2 starts on fresh PostgreSQL 18 databases without data migration; see [ADR 0003](decisions/0003-fresh-schema-v2.md) and [ADR 0004](decisions/0004-postgresql.md).
- If updating an existing server, remove the obsolete `CSFloatKey` key from the server's `appsettings.Production.json` (that file is gitignored and does not exist in the repository).
- No `EXECUTE` privilege or cron job is needed for log cleanup; `LogCleanupService` handles log retention in-process.
- v2 no longer uses the v1 database server. Retire it once v2 is deployed and verified; ask the user before removing it or its data.

## Creating the databases

These steps assume the Linux VPS described below (systemd, `/opt/skinholderapi/current`, `/etc/skinholderapi/api.env`). Script paths are relative to the repository root.

### Installing PostgreSQL 18

Check the distribution first (`cat /etc/os-release`) and confirm that it is a Debian or Ubuntu release supported by the official PostgreSQL Apt repository ([Debian](https://www.postgresql.org/download/linux/debian/), [Ubuntu](https://www.postgresql.org/download/linux/ubuntu/)); otherwise stop and ask the user. Configure the repository and install the server:

```bash
sudo apt install -y postgresql-common
sudo /usr/share/postgresql-common/pgdg/apt.postgresql.org.sh
sudo apt update
sudo apt install postgresql-18
```

### Roles and databases

- `skinholder_owner` cannot log in. It owns both databases, and therefore their `public` schema, and the schema scripts run as this role.
- `skinholder_api` is the API login, without superuser, database or role creation rights.

If either role or database already exists, stop and ask the user. Open an interactive session as the `postgres` superuser:

```bash
sudo -u postgres psql -v ON_ERROR_STOP=1
```

```sql
CREATE ROLE skinholder_owner NOLOGIN;
CREATE ROLE skinholder_api LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE;
CREATE DATABASE skinholderdb OWNER skinholder_owner ENCODING 'UTF8' TEMPLATE template0;
CREATE DATABASE skinholderlog OWNER skinholder_owner ENCODING 'UTF8' TEMPLATE template0;
\password skinholder_api
```

`\password` prompts for the password. Never put it on the command line or in a new file; it goes only in the API configuration ([Connection strings](#connection-strings)).

### Applying the schema

[skinholderdb.sql](../SkinHolderAPI/Utils/postgres/skinholderdb.sql) and [skinholderlog.sql](../SkinHolderAPI/Utils/postgres/skinholderlog.sql) create the complete v2 schema and the `logtype`/`logplace` seed rows. They are schema-only and idempotent: a repeated run changes nothing. Apply each one to its database as `skinholder_owner` (the `postgres` system user must be able to read the files):

```bash
sudo -u postgres psql -v ON_ERROR_STOP=1 --single-transaction -d skinholderdb -c 'SET ROLE skinholder_owner' -f SkinHolderAPI/Utils/postgres/skinholderdb.sql
sudo -u postgres psql -v ON_ERROR_STOP=1 --single-transaction -d skinholderlog -c 'SET ROLE skinholder_owner' -f SkinHolderAPI/Utils/postgres/skinholderlog.sql
```

Do not apply any migration scripts on a newly created database; [Migrations/](../SkinHolderAPI/Utils/Migrations/) is empty at the v2 baseline.

### Permissions

Grant the API role access as `skinholder_owner` in each database. Run this in `sudo -u postgres psql -v ON_ERROR_STOP=1 -d skinholderdb`, then repeat it in `skinholderlog` with that database name:

```sql
SET ROLE skinholder_owner;
REVOKE ALL ON DATABASE skinholderdb FROM PUBLIC;
GRANT CONNECT ON DATABASE skinholderdb TO skinholder_api;
GRANT USAGE ON SCHEMA public TO skinholder_api;
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO skinholder_api;
```

The keys are `IDENTITY` columns, so no sequence privileges are needed. `skinholder_api` cannot truncate tables or create objects. `ALL TABLES` covers only existing tables: run the last `GRANT` again after a migration that adds a table.

Then, as `postgres` in `sudo -u postgres psql -v ON_ERROR_STOP=1`, remove the default `PUBLIC` access to the maintenance databases so that the API role can only connect to its two databases:

```sql
REVOKE CONNECT, TEMPORARY ON DATABASE postgres FROM PUBLIC;
REVOKE CONNECT ON DATABASE template1 FROM PUBLIC;
```

### Connection strings

The API reads `ConnectionStrings:DefaultConnection` (`skinholderdb`) and `ConnectionStrings:LogConnection` (`skinholderlog`) in Npgsql format. Set them with an editor in the existing `/etc/skinholderapi/api.env` (or under `ConnectionStrings` in the existing `appsettings.Production.json`), never through shell arguments:

```text
ConnectionStrings__DefaultConnection=Host=127.0.0.1;Port=5432;Database=skinholderdb;Username=skinholder_api;Password=<password>
ConnectionStrings__LogConnection=Host=127.0.0.1;Port=5432;Database=skinholderlog;Username=skinholder_api;Password=<password>
```

With a database host other than loopback, append `;SSL Mode=VerifyFull;Root Certificate=<path-to-server-ca.pem>` to validate the server certificate against its CA and verify that it matches the hostname.

### Backups

Back up both databases in custom format and restore them with `pg_restore`. The dumps do not include roles; recreate them as above.

```bash
sudo -u postgres pg_dump -Fc -d skinholderdb -f /var/lib/postgresql/skinholderdb.dump
sudo -u postgres pg_dump -Fc -d skinholderlog -f /var/lib/postgresql/skinholderlog.dump
```

## Populating the item catalog

`items` in `skinholderdb` starts empty and is populated with the API's built-in CLI mode:

```bash
dotnet SkinHolderAPI.dll import-catalog [<path-or-url>]
```

In local development from the repository root, run `dotnet run --project SkinHolderAPI -- import-catalog [<path-or-url>]`. This mode reads `ConnectionStrings:DefaultConnection` from the normal API configuration and exits without starting the web server.

### Running safely with the server's configuration

Never write the connection string to a new file or pass it as a shell argument that ends up in shell history or `ps`. Reuse the service's existing configuration instead:

1. **With the systemd service environment** (preferred on the VPS when secrets live in the unit's `EnvironmentFile`, for example `/etc/skinholderapi/api.env`, and the release lives in `/opt/skinholderapi/current`):

```bash
sudo systemd-run --wait --pipe --collect \
    -p User=skinholderapi \
    -p WorkingDirectory=/opt/skinholderapi/current \
    -p EnvironmentFile=/etc/skinholderapi/api.env \
    /usr/bin/dotnet /opt/skinholderapi/current/SkinHolderAPI.dll import-catalog
```

   If the server instead keeps `ConnectionStrings:DefaultConnection` in an existing `appsettings.Production.json` inside the published directory, run `dotnet SkinHolderAPI.dll import-catalog` directly from that directory as the service user (`ASPNETCORE_ENVIRONMENT=Production`).

2. **Interactive fallback without files or shell history** (reads the connection string silently and passes it only to that process):

```bash
read -rs -p "ConnectionStrings__DefaultConnection: " CONN && echo
ConnectionStrings__DefaultConnection="$CONN" dotnet SkinHolderAPI.dll import-catalog
unset CONN
```

### Sources and commit pinning

- **Default primary source** (used when `<path-or-url>` is omitted):
  `https://raw.githubusercontent.com/ModestSerhat/cs2-marketplace-ids/main/cs2_marketplaceids.json`
- **Pinning a specific commit:** pass the same URL with `main` replaced by the commit SHA:
  `https://raw.githubusercontent.com/ModestSerhat/cs2-marketplace-ids/<commit-sha>/cs2_marketplaceids.json`
  A local JSON file path is also accepted.
- **Complementary source:** the importer always queries `https://csfloat.com/api/v1/listings/price-list` (`market_hash_name`) to add missing items not yet present in the primary repository (such as recent Souvenir items). Outbound HTTPS access to GitHub and CSFloat is required when running online.
- **Limits:** remote sources must use HTTPS (plain HTTP is accepted only for loopback) and any other URL scheme, such as `file://` or `ftp://`, is rejected; a plain local path is still accepted. Redirects are not followed and each request times out after 60 seconds. The primary document may be at most 32 MiB and the CSFloat list at most 16 MiB, measured after decompression; a larger primary document aborts the import and a larger CSFloat list is treated as a CSFloat failure.

### Idempotency and repeat runs

The importer is safe to re-run whenever new CS2 items are released:

- It inserts only missing names in batched parameterized writes inside a transaction.
- It never deletes or updates existing rows (historical `itemprecio` rows reference `items.itemid`).
- It preserves case (`C` collation) and uses `doublespace_name` when present on an entry.
- If the primary JSON is invalid or lacks an `items` object, it aborts without writing anything.

### Interpreting the output

On success the command prints this summary to standard output (first run on 2026-12-07 shown):

```text
Importación de catálogo completada.
  Leídos (fuente principal): 43274
  Leídos (CSFloat): 28569 (nuevos aportados: 268)
  Nombres válidos únicos: 43542
  Descartados: 1
    - Caracteres de control: 1
  Insertados: 43542
  Ya existentes: 0
```

- **Leídos (fuente principal):** entries in the primary `items` object.
- **Leídos (CSFloat):** entries in the CSFloat list; `nuevos aportados` counts valid names that the primary source does not have.
- **Nombres válidos únicos:** distinct names (case-sensitive) after trimming and validation.
- **Descartados:** rejected entries, with one line per reason: `Vacíos`, `Más de 300 caracteres`, `Caracteres de control` or `Valores no texto`.
- **Insertados:** new rows added to `items` in this run (`0` when the catalog is already up to date).
- **Ya existentes:** valid names already present in `items` and skipped. A second run right after the first prints `Insertados: 0` and `Ya existentes` equal to `Nombres válidos únicos`.
- **CSFloat failure:** the summary is preceded by a line starting with `Aviso: no se pudo cargar la fuente complementaria de CSFloat`, the CSFloat counts are `0` and the import continues with the primary source.

Exit code `0` means the write succeeded (including when `0` new rows were inserted). Exit code `1` means the primary source was rejected or unreachable, the database write failed, `ConnectionStrings:DefaultConnection` is missing or more than one argument was given; the reason is printed to standard error (`Error al importar el catálogo: ...`, `Error: ConnectionStrings:DefaultConnection no está configurada.` or the usage line) and nothing is written.

## Creating the first user

There is no HTTP endpoint to register or manage users ([ADR 0006](decisions/0006-server-cli-user-accounts.md)). Accounts are created with another built-in CLI mode that, like `import-catalog`, reads `ConnectionStrings:DefaultConnection` and exits without starting the web server:

```bash
dotnet SkinHolderAPI.dll create-user <username>
```

The password is never accepted as an argument or environment variable. It is read from standard input, so run the mode with the service configuration through `systemd-run` (the alternatives in [Running safely with the server's configuration](#running-safely-with-the-servers-configuration) also apply) in one of these ways:

1. **Piped standard input:** read the password silently into a shell variable that is not exported, pipe it with the `printf` builtin (it never appears in `ps` or the shell history) and remove the variable. Only the first line is read, without confirmation, and a leading UTF-8 BOM is ignored.

```bash
IFS= read -rs -p "Password: " PASSWORD && echo
printf '%s\n' "$PASSWORD" | sudo systemd-run --wait --pipe --collect \
    -p User=skinholderapi \
    -p WorkingDirectory=/opt/skinholderapi/current \
    -p EnvironmentFile=/etc/skinholderapi/api.env \
    /usr/bin/dotnet /opt/skinholderapi/current/SkinHolderAPI.dll create-user <username>
unset PASSWORD
```

2. **Interactive terminal:** with `--pty` instead of `--pipe`, the command prompts twice without echo (`Contraseña: ` and `Repite la contraseña: `) and fails if both entries differ.

```bash
sudo systemd-run --wait --pty --collect \
    -p User=skinholderapi \
    -p WorkingDirectory=/opt/skinholderapi/current \
    -p EnvironmentFile=/etc/skinholderapi/api.env \
    /usr/bin/dotnet /opt/skinholderapi/current/SkinHolderAPI.dll create-user <username>
```

Rules:

- The username is trimmed and must then have 1 to 30 characters without control characters. Names are unique ignoring case and accents (`ci_ai` collation).
- The password must have 15 to 128 UTF-16 code units and is hashed like the passwords changed through the API ([auth contract](../SkinHolderAPI/docs/auth.md#contraseñas)).
- The account is created active and not banned.

Exit code `0` means the account was written and prints `Usuario <username> creado con id <id>.` to standard output. Exit code `1` means nothing was written and the reason is printed to standard error: the usage line when the number of arguments is not exactly one (checked before the configuration), the missing connection string, an invalid username or password, no password received, mismatched entries, `Error: ya existe un usuario con ese nombre.` or `Error al crear el usuario: ...`.

## Resetting a password

Run either variant of [Creating the first user](#creating-the-first-user) with `set-password <username>` instead of `create-user <username>`. The same username and password rules apply; the user is looked up ignoring case and accents, and the new password may equal the current one. In one transaction the command:

- replaces the password hash;
- revokes all of the user's unrevoked sessions, including expired ones, with reason `password_reset`, so their refresh tokens fail immediately, while an access token can stay valid for up to 30 seconds because the running API caches session checks;
- deletes the user's login lockout row.

It does not reactivate inactive or banned accounts. Exit code `0` prints `Contraseña de <username> restablecida y sesiones revocadas.`; exit code `1` means nothing was written, with the same reasons as `create-user` except that a missing user prints `Error: no existe ningún usuario con ese nombre.` and other failures `Error al restablecer la contraseña: ...`.

## Verifying the catalog

Check the total row count and verify case sensitivity (`C` collation) and double-space preservation (`doublespace_name`). The source key `Sticker | niko | Paris 2023` carries `doublespace_name` `Sticker | niko  | Paris 2023` (two spaces before the second `|`), so that is the stored name. Run the queries in `sudo -u postgres psql -d skinholderdb`:

```sql
SELECT COUNT(*) FROM items;

SELECT itemid, markethashname
FROM items
WHERE markethashname IN (
    'Sticker | NiKo | Paris 2023',
    'Sticker | niko  | Paris 2023',
    'Sticker | Ninjas in Pyjamas  | Katowice 2015'
);
```

Expected: `COUNT(*)` of about 43,500 or more rows (43,542 on 2026-12-07), and all 3 rows returned by the second query: `Sticker | NiKo | Paris 2023` and `Sticker | niko  | Paris 2023` as distinct rows, plus `Sticker | Ninjas in Pyjamas  | Katowice 2015`. The last two keep the double space of their `doublespace_name`.
