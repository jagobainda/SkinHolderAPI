# Contrato de autenticación SkinHolder v1.3

**Cambios v1.3** — Turnstile en `PUT /UserSettings/password` para las sesiones que no son `desktop` ni `android`, acción de Turnstile por operación (`login` y `change_password`) y `Turnstile:VerifyAction` en lugar de `Turnstile:ExpectedAction`.

**Cambios v1.2** — Particiones IPv6 `/64`, concurrencia de login, bloqueo compartido con `UserSettings`, revocación en login solo con contraseña correcta, caché negativa de sesiones, limpieza al arrancar y requisitos de despliegue.

**Estado: congelado (v1.3, 2026-12-03).** Contrato de la API para Desktop (WPF), Android y la futura web Astro. La web se describe para su implementación posterior.

## Objetivo y amenazas

Cada login crea una sesión revocable. Los clientes usan un access token breve para llamar a la API y un refresh token rotatorio para renovar la sesión. La migración de contraseñas protege los hashes heredados desde el primer arranque.

| Amenaza | Control |
|---|---|
| Robo de un refresh token | Almacenamiento protegido en el cliente, hash en la BD, rotación y revocación de la sesión cuando se reutiliza una credencial anterior. |
| Fuerza bruta | Ventanas por IP o prefijo y por usuario, límite de concurrencia en login, Turnstile en web y bloqueo progresivo por cuenta compartido con los cambios de contraseña y borrados de cuenta. |
| Enumeración de cuentas | Respuesta de credenciales genérica, hash ficticio para usuarios inexistentes y contador por nombre aunque la cuenta no exista. |
| CSRF en la web | Cookie de sesión SameSite=Lax y controles de origen en Astro, incluidos los endpoints JSON. |
| Falsificación de IP | Un único salto de cabeceras reenviadas desde un proxy de confianza. Astro sobrescribe el valor que envía a la API. |

## Tokens y ciclo de sesión

### Access token

JWT firmado con HS256. La API emite mediante `JsonWebTokenHandler.CreateToken(SecurityTokenDescriptor)` y lee la clave de `Jwt:SigningKey` en Base64. Si la clave falta, es inválida o decodifica a menos de 32 bytes, la API se niega a arrancar. El JWT contiene las siguientes claims.

| Claim | Valor |
|---|---|
| `sub` | `userid` en decimal, como cadena. El ID de usuario en JSON (`user.id` en `TokenResponse` e `id` en `/auth/me`) es un entero. |
| `name` | Nombre de usuario. |
| `sid` | GUID público de sesión. Coincide con `sessionId` en el JSON y con `{id}` en `/auth/sessions/{id}`. |
| `jti` | GUID del JWT. |
| `client` | `web`, `desktop` o `android`. |
| `iat` / `exp` | Instantes de emisión y expiración del JWT. |
| `iss` / `aud` | Emisor y audiencia de `Jwt:Issuer` y `Jwt:Audience`. |

La validación usa `MapInboundClaims=false`, `NameClaimType="name"` y `ValidAlgorithms=[HS256]`. Activa `ValidateIssuer`, `ValidateAudience`, `ValidateLifetime` y `ValidateIssuerSigningKey`, con `ClockSkew` de 30 s. La API valida con clave local, sin metadata, y elimina la asignación `RequireHttpsMetadata=false`.

En `JwtBearerEvents.OnTokenValidated` se comprueba que la sesión de `sid` existe, pertenece a `sub` y sigue vigente, y que el usuario está activo y sin baneo. Un fallo rechaza la autenticación con `401`. El validador usa `IMemoryCache` con una ventana por usuario de 30 s. Incluye resultados negativos para sesiones inexistentes, ajenas, revocadas o caducadas, vinculados a la pareja `sub` y `sid`. Toda revocación hecha por la API invalida de inmediato la caché del usuario en la instancia única. Los cambios directos en el estado de la cuenta en la BD surten efecto en un máximo de 30 s.

### Refresh token

- Formato `{sessionId}.{secret}`. El ID público es un GUID v4 aleatorio. El secreto se genera con `RandomNumberGenerator` a partir de 32 bytes aleatorios y se codifica en Base64url. El cliente trata el valor completo como opaco.
- La BD guarda en `BINARY(32)` el SHA-256 de los 32 bytes obtenidos al decodificar la parte secreta en Base64url. Un refresh token mal formado devuelve `401 invalid_refresh_token` sin acceder a las sesiones.
- El refresh válido emite un secreto nuevo, sustituye atómicamente el hash anterior y conserva `sessionId`. La API identifica la fila por el GUID público y ejecuta un `UPDATE` condicional con `WHERE sessionid=@id AND refreshtokenhash=@old AND revokedat IS NULL AND expiresat > now` sobre el ID interno. Si actualiza cero filas y la sesión sigue activa, la API registra reutilización, la revoca con `token_reuse` y devuelve `401 invalid_refresh_token`.
- Una respuesta de refresh perdida puede dejar al cliente con el token anterior. Si lo reenvía, la sesión se revoca y necesita iniciar sesión. Los clientes coordinan un solo refresh simultáneo por sesión y usan la nueva credencial devuelta al compartir el resultado.

### Caducidad y revocación

En el login se crea una fila por sesión y se fija `absoluteexpiresat = now + AbsoluteDays`. Al crearla y al renovarla, `expiresat = min(now + IdleDays, absoluteexpiresat)`. `refreshTokenExpiresAt` devuelve `expiresat`. La API registra la IP resuelta y el `User-Agent` en el login. Cada refresh exitoso actualiza `lastusedat`, `ipaddress`, `useragent` y `expiresat`. El uso del access token deja intactos esos campos. La fila identifica el cliente y el dispositivo para el recuento de inicios de sesión.

