# Scaffolding (reference only)

Models and `DbContext` are maintained by hand; see [database.md](../.agents/database.md). Do not add `-Force`, as it overwrites manual `ForMySQLHasCollation` and `CHECK` constraint configuration.

```PowerShell
Scaffold-DbContext "server=localhost;port=3306;database=SkinHolderDB;user=<usuario-local>;password=<contraseña-local>" MySql.EntityFrameworkCore -OutputDir Models -Context SkinHolderDbContext -ContextDir DataService/Contexts -Namespace SkinHolderAPI.Models -ContextNamespace SkinHolderAPI.DataService.Contexts -NoOnConfiguring
```

# Scaffolding log (reference only)
```PowerShell
Scaffold-DbContext "server=localhost;port=3306;database=SkinHolderLog;user=<usuario-local>;password=<contraseña-local>" MySql.EntityFrameworkCore -OutputDir Models/Logs -Context SkinHolderLogDbContext -ContextDir DataService/Contexts -Namespace SkinHolderAPI.Models.Logs -ContextNamespace SkinHolderAPI.DataService.Contexts -NoOnConfiguring
```

# Run local MySQL service
```PowerShell
net start MySQL80
```

For local integration tests without administrator rights on Windows, you can start a temporary user-owned `mysqld` instance on `127.0.0.1:3307` with a data directory outside the repository and set `SKINHOLDER_TEST_MYSQL`; see [testing.md](../.agents/testing.md).

# Import item catalog locally

Run from the repository root after configuring `ConnectionStrings:DefaultConnection` in user-secrets (see [deployment.md](../.agents/deployment.md) for server usage and options):

```powershell
dotnet run --project SkinHolderAPI -- import-catalog
```

# Configuración local de autenticación

Ejecuta estos comandos desde la raíz del repositorio con los valores de tu entorno local.

```powershell
dotnet user-secrets set 'Jwt:SigningKey' '<clave-local-aleatoria-en-Base64-de-al-menos-32-bytes>' --project 'SkinHolderAPI/SkinHolderAPI.csproj'
dotnet user-secrets set 'Turnstile:SecretKey' '<secret-de-prueba-de-Turnstile>' --project 'SkinHolderAPI/SkinHolderAPI.csproj'
dotnet user-secrets set 'ConnectionStrings:DefaultConnection' '<conexión-MySQL-local-de-negocio>' --project 'SkinHolderAPI/SkinHolderAPI.csproj'
dotnet user-secrets set 'ConnectionStrings:LogConnection' '<conexión-MySQL-local-de-logs>' --project 'SkinHolderAPI/SkinHolderAPI.csproj'
```
