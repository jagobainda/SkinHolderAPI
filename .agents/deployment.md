# Deployment

Never run any command in this document against a production or shared server unless the user explicitly asks for it.

## Coordinated v2 rollout

- Deploy the v2 API at the same time as the v2 clients (Desktop, Android and Web). Older clients are incompatible with the v2 contract and stop working once the v2 API is live.
- v2 starts on fresh databases without data migration; see [ADR 0003](decisions/0003-fresh-schema-v2.md).
- If updating an existing server, remove the obsolete `CSFloatKey` key from the server's `appsettings.Production.json` (that file is gitignored and does not exist in the repository).
- The API MySQL user (for example `skinholderapi@localhost`) needs `SELECT, INSERT, UPDATE, DELETE` on `SkinHolderDB.*` and `SkinHolderLog.*`. No `EXECUTE` privilege or cron job is needed for log cleanup; `LogCleanupService` handles log retention in-process.

## Creating the databases

[create_db_mysql.sql](../SkinHolderAPI/Utils/create_db_mysql.sql) creates both `SkinHolderLog` and `SkinHolderDB` with the complete v2 schema and the `logtype`/`logplace` seed rows.

Warning: the script starts with `DROP DATABASE IF EXISTS` for both databases. Confirm that neither database exists or holds data to preserve before running it; if either already exists, stop and ask the user.

Run it without putting any password on the command line or in a file:

- On Linux with root socket authentication (standard VPS setup):

```bash
sudo mysql < SkinHolderAPI/Utils/create_db_mysql.sql
```

- With an interactive MySQL password prompt:

```bash
mysql -u root -p < SkinHolderAPI/Utils/create_db_mysql.sql
```

Do not apply any migration scripts on a newly created database; [Migrations/](../SkinHolderAPI/Utils/Migrations/) is empty at the v2 baseline.

## Populating the item catalog

`SkinHolderDB.items` starts empty and is populated with the API's built-in CLI mode:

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
- It preserves case (`utf8mb4_bin`) and uses `doublespace_name` when present on an entry.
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

## Verifying the catalog

Check the total row count and verify case sensitivity (`utf8mb4_bin`) and double-space preservation (`doublespace_name`). The source key `Sticker | niko | Paris 2023` carries `doublespace_name` `Sticker | niko  | Paris 2023` (two spaces before the second `|`), so that is the stored name:

```sql
USE SkinHolderDB;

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