| Tiempo | Valor por defecto |
|---|---:|
| Vigencia del access token | 10 min |
| Tolerancia de reloj del JWT | 30 s |
| Caché del validador de sesión | 30 s |
| Web, inactividad / caducidad absoluta | 7 / 30 días |
| Desktop, inactividad / caducidad absoluta | 30 / 180 días |
| Android, inactividad / caducidad absoluta | 30 / 180 días |
| Renovación anticipada en Astro | Cuando faltan menos de 60 s |
| Limpieza de sesiones y lockouts | Al arrancar y cada 24 h |

| Motivo | Efecto |
|---|---|
| `logout` | Revoca la sesión cuando el refresh token completo presentado en logout coincide con el vigente. |
| `logout_all` | Revoca todas las sesiones del usuario, incluida la actual. |
| `session_deleted` | Revoca la sesión propia indicada por su ID público. |
| `password_changed` | Revoca las demás sesiones del usuario y conserva la actual. |
| `token_reuse` | Revoca la sesión activa si el refresh falla por reutilización o la sesión identificada en logout si el secreto enviado difiere del vigente. |
| `account_deleted` | El borrado es lógico en `users` (`isactive=false`), elimina físicamente todas las sesiones del usuario e invalida su caché. |
| `user_disabled` | La API revoca las sesiones activas de un usuario inactivo o baneado al verificar correctamente su contraseña en login, durante un refresh o al validar una sesión. El login con contraseña incorrecta devuelve el error genérico y solo actualiza el contador común de fallos. |

Una petición válida de logout devuelve `204` tanto si la sesión se revoca como si el token no identifica una sesión. Solo el dueño recibe el ID público, visible en su listado de sesiones y en su access token. Se acepta que quien conozca ese ID pueda forzar la revocación enviando un refresh completo con un secreto distinto.

