# Scaffolding
```PowerShell
Scaffold-DbContext "server=localhost;port=3306;database=SkinHolderDB;user=<usuario-local>;password=<contraseña-local>" MySql.EntityFrameworkCore -OutputDir Models -Context SkinHolderDbContext -ContextDir DataService/Contexts -Namespace SkinHolderAPI.Models -ContextNamespace SkinHolderAPI.DataService.Contexts -NoOnConfiguring -Force
```

# Scaffolding log
```PowerShell
Scaffold-DbContext "server=localhost;port=3306;database=SkinHolderLog;user=<usuario-local>;password=<contraseña-local>" MySql.EntityFrameworkCore -OutputDir Models/Logs -Context SkinHolderLogDbContext -ContextDir DataService/Contexts -Namespace SkinHolderAPI.Models.Logs -ContextNamespace SkinHolderAPI.DataService.Contexts -NoOnConfiguring -Force
```

# Run local MySQL service
```PowerShell
net start MySQL80
```

# Configuración local de autenticación

Ejecuta estos comandos desde la raíz del repositorio con los valores de tu entorno local.

```powershell
dotnet user-secrets set 'Jwt:SigningKey' '<clave-local-aleatoria-en-Base64-de-al-menos-32-bytes>' --project 'SkinHolderAPI/SkinHolderAPI.csproj'
dotnet user-secrets set 'Turnstile:SecretKey' '<secret-de-prueba-de-Turnstile>' --project 'SkinHolderAPI/SkinHolderAPI.csproj'
dotnet user-secrets set 'ConnectionStrings:DefaultConnection' '<conexión-MySQL-local-de-negocio>' --project 'SkinHolderAPI/SkinHolderAPI.csproj'
dotnet user-secrets set 'ConnectionStrings:LogConnection' '<conexión-MySQL-local-de-logs>' --project 'SkinHolderAPI/SkinHolderAPI.csproj'
```
