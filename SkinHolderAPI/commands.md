# Scaffolding (reference only)

Models and `DbContext` are maintained by hand; see [database.md](../.agents/database.md). Do not add `-Force`, as it overwrites manual `UseCollation`/`HasCollation`, column type and `CHECK` constraint configuration. Run it against databases created from the scripts in [Utils/postgres/](Utils/postgres/), for example in the temporary cluster below.

```PowerShell
Scaffold-DbContext "Host=127.0.0.1;Port=5433;Database=skinholderdb;Username=postgres" Npgsql.EntityFrameworkCore.PostgreSQL -OutputDir Models -Context SkinHolderDbContext -ContextDir DataService/Contexts -Namespace SkinHolderAPI.Models -ContextNamespace SkinHolderAPI.DataService.Contexts -NoOnConfiguring
```

# Scaffolding log (reference only)
```PowerShell
Scaffold-DbContext "Host=127.0.0.1;Port=5433;Database=skinholderlog;Username=postgres" Npgsql.EntityFrameworkCore.PostgreSQL -OutputDir Models/Logs -Context SkinHolderLogDbContext -ContextDir DataService/Contexts -Namespace SkinHolderAPI.Models.Logs -ContextNamespace SkinHolderAPI.DataService.Contexts -NoOnConfiguring
```

# Temporary PostgreSQL cluster for integration tests

Run from the repository root in PowerShell. The cluster lives outside the repository, listens only on `127.0.0.1:5433` and trusts local connections, so it needs no password; never use the installed PostgreSQL service or port 5432. Rules: [testing.md](../.agents/testing.md).

```powershell
& {
    $ErrorActionPreference = 'Stop'
    $PSNativeCommandUseErrorActionPreference = $false
    $pg = 'C:\Program Files\PostgreSQL\18\bin'
    & "$pg\pg_isready.exe" -h 127.0.0.1 -p 5433 -U postgres -q -t 1
    if ($LASTEXITCODE -ne 2) {
        throw 'Expected no PostgreSQL response at 127.0.0.1:5433. Use a free test port.'
    }

    $data = Join-Path (Resolve-Path -LiteralPath $env:TEMP).Path "skinholder-pgtest-$(New-Guid)"
    New-Item -ItemType Directory -Path $data | Out-Null
    $previousConnection = $env:SKINHOLDER_TEST_POSTGRES
    try {
        & "$pg\initdb.exe" -D $data -U postgres --auth=trust --encoding=UTF8
        if ($LASTEXITCODE -ne 0) { throw "initdb failed (exit code $LASTEXITCODE)." }

        $startArgs = "-D `"$data`" -l `"$data\server.log`" -o `"-c listen_addresses=127.0.0.1 -c port=5433`" -w -t 30 start"
        $start = Start-Process -FilePath "$pg\pg_ctl.exe" -ArgumentList $startArgs -WindowStyle Hidden -PassThru
        $start.WaitForExit()
        if ($start.ExitCode -ne 0) { throw "pg_ctl start failed (exit code $($start.ExitCode))." }

        for ($attempt = 0; $attempt -lt 30; $attempt++) {
            & "$pg\pg_isready.exe" -h 127.0.0.1 -p 5433 -U postgres -q -t 1
            if ($LASTEXITCODE -eq 0) { break }
            Start-Sleep -Seconds 1
        }
        if ($LASTEXITCODE -ne 0) { throw 'PostgreSQL did not become ready after 30 attempts.' }

        $env:SKINHOLDER_TEST_POSTGRES = 'Host=127.0.0.1;Port=5433;Username=postgres'
        dotnet test --solution SkinHolderAPI.sln
        if ($LASTEXITCODE -ne 0) { throw "dotnet test failed (exit code $LASTEXITCODE)." }
    }
    finally {
        $env:SKINHOLDER_TEST_POSTGRES = $previousConnection
        & "$pg\pg_ctl.exe" -D $data status | Out-Null
        if ($LASTEXITCODE -eq 0) {
            & "$pg\pg_ctl.exe" -D $data -w -t 30 stop -m fast
            if ($LASTEXITCODE -ne 0) { throw "pg_ctl stop failed. Data retained at $data." }
        }
        if ((Resolve-Path -LiteralPath $data).Path -ne $data) {
            throw "Could not verify the temporary cluster path: $data"
        }
        Remove-Item -LiteralPath $data -Recurse -Force
    }
}
```

# Import item catalog locally

Run from the repository root after configuring `ConnectionStrings:DefaultConnection` in user-secrets (see [deployment.md](../.agents/deployment.md) for server usage and options):

```powershell
dotnet run --project SkinHolderAPI -- import-catalog
```

# Create a user or reset a password locally

Run from the repository root with the same configuration. Without redirected input, the command prompts twice for the password without echo:

```powershell
dotnet run --project SkinHolderAPI -- create-user <username>
dotnet run --project SkinHolderAPI -- set-password <username>
```

To pass the password through standard input instead, read it masked so that it never reaches the command line or the history; only the first line is read and a leading UTF-8 BOM is ignored:

```powershell
$password = Read-Host -MaskInput 'Password'
$password | dotnet run --project SkinHolderAPI -- create-user <username>
Remove-Variable password
```

For non-ASCII passwords, run `$OutputEncoding = [Console]::InputEncoding = [System.Text.UTF8Encoding]::new($false)` before the pipe so the characters arrive intact, or use the interactive mode.

Rules, messages and server usage: [deployment.md](../.agents/deployment.md#creating-the-first-user).

# Configuración local de autenticación

Ejecuta estos comandos desde la raíz del repositorio con los valores de tu entorno local.

```powershell
dotnet user-secrets set 'Jwt:SigningKey' '<clave-local-aleatoria-en-Base64-de-al-menos-32-bytes>' --project 'SkinHolderAPI/SkinHolderAPI.csproj'
dotnet user-secrets set 'Turnstile:SecretKey' '<secret-de-prueba-de-Turnstile>' --project 'SkinHolderAPI/SkinHolderAPI.csproj'
dotnet user-secrets set 'ConnectionStrings:DefaultConnection' '<conexión-PostgreSQL-local-de-negocio>' --project 'SkinHolderAPI/SkinHolderAPI.csproj'
dotnet user-secrets set 'ConnectionStrings:LogConnection' '<conexión-PostgreSQL-local-de-logs>' --project 'SkinHolderAPI/SkinHolderAPI.csproj'
```