En cada pasada, el servicio elimina las sesiones con `COALESCE(revokedat, expiresat) < now − 365 días`. La limpieza de `loginlockouts` usa el umbral `Auth:Lockout:ResetHours` descrito en [Bloqueo progresivo por cuenta](#bloqueo-progresivo-por-cuenta).

## Referencia HTTP

En los endpoints con Bearer se envía `Authorization: Bearer <accessToken>`. Las peticiones con cuerpo emplean JSON y los campos son camelCase. `204` tiene cuerpo vacío. El limitador global se aplica a todas las rutas de la tabla. Las políticas nombradas se suman al límite global. Las tres rutas con `UserSettings` conservan su escritura histórica.

| Método y ruta | Auth | Política de rate limit | Petición | Respuesta y errores |
|---|---|---|---|---|
| `POST /auth/login` | Anónima | `login` | `username` (1..30 tras `Trim`), `password` (1..128), `client`. `deviceName` opcional (≤100 caracteres). `turnstileToken` obligatorio para `web` (≤2048 caracteres). La API lo ignora para los clientes nativos. | `200` `TokenResponse`. `400` con `validation_failed`, `turnstile_required` o `turnstile_failed`. `401 invalid_credentials`. `429` con `locked_out` o `rate_limited`. `503 turnstile_unavailable`. |
| `POST /auth/refresh` | Anónima | `refresh` | `refreshToken`. | `200` `TokenResponse` con el mismo `sessionId`. `400 validation_failed`. `401 invalid_refresh_token` para token inválido, caducado, revocado o reutilizado, o usuario inactivo o baneado. `429 rate_limited`. |
| `POST /auth/logout` | Anónima | `refresh` | `refreshToken` completo. | `204` idempotente. `400 validation_failed`. `429 rate_limited`. |
| `POST /auth/logout-all` | Bearer | Global | Sin cuerpo. | `204` tras revocar todas las sesiones. `401` por autenticación y `429 rate_limited`. |
| `GET /auth/me` | Bearer | Global | Sin cuerpo. | `200` perfil de la sesión actual. `401` por autenticación y `429 rate_limited`. |
| `GET /auth/sessions` | Bearer | Global | Sin cuerpo. | `200` lista de sesiones activas ordenada por `lastUsedAt` descendente y, en caso de empate, por `createdAt` descendente. `401` por autenticación y `429 rate_limited`. |
| `DELETE /auth/sessions/{id}` | Bearer | Global | Sin cuerpo. `id` es el GUID público de la sesión. | `204` al revocar. Revocar la actual equivale a logout. `404 session_not_found` si no existe, es ajena o dejó de estar activa. `401` por autenticación y `429 rate_limited`. |
| `GET /UserSettings` | Bearer | Global | Sin cuerpo. | `200` perfil existente. `404` con el texto `Usuario no encontrado.` si el perfil no existe. `401` por autenticación y `429 rate_limited`. |
| `PUT /UserSettings/password` | Bearer | `sensitive` | `currentPassword`, `newPassword`. `turnstileToken` (≤2048 caracteres) obligatorio salvo si la claim `client` de la sesión es `desktop` o `android`. | `204` tras verificar la contraseña actual, guardar el nuevo hash y revocar las demás sesiones. `400 invalid_current_password` si la contraseña actual es incorrecta y `400 validation_failed` si la nueva queda fuera de 15..128 o coincide con la actual, o si el cuerpo es inválido. `400` con `turnstile_required` o `turnstile_failed`. `401` por autenticación. `429` con `locked_out` o `rate_limited`. `503 turnstile_unavailable`. |
| `DELETE /UserSettings/account` | Bearer | `sensitive` | `currentPassword`. | `204` tras verificar la contraseña actual, desactivar la cuenta y eliminar todas sus sesiones. `400 invalid_current_password` si la contraseña actual es incorrecta y `400 validation_failed` si el cuerpo es inválido. `401` por autenticación. `429` con `locked_out` o `rate_limited`. |

`POST /Auth/login` se resuelve a `POST /auth/login` mediante el enrutado habitual. Un cliente antiguo recibe `400 validation_failed` porque falta `client`. `GET /Auth/validate` y `POST /Auth/requestAccess` devuelven `404`. `GET /auth/me` sustituye a la validación antigua. Los JWT antiguos quedan fuera del contrato.

### Ejemplos JSON

Login web con un token público de prueba de Turnstile. Desktop y Android envían su propio `client` y omiten `turnstileToken`.

```json
{
  "username": "usuario.demo",
  "password": "<contraseña de ejemplo>",
  "client": "web",
  "deviceName": "Navegador de ejemplo",
  "turnstileToken": "XXXX.DUMMY.TOKEN.XXXX"
}
```

`TokenResponse` de login a las 12:00 UTC. Las fechas de esta respuesta son ISO 8601 UTC. Los valores de tokens son ilustrativos.

```json
{
  "accessToken": "<JWT de ejemplo>",
  "accessTokenExpiresAt": "2026-12-01T12:10:00Z",
  "refreshToken": "231282ff-4208-435a-82fe-ba264942c2bf.<secret-base64url>",
  "refreshTokenExpiresAt": "2026-12-08T12:00:00Z",
  "sessionId": "231282ff-4208-435a-82fe-ba264942c2bf",
  "user": { "id": 42, "username": "usuario.demo" }
}
```

Cuerpo de `POST /auth/refresh` y `POST /auth/logout`. El refresh exitoso devuelve el mismo esquema `TokenResponse` con el nuevo JWT, el nuevo refresh y sus fechas recalculadas. El logout exitoso devuelve `204`.

```json
{ "refreshToken": "231282ff-4208-435a-82fe-ba264942c2bf.<secret-base64url>" }
```

Respuesta de ejemplo del refresh a las 12:09 UTC.

```json
{
  "accessToken": "<JWT renovado de ejemplo>",
  "accessTokenExpiresAt": "2026-12-01T12:19:00Z",
  "refreshToken": "231282ff-4208-435a-82fe-ba264942c2bf.<nuevo-secret-base64url>",
  "refreshTokenExpiresAt": "2026-12-08T12:09:00Z",
  "sessionId": "231282ff-4208-435a-82fe-ba264942c2bf",
  "user": { "id": 42, "username": "usuario.demo" }
}
```

`GET /auth/me`. `createdAt` procede de `users.createdat`, que MySQL registra con `CURRENT_TIMESTAMP` en hora de España. La API lo convierte con `SpainTime.ToOffset` y devuelve una fecha ISO 8601 con el offset de Madrid.

```json
{
  "id": 42,
  "username": "usuario.demo",
  "createdAt": "2025-01-14T16:30:00+01:00",
  "client": "web",
  "sessionId": "231282ff-4208-435a-82fe-ba264942c2bf"
}
```

`GET /auth/sessions`. `deviceName` y `userAgent` pueden ser `null`. `current` indica si el `id` coincide con el `sid` del Bearer.

```json
[
  {
    "id": "231282ff-4208-435a-82fe-ba264942c2bf",
    "client": "web",
    "deviceName": "Navegador de ejemplo",
    "ipAddress": "192.0.2.10",
    "userAgent": "Agente de ejemplo",
    "createdAt": "2026-12-01T12:00:00Z",
    "lastUsedAt": "2026-12-01T12:00:00Z",
    "expiresAt": "2026-12-08T12:00:00Z",
    "current": true
  }
]
```

`GET /UserSettings` conserva `userId`, `username` y `createdAt`.

```json
{ "userId": 42, "username": "usuario.demo", "createdAt": "2025-01-14T16:30:00" }
```

`PUT /UserSettings/password` desde una sesión web. Las sesiones `desktop` y `android` omiten `turnstileToken`.

```json
{ "currentPassword": "<contraseña actual>", "newPassword": "<nueva contraseña de ejemplo>", "turnstileToken": "XXXX.DUMMY.TOKEN.XXXX" }
```

`DELETE /UserSettings/account`

```json
{ "currentPassword": "<contraseña actual>" }
```

### Errores

Los errores con `code` usan ProblemDetails o `ValidationProblemDetails` para `validation_failed`. `code` es una extensión estable en el nivel principal de JSON. El cliente usa el estado HTTP y `code` cuando está definido. El `401` del esquema Bearer usa el challenge estándar con `WWW-Authenticate` y cuerpo vacío. El ejemplo muestra un `401` al login. [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457).

```json
{ "title": "Credenciales no válidas", "status": 401, "code": "invalid_credentials" }
```

| Estado | `code` | Condición |
|---|---|---|
| `400` | `validation_failed` | Cuerpo inválido, JSON mal formado o campos fuera de los límites de validación general. También incluye una contraseña nueva igual a la actual. |
| `400` | `turnstile_required` | Falta `turnstileToken` en el login web o en un cambio de contraseña que exige Turnstile. |
| `400` | `turnstile_failed` | El token supera 2048 caracteres o Siteverify no confirma el token, el hostname o la acción requeridos. |
| `400` | `invalid_current_password` | Contraseña actual incorrecta al cambiarla o al borrar la cuenta. |
| `401` | `invalid_credentials` | Usuario inexistente, contraseña incorrecta, cuenta inactiva o baneada. |
| `401` | `invalid_refresh_token` | El refresh no es utilizable. |
| `404` | `session_not_found` | La sesión solicitada para revocación no existe, es ajena o dejó de estar activa. |
| `429` | `locked_out` | Bloqueo temporal por cuenta. Incluye `Retry-After`. |
| `429` | `rate_limited` | Rechazo del limitador HTTP. Incluye `Retry-After`. |
| `503` | `turnstile_unavailable` | Siteverify devuelve un estado no 2xx, devuelve JSON inválido o provoca una excepción, incluido un timeout. |

## Contraseñas

`PasswordHasher<User>` del shared framework ASP.NET Core usa Identity V3 y `PasswordHasherOptions.IterationCount = 220000`. El formato directo deriva con PBKDF2-HMAC-SHA512, con sal de 128 bits y subclave de 256 bits. `passwordhash VARCHAR(128)` admite los tres formatos. [OWASP Password Storage](https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html) · [Implementación de PasswordHasher](https://github.com/dotnet/aspnetcore/blob/main/src/Identity/Extensions.Core/src/PasswordHasher.cs).

| Formato | Almacenamiento | Verificación |
|---|---|---|
| Directo | PBKDF2 Identity V3 en Base64, 84 caracteres. | `PasswordHasher` sobre la contraseña original. |
| Envuelto | `w1$` seguido de PBKDF2 Identity V3 sobre el SHA-512 previo en hexadecimal mayúsculo, 87 caracteres en total. | SHA-512 sobre la contraseña en UTF-8, hexadecimal mayúsculo y `PasswordHasher`. |
| Legado | SHA-512 sin sal, 128 caracteres hexadecimales `[0-9A-F]`. | `CryptographicOperations.FixedTimeEquals` sobre los bytes del hash. |

Al arrancar, un hosted service realiza una pasada idempotente que envuelve los hashes legados y registra únicamente el número de filas migradas. En el siguiente login correcto, se sustituye el hash envuelto o legado por el directo. También se reemplaza por el directo tras un `SuccessRehashNeeded`.

Si el usuario no existe, la API verifica un hash ficticio precomputado con los mismos parámetros. El `401 invalid_credentials` es genérico también para contraseña errónea y cuentas inactivas o baneadas.

La nueva contraseña debe tener entre 15 y 128 unidades UTF-16 (`string.Length`), sin reglas de composición, y ser distinta de la actual. El login admite de 1 a 128 unidades UTF-16. El cambio exige la contraseña actual y escribe un hash directo. El borrado de cuenta también exige la contraseña actual. La lista de contraseñas comprometidas de NIST queda como mejora futura, fuera del alcance de esta versión. [NIST SP 800-63B-4](https://csrc.nist.gov/pubs/sp/800/63/b/4/final) · [OWASP Authentication](https://cheatsheetseries.owasp.org/cheatsheets/Authentication_Cheat_Sheet.html).

## Protección contra abuso

### Turnstile

Se verifica en dos operaciones:

- **Login**, solo con `client=web` en el cuerpo y con la acción `login`.
- **Cambio de contraseña**, con la acción `change_password`. El tipo de cliente sale de la claim firmada `client` del access token y nunca del cuerpo. Turnstile es obligatorio salvo que la claim sea exactamente `desktop` o `android`. Si falta o tiene otro valor, se exige. El borrado de cuenta no usa Turnstile.

Se acepta explícitamente que Desktop y Android omitan Turnstile y que cualquier cliente pueda declarar un tipo nativo en el login. La claim `client` refleja ese tipo declarado, de modo que una sesión abierta como nativa también omite Turnstile al cambiar la contraseña. Mitigan este riesgo el bloqueo por cuenta, los límites por IPv4 o prefijo IPv6 `/64`, el límite compartido de concurrencia de login y el límite `sensitive`, además de que el cambio exige la contraseña actual.

El orden del login web es rate limit → Turnstile → bloqueo por cuenta → credenciales. El del cambio de contraseña es rate limit `sensitive` → validación del cuerpo → nueva contraseña distinta de la actual → Turnstile si se exige → bloqueo por cuenta → contraseña actual → cambio y revocación de las demás sesiones. Un fallo de Turnstile deja intacto el contador de la cuenta y no comprueba la contraseña.

Un `HttpClient` tipado envía un único POST `application/x-www-form-urlencoded` a Siteverify, con timeout de 10 s y sin reintentos. El formulario incluye `secret` (`Turnstile:SecretKey`), `response` (token del widget), `remoteip` (IP real resuelta) e `idempotency_key` (GUID por intento). La API exige `success=true`, un `hostname` de `Turnstile:AllowedHostnames` y, con `Turnstile:VerifyAction=true` (valor por defecto), `action` igual a la acción de la operación: `login` o `change_password`.

Si falta el token web, la API devuelve `400 turnstile_required`. Si supera 2048 caracteres, devuelve `400 turnstile_failed` sin llamar a Siteverify. La API también devuelve `400 turnstile_failed` si la verificación falla. Una respuesta no 2xx, JSON inválido o una excepción, incluido un timeout, devuelve `503 turnstile_unavailable` y rechaza la operación. El token de Cloudflare dura 300 s y es de un solo uso, con propagación eventual del canje. Dos verificaciones concurrentes podrían resultar válidas. [Cloudflare Siteverify](https://developers.cloudflare.com/turnstile/get-started/server-side-validation/).

En Development se usan las claves públicas de prueba indicadas en [Configuración y secretos](#configuración-y-secretos). Siteverify sigue ejecutándose. Para el éxito de prueba, Cloudflare responde `hostname=example.com` y omite `action`. Se configura `AllowedHostnames=["example.com"]` y `VerifyAction=false` para omitir la comprobación de acción en Development. [Claves y respuestas de prueba](https://developers.cloudflare.com/turnstile/troubleshooting/testing/).

### Bloqueo progresivo por cuenta

En login se aplica a todos los clientes, incluso si la cuenta no existe. La clave persistida es el `username` normalizado con `Trim()` y `ToLowerInvariant()`. `PUT /UserSettings/password` y `DELETE /UserSettings/account` usan la misma fila, con el nombre del usuario autenticado. `401 invalid_credentials` en login y `400 invalid_current_password` en `UserSettings` cuentan como fallos, incluido el que activa el bloqueo. Los intentos posteriores durante el bloqueo devuelven `429 locked_out` con `Retry-After`, sin verificar la contraseña ni alargar el bloqueo vigente. Un login, cambio de contraseña o borrado de cuenta exitoso borra la fila.

Con `FreeAttempts=5`, si el fallo deja el contador consecutivo en `N ≥ 5`, fija `lockeduntil = now + min(BaseMinutes × 2^(N−5), MaxMinutes)` con la duración en minutos.

| Fallo consecutivo | Duración por defecto |
|---|---:|
| 1.º a 4.º | Sin bloqueo |
| 5.º | 1 min |
| 6.º | 2 min |
| 7.º | 4 min |
| 8.º | 8 min |
| 9.º y siguientes | 15 min |

El contador se incrementa de forma atómica en la BD con `INSERT … ON DUPLICATE KEY UPDATE failedattempts = failedattempts + 1, …`. Si `lastfailureat < now − ResetHours`, el fallo actual reinicia el contador a 1. La limpieza diaria borra las filas que cumplen ese umbral y carecen de bloqueo vigente. Se aceptan pequeñas carreras acotadas por el límite por IP.

Un tercero que conozca un nombre de usuario puede retrasar sus nuevos logins. Cada bloqueo tiene un tope de 15 minutos con los valores por defecto, sin bloqueo permanente. El refresh de sesiones existentes queda fuera del lockout.

### Rate limiting

El middleware nativo aplica ventanas fijas a toda la API. `UseRateLimiter()` se ejecuta tras el enrutado y `UseAuthentication()`. `OnRejected` devuelve `429 rate_limited` como ProblemDetails con `Retry-After`. Las particiones por IP usan la dirección completa para IPv4, incluidas las IPv4 mapeadas, y el prefijo `/64` para IPv6 nativa.

| Política | Partición | Límite por defecto | Uso |
|---|---|---|---|
| Global | `user:{sub}` si está autenticado, IP o prefijo si es anónimo. | 120/60 s | Toda la API. |
| `login` | IP resuelta por ForwardedHeaders. | 10/60 s | `POST /auth/login`. |
| `LoginConcurrency` | Compartida entre todos los logins de la instancia. | 4 simultáneos, 20 en cola por orden de llegada | `POST /auth/login`, encadenado al limitador global. |
| `refresh` | IP resuelta por ForwardedHeaders. | 30/60 s | `POST /auth/refresh` y `POST /auth/logout`. |
| `sensitive` | Usuario autenticado. | 5/60 s | `PUT /UserSettings/password` y `DELETE /UserSettings/account`. |
| `external` | Usuario autenticado. | 2/60 s | Operaciones de `ApiQuery` que llaman a terceros. |

Los contadores del limitador nativo son por instancia. El límite compartido de login acota las verificaciones simultáneas; los recuentos por ventana conservan su partición. Si la cola de concurrencia está llena, `Retry-After` usa la duración de la ventana global como estimación. [Microsoft Learn, rate limiting](https://learn.microsoft.com/en-us/aspnet/core/performance/rate-limit?view=aspnetcore-11.0).

## Infraestructura HTTP

- `UseForwardedHeaders` abre el pipeline. Procesa `XForwardedFor | XForwardedProto` con `ForwardLimit=1`. Confía en loopback y en las direcciones IP y redes CIDR configuradas en `ReverseProxy:KnownProxies` y `ReverseProxy:KnownIPNetworks`.
- Los controladores obtienen `sub` con `User.GetUserId()`, `sid` con `User.GetSessionId()` y `client` con `User.GetClient()` en lugar de analizar a mano los claims. Swashbuckle mantiene OpenAPI con esquema Bearer y comentarios XML (`GenerateDocumentationFile`, `NoWarn 1591`).
- Los logs excluyen contraseñas, tokens, hashes y secretos. Esto abarca los cuerpos y las cabeceras que los transportan.

[Microsoft Learn, ForwardedHeaders](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-11.0) · [KnownIPNetworks](https://learn.microsoft.com/en-us/aspnet/core/breaking-changes/10/ipnetwork-knownnetworks-obsolete).

### Despliegue

- El reverse proxy debe **sobrescribir `X-Forwarded-For` con la IP real**. Si Cloudflare está en modo proxy, configura `real_ip` con los rangos de Cloudflare o utiliza `CF-Connecting-IP` recibido de un origen de Cloudflare de confianza.
- En producción la API escucha solo en loopback mediante `ASPNETCORE_URLS=http://127.0.0.1:<puerto>`. El reverse proxy termina TLS y aplica redirección HTTPS y HSTS. Astro accede por HTTP a localhost. La API funciona sin CORS y delega la redirección HTTPS al proxy.
- Mantén `ASPNETCORE_FORWARDEDHEADERS_ENABLED` sin activar. La aplicación configura los proxies y redes de confianza explícitamente.
- Producción usa una `Jwt__SigningKey` nueva y credenciales de BD ausentes del historial de Git.

## Esquema y migración MySQL

Aplica `Utils/Migrations/001_auth.sql` sobre `SkinHolderDB` existente. Primero comprueba duplicados de `username` con la consulta comentada del script y resuélvelos antes del índice único. Aplica el índice y crea las dos tablas antes del primer arranque de la API con sesiones. Para instalaciones nuevas, `Utils/create_db_mysql.sql` incorpora el mismo esquema después de crear `users`. El modelo y el `DbContext` siguen el patrón DB-first. El servicio de arranque envuelve los hashes legados tras aplicar el esquema.

```sql
-- SELECT username, COUNT(*) FROM users GROUP BY username HAVING COUNT(*) > 1;
CREATE UNIQUE INDEX ux_users_username ON users (username);

CREATE TABLE sessions (
    sessionid BIGINT PRIMARY KEY AUTO_INCREMENT,
    publicid CHAR(36) NOT NULL UNIQUE,
    userid INTEGER NOT NULL,
    client VARCHAR(10) NOT NULL,
    devicename VARCHAR(100) NULL,
    ipaddress VARCHAR(45) NOT NULL,
    useragent VARCHAR(512) NULL,
    refreshtokenhash BINARY(32) NOT NULL,
    createdat DATETIME NOT NULL,
    lastusedat DATETIME NOT NULL,
    expiresat DATETIME NOT NULL,
    absoluteexpiresat DATETIME NOT NULL,
    revokedat DATETIME NULL,
    revokereason VARCHAR(20) NULL,
    INDEX (userid, revokedat, expiresat),
    CONSTRAINT fk_userid_sessions FOREIGN KEY (userid)
        REFERENCES users (userid) ON DELETE CASCADE
) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;

CREATE TABLE loginlockouts (
    username VARCHAR(30) PRIMARY KEY,
    failedattempts INTEGER NOT NULL,
    lockeduntil DATETIME NULL,
    lastfailureat DATETIME NOT NULL
) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
```

`ipaddress` representa la última IP vista en login o refresh. Todas las fechas de las dos tablas nuevas se guardan en UTC y las que se devuelven en JSON se representan en ISO 8601 con `Z`. `registros.fechahora` conserva la hora de pared Europe/Madrid. `users.passwordhash` conserva `VARCHAR(128)`.

## Configuración y secretos

| Clave | Valor por defecto o de entorno | Secreto |
|---|---|---|
| `Jwt:SigningKey` | Sin valor compartido. Base64 de al menos 32 bytes. | Sí |
| `Jwt:Issuer` | `SkinHolderAPI` en `appsettings.json`. | |
| `Jwt:Audience` | `SkinHolderClients` en `appsettings.json`. | |
| `Jwt:AccessTokenMinutes` | `10` | |
| `Auth:Clients:web:IdleDays` / `AbsoluteDays` | `7` / `30` | |
| `Auth:Clients:desktop:IdleDays` / `AbsoluteDays` | `30` / `180` | |
| `Auth:Clients:android:IdleDays` / `AbsoluteDays` | `30` / `180` | |
| `Auth:Lockout:FreeAttempts` | `5`. El quinto fallo activa el primer bloqueo. | |
| `Auth:Lockout:BaseMinutes` | `1` | |
| `Auth:Lockout:MaxMinutes` | `15` | |
| `Auth:Lockout:ResetHours` | `24` | |
| `Turnstile:SecretKey` | Configuración por entorno. Development usa el secret público de prueba. | Sí en producción |
| `Turnstile:AllowedHostnames` | Development `["example.com"]`. En producción, el despliegue fija el dominio de la web. | |
| `Turnstile:VerifyAction` | `true`. Development `false`. | |
| `RateLimiting:{Global,Login,Refresh,Sensitive,External}:{PermitLimit,WindowSeconds}` | Ventana fija. Valores por defecto en [Rate limiting](#rate-limiting). | |
| `RateLimiting:LoginConcurrency:{PermitLimit,QueueLimit}` | 4 / 20 por defecto. | |
| `ReverseProxy:KnownProxies` | IPs adicionales de confianza. Loopback por defecto. | |
| `ReverseProxy:KnownIPNetworks` | CIDR adicionales de confianza. Loopback por defecto. | |
| `ConnectionStrings:DefaultConnection` | Cadena de la BD de negocio por entorno. | Sí si contiene contraseña |
| `ConnectionStrings:LogConnection` | Cadena de la BD de logs por entorno. | Sí si contiene contraseña |

Con `UserSecretsId` configurado en el proyecto de API, desde la raíz del repo se escriben los secretos de Development fuera del árbol versionado. Los siguientes valores de JWT y BD son marcadores que se sustituyen antes de ejecutar. Los de Cloudflare son claves oficiales públicas de prueba.

```powershell
dotnet user-secrets set 'Jwt:SigningKey' '<Base64 de una clave local aleatoria de al menos 32 bytes>' --project 'SkinHolderAPI/SkinHolderAPI.csproj'
dotnet user-secrets set 'Turnstile:SecretKey' '1x0000000000000000000000000000000AA' --project 'SkinHolderAPI/SkinHolderAPI.csproj'
dotnet user-secrets set 'ConnectionStrings:DefaultConnection' 'Server=127.0.0.1;Database=SkinHolderDB;User ID=usuario_demo;Password=<contraseña-local>;' --project 'SkinHolderAPI/SkinHolderAPI.csproj'
dotnet user-secrets set 'ConnectionStrings:LogConnection' 'Server=127.0.0.1;Database=SkinHolderLog;User ID=usuario_demo;Password=<contraseña-local>;' --project 'SkinHolderAPI/SkinHolderAPI.csproj'
```

| Prueba Turnstile | Sitekey pública del widget | Secret de prueba de la API |
|---|---|---|
| Éxito visible | `1x00000000000000000000AA` | `1x0000000000000000000000000000000AA` |
| Fallo visible | `2x00000000000000000000AB` | `2x0000000000000000000000000000000AA` |
| Éxito invisible | `1x00000000000000000000BB` | `1x0000000000000000000000000000000AA` |
| Fallo invisible | `2x00000000000000000000BB` | `2x0000000000000000000000000000000AA` |
| Token ya usado | `1x00000000000000000000AA` | `3x0000000000000000000000000000000AA` |
| Desafío interactivo | `3x00000000000000000000FF` | `1x0000000000000000000000000000000AA` |

En producción se suministran `Jwt__SigningKey`, `Turnstile__SecretKey`, `ConnectionStrings__DefaultConnection` y `ConnectionStrings__LogConnection` como variables de entorno. Para otras claves jerárquicas se usa también `__` como separador, por ejemplo `Jwt__Issuer` y `Turnstile__AllowedHostnames__0`. Los secretos quedan fuera de todos los archivos versionados, incluido `appsettings.Development.json`. Se retiran `Jwt:Key`, `Jwt:ExpiresInMinutes` y `Turnstile:ExpectedAction` (`Turnstile__ExpectedAction`) del contrato.

## Guía de clientes

### Desktop (WPF)

- Envía `client=desktop` y el nombre del equipo en `deviceName`. Conserva el access token en memoria.
- Un `DelegatingHandler` adjunta el Bearer. Tras un `401` de una llamada autenticada, coordina un único refresh para la sesión y repite la llamada original una vez con el access token nuevo. Si falla la renovación o persiste el `401`, vuelve al login con «Sesión expirada».
- Con «Mantener sesión iniciada», persiste el refresh cifrado con DPAPI (`CurrentUser`) junto al último usuario en `%LOCALAPPDATA%\SkinHolder\`, fuera del directorio de Velopack. Sin la opción, el refresh vive en memoria. Al restaurar una sesión persistida, usa el refresh guardado para obtener un nuevo par.
- El logout llama a `POST /auth/logout` y borra las credenciales locales.

### Android

- Envía `client=android` y fabricante más modelo en `deviceName`. El interceptor adjunta el Bearer desde memoria. El `Authenticator` usa un `Mutex` para compartir un único refresh por sesión y repite la llamada original una vez. Si falla el refresh o persiste el `401`, vuelve al login.
- Con «Mantener sesión», persiste el refresh cifrado con AES-GCM de Android Keystore sobre DataStore, o con `datastore-tink`. Para restaurar la sesión, obtiene un nuevo par con el refresh persistido. El access token vive en memoria y la contraseña queda fuera del almacenamiento.
- El logout usa `POST /auth/logout` y limpia la sesión local. Los cuerpos de login y refresh y la cabecera Bearer quedan fuera del logging HTTP. [Android Keystore y Security Crypto](https://developer.android.com/jetpack/androidx/releases/security) · [Android DataStore](https://developer.android.com/jetpack/androidx/releases/datastore).

En ambos clientes, un `401` de `/auth/refresh` termina el flujo de renovación. Cada renovación exitosa sustituye las dos credenciales y actualiza el refresh persistido si procede. El cambio de contraseña conserva su sesión. Tras logout-all o borrado de cuenta, limpian la sesión local y vuelven al login.

### Web BFF (Astro 7)

1. Astro 7 SSR con `@astrojs/node` guarda el par de tokens en la Sessions API del servidor. Usa el almacenamiento local de filesystem del adaptador Node en un único VPS. La sesión de Astro caduca en `refreshTokenExpiresAt` y actualiza esa caducidad en cada refresh exitoso. El navegador recibe solo la cookie de sesión de Astro con prefijo `__Host-`, `HttpOnly`, `Secure`, `SameSite=Lax`, `Path=/` y sin `Domain`. La cookie es una credencial del BFF. Se acepta ese riesgo y se mitiga con esos atributos y la revocación de sesiones.
2. Una acción o endpoint POST de Astro recibe usuario, contraseña y token del widget Turnstile (`action="login"`). Llama a `http://127.0.0.1:<puerto>/auth/login` con `client=web` y `deviceName` derivado del `User-Agent`. En todas las llamadas a la API, incluidos login, refresh, logout y recursos, el BFF reenvía el `User-Agent` del navegador y sobrescribe `X-Forwarded-For` con una sola IP del cliente, tomada del reverse proxy de confianza. La API hace Siteverify. Tras el éxito, Astro regenera el ID de sesión y conserva los tokens en el servidor.
3. Antes de llamar a la API, el middleware refresca cuando faltan menos de 60 s para `accessTokenExpiresAt`. Comparte una promesa de renovación por sesión en un mapa en memoria y guarda el nuevo par en la sesión. Si un recurso devuelve `401` con el access token aún vigente, el BFF usa la misma renovación compartida y reintenta la petición una vez. Si el refresh falla en ese flujo o falla el reintento, destruye la sesión de Astro y redirige a `/login`. Un `401` del refresh anticipado también destruye la sesión y redirige a `/login`. Las islas React llaman a `/api/*` del propio Astro. El BFF añade el Bearer al reenviar a la API.
4. Para todo método distinto de `GET`, `HEAD` y `OPTIONS`, incluidos login y logout, el BFF acepta `Sec-Fetch-Site: same-origin`. Si falta `Sec-Fetch-Site`, exige que `Origin` sea exactamente el origen del sitio. Si faltan ambas cabeceras o la comprobación correspondiente falla, devuelve `403`. El control cubre también los cuerpos JSON.
5. El cambio de contraseña monta el widget Turnstile con `action="change_password"`. El BFF reenvía `turnstileToken` a `PUT /UserSettings/password` con el Bearer de una sesión `client=web`.
6. El logout del navegador es POST a Astro. Astro llama a `POST /auth/logout` con el refresh token completo de su sesión y destruye esa sesión.

[Astro Sessions](https://docs.astro.build/en/guides/sessions/) · [Adaptador Node](https://docs.astro.build/en/guides/integrations-guide/node/) · [Middleware](https://docs.astro.build/en/guides/middleware/) · [checkOrigin](https://docs.astro.build/en/reference/configuration-reference/#securitycheckorigin).

### Secuencias

```text
Login
Cliente nativo o Astro → API          POST /auth/login
API → Cloudflare                      Siteverify si client=web
API → BD                              Comprueba lockout y credenciales, crea sesión
API → Cliente nativo o Astro          200 TokenResponse
Astro → Navegador                     Cookie tras regenerar la sesión de Astro

Renovación tras un 401 (Desktop y Android)
Cliente → API                         Petición autenticada con access token
API → Cliente                         401
Cliente → API                         POST /auth/refresh, una renovación simultánea por sesión
API → Cliente                         200 TokenResponse con nuevo par
Cliente → API                         Repite la petición original una vez con el nuevo Bearer
Si el refresh falla o persiste el 401 → Login

Reutilización
Cliente → API                         POST /auth/refresh con el refresh vigente
API → Cliente                         200 TokenResponse con refresh nuevo
Portador del token anterior → API     POST /auth/refresh con el refresh anterior
API → BD y caché                      Revoca la sesión con token_reuse e invalida la caché
API → Portador                        401 invalid_refresh_token
API → Cliente legítimo                401 en la siguiente validación de esa sesión
```

## Desviaciones de la propuesta inicial

| Decisión | Motivo |
|---|---|
| Una tabla de sesiones y el ID público de sesión en el refresh. | Permite localizar la familia y revocarla al detectar una discrepancia usando solo el hash vigente. [RFC 9700 §4.14](https://www.rfc-editor.org/rfc/rfc9700#section-4.14). |
| PBKDF2-HMAC-SHA512 con 220 000 iteraciones. | Eleva las 100 000 iteraciones predeterminadas de `PasswordHasher` a la cifra de OWASP para ese PRF. [OWASP Password Storage](https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html) · [Opciones de PasswordHasher](https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.identity.passwordhasheroptions). |
| Mínimo de 15 caracteres para la contraseña nueva. | Referencia NIST para contraseña como único factor. [NIST SP 800-63B-4 §3.1.1.2](https://pages.nist.gov/800-63-4/sp800-63b/authenticators/). |
| Envoltura `w1$` desde el arranque y rehash directo al hacer login. | Protege de inmediato los hashes legados existentes y permite migrar a directo cuando vuelve a estar disponible la contraseña original. [OWASP Password Storage](https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html). |
| Astro 7 y control CSRF del BFF para métodos distintos de `GET`, `HEAD` y `OPTIONS`. | El middleware aplica el mismo criterio a formularios y JSON en login, logout y recursos. [Middleware de Astro](https://docs.astro.build/en/guides/middleware/). |
| Tokens en la sesión de servidor de Astro y cookie con el ID de sesión. | Mantiene ambos tokens fuera del navegador. La cookie sigue siendo una credencial del BFF. [Astro Sessions](https://docs.astro.build/en/guides/sessions/) · [OWASP Session Management](https://cheatsheetseries.owasp.org/cheatsheets/Session_Management_Cheat_Sheet.html). |
| Turnstile solo en el login web y en el cambio de contraseña de sesiones que no son `desktop` ni `android`. | En clientes nativos se combinan el bloqueo por cuenta, los límites por IP o prefijo y la concurrencia de login. |
| GamerPay queda fuera del contrato de auth. | RES reportó el cierre del proveedor. La retirada como fuente de precios corresponde a las pistas de precios. [Anuncio de GamerPay recogido por RES](https://x.com/GamerPayGG/status/2049833281282028005). |

## Referencias

- Contraseñas, autenticación y sesiones. [OWASP Password Storage](https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html) · [OWASP Authentication](https://cheatsheetseries.owasp.org/cheatsheets/Authentication_Cheat_Sheet.html) · [OWASP Session Management](https://cheatsheetseries.owasp.org/cheatsheets/Session_Management_Cheat_Sheet.html) · [NIST SP 800-63B-4](https://csrc.nist.gov/pubs/sp/800/63/b/4/final).
- Rotación y reutilización. [RFC 9700 §4.14.2](https://www.rfc-editor.org/rfc/rfc9700#section-4.14.2).
- Cloudflare. [Siteverify](https://developers.cloudflare.com/turnstile/get-started/server-side-validation/) · [Pruebas](https://developers.cloudflare.com/turnstile/troubleshooting/testing/).
- ASP.NET Core. [PasswordHasher](https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.identity.passwordhasher-1?view=aspnetcore-11.0) · [JsonWebTokenHandler.CreateToken](https://learn.microsoft.com/en-us/dotnet/api/microsoft.identitymodel.jsonwebtokens.jsonwebtokenhandler.createtoken) · [MapInboundClaims](https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.authentication.jwtbearer.jwtbeareroptions.mapinboundclaims) · [Rate limiter](https://learn.microsoft.com/en-us/aspnet/core/performance/rate-limit?view=aspnetcore-11.0) · [ForwardedHeaders](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-11.0).
- Astro. [Configuración](https://docs.astro.build/en/reference/configuration-reference/) · [Sessions](https://docs.astro.build/en/guides/sessions/) · [Node](https://docs.astro.build/en/guides/integrations-guide/node/) · [API de cookies](https://docs.astro.build/en/reference/api-reference/) · [Middleware](https://docs.astro.build/en/guides/middleware/).
