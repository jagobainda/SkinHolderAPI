using Microsoft.AspNetCore.Identity;
using Npgsql;
using SkinHolderAPI.Application.Auth;
using SkinHolderAPI.Application.Users;
using SkinHolderAPI.Models;
using SkinHolderAPI.Tests.Auth;
using System.Net;
using System.Net.Http.Headers;
using static SkinHolderAPI.Tests.Users.UserAdminCli;

namespace SkinHolderAPI.Tests.Users;

public class UserAdminCliTests
{
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(new[] { "create-user" }, "Uso: dotnet SkinHolderAPI.dll create-user <usuario>")]
    [InlineData(new[] { "CREATE-USER", "uno", "dos" }, "Uso: dotnet SkinHolderAPI.dll create-user <usuario>")]
    [InlineData(new[] { "set-password" }, "Uso: dotnet SkinHolderAPI.dll set-password <usuario>")]
    [InlineData(new[] { "Set-Password", "uno", "dos" }, "Uso: dotnet SkinHolderAPI.dll set-password <usuario>")]
    [InlineData(new[] { "create-user", "uno" }, "Error: ConnectionStrings:DefaultConnection no ")]
    [InlineData(new[] { "set-password", "uno" }, "Error: ConnectionStrings:DefaultConnection no ")]
    public async Task Program_ChecksArgumentCountBeforeConfiguration(string[] args, string expectedError)
    {
        var result = await RunProcessAsync(" ", "", args);

        Assert.Equal(1, result.ExitCode);
        Assert.Equal("", result.Output);
        Assert.StartsWith(expectedError, result.Error);
        Assert.DoesNotContain(Environment.NewLine, result.Error.TrimEnd());
    }

    [Fact]
    public async Task CreateUser_FromRedirectedInput_CreatesActiveUserThatCanLogIn()
    {
        await using var host = await AuthTestHost.CreateAsync();
        var beforeUtc = DateTime.UtcNow;

        var result = await RunAsync(host.ConnectionString, UserAdminRunner.CreateUserAsync, NewPassword + "\r\nignorada\n", "  Nuevo.Usuario  ");

        var afterUtc = DateTime.UtcNow;
        var userId = await host.UserIdAsync("Nuevo.Usuario");
        Assert.Equal((0, $"Usuario Nuevo.Usuario creado con id {userId}.{Environment.NewLine}", ""), result.Values);
        Assert.Equal("Nuevo.Usuario", await host.ScalarAsync("SELECT username FROM users WHERE userid = @id", Id(userId)));
        Assert.True(Assert.IsType<bool>(await host.ScalarAsync("SELECT isactive FROM users WHERE userid = @id", Id(userId))));
        Assert.False(Assert.IsType<bool>(await host.ScalarAsync("SELECT isbanned FROM users WHERE userid = @id", Id(userId))));
        AuthTestHost.AssertMadridWallTimeInUtcRange(
            Assert.IsType<DateTime>(await host.ScalarAsync("SELECT createdat FROM users WHERE userid = @id", Id(userId))), beforeUtc, afterUtc);
        var hash = await PasswordHashAsync(host, userId);
        Assert.Equal(PasswordVerificationResult.Success, new PasswordLogic().Verify(new User { Username = "Nuevo.Usuario", Passwordhash = hash }, NewPassword));
        AssertNoSecrets(result, NewPassword, hash);

        using var client = host.CreateClient();
        foreach (var username in new[] { "Nuevo.Usuario", "NUEVO.usuario" })
            Assert.Equal(userId, (await AuthTestHost.LoginAsync(client, NewPassword, username)).User.Id);
    }

    [Fact]
    public async Task CreateUser_InteractiveAndLengthLimits_CreatesUsers()
    {
        await using var host = await AuthTestHost.CreateAsync();
        var passwords = new Queue<string>([NewPassword, NewPassword]);

        var interactive = await RunAsync(host.ConnectionString, UserAdminRunner.CreateUserAsync, "", "interactivo", passwords.Dequeue);
        var shortest = await RunAsync(host.ConnectionString, UserAdminRunner.CreateUserAsync, "\uFEFF" + new string('c', 15), new string('a', 30));
        var longest = await RunAsync(host.ConnectionString, UserAdminRunner.CreateUserAsync, new string('d', 128), "b");

        Assert.Empty(passwords);
        Assert.Equal((0, $"Contraseña: {Environment.NewLine}Repite la contraseña: {Environment.NewLine}" +
            $"Usuario interactivo creado con id {await host.UserIdAsync("interactivo")}.{Environment.NewLine}", ""), interactive.Values);
        Assert.Equal(0, shortest.ExitCode);
        Assert.Equal(0, longest.ExitCode);
        AssertNoSecrets(interactive, NewPassword, await PasswordHashAsync(host, await host.UserIdAsync("interactivo")));
        using var client = host.CreateClient();
        await AuthTestHost.LoginAsync(client, NewPassword, "interactivo");
        await AuthTestHost.LoginAsync(client, new string('c', 15), new string('a', 30));
        await AuthTestHost.LoginAsync(client, new string('d', 128), "b");
    }

    [Fact]
    public async Task CreateUser_InvalidInput_ReturnsErrorAndWritesNothing()
    {
        await using var host = await AuthTestHost.CreateAsync();
        var validInput = NewPassword + "\n";
        var cases = new (string Username, string Input, string[]? Hidden, string Error)[]
        {
            ("demo.usuario", validInput, null, "Error: ya existe un usuario con ese nombre."),
            ("DEMO.USUARIO", validInput, null, "Error: ya existe un usuario con ese nombre."),
            (" Démo.Usuário ", validInput, null, "Error: ya existe un usuario con ese nombre."),
            ("", validInput, null, "Error: el nombre de usuario debe tener entre 1 y 30 caracteres."),
            ("   ", validInput, null, "Error: el nombre de usuario debe tener entre 1 y 30 caracteres."),
            (new string('a', 31), validInput, null, "Error: el nombre de usuario debe tener entre 1 y 30 caracteres."),
            ("con\u0001control", validInput, null, "Error: el nombre de usuario no puede contener caracteres de control."),
            ("nuevo", new string('x', 14) + "\n", null, "Error: la contraseña debe tener entre 15 y 128 caracteres."),
            ("nuevo", new string('x', 129) + "\n", null, "Error: la contraseña debe tener entre 15 y 128 caracteres."),
            ("nuevo", "\uFEFF" + new string('x', 14) + "\n", null, "Error: la contraseña debe tener entre 15 y 128 caracteres."),
            ("nuevo", "\n", null, "Error: la contraseña debe tener entre 15 y 128 caracteres."),
            ("nuevo", "", null, "Error: no se ha recibido ninguna contraseña."),
            ("nuevo", "", [NewPassword, NewPassword + "x"], "Error: las contraseñas no coinciden.")
        };

        foreach (var (username, input, hidden, expectedError) in cases)
        {
            var hiddenInput = hidden is null ? null : new Queue<string>(hidden);
            var result = await RunAsync(host.ConnectionString, UserAdminRunner.CreateUserAsync, input, username, hiddenInput is null ? null : hiddenInput.Dequeue);

            Assert.Equal(1, result.ExitCode);
            Assert.Equal(expectedError + Environment.NewLine, result.Error);
            Assert.Equal(hidden is null ? "" : $"Contraseña: {Environment.NewLine}Repite la contraseña: {Environment.NewLine}", result.Output);
            AssertNoSecrets(result, NewPassword);
            Assert.Equal(1L, Convert.ToInt64(await host.ScalarAsync("SELECT COUNT(*) FROM users")));
        }
    }

    [Fact]
    public async Task SetPassword_ReplacesHashRevokesSessionsAndClearsLockout()
    {
        await using var host = await AuthTestHost.CreateAsync();
        using var client = host.CreateClient();
        var previous = await AuthTestHost.LoginAsync(client);
        await host.ExecuteAsync("INSERT INTO loginlockouts (username, failedattempts, lockeduntil, lastfailureat) " +
            "VALUES ('demo.usuario', 9, now() + interval '1 hour', now())");
        using (var locked = await AuthTestHost.AttemptLoginAsync(client, AuthTestHost.Username, AuthTestHost.Password))
            Assert.Equal(HttpStatusCode.TooManyRequests, locked.StatusCode);

        var result = await RunAsync(host.ConnectionString, UserAdminRunner.SetPasswordAsync, NewPassword + "\n", " DÉMO.Usuario ");

        var userId = await host.UserIdAsync(AuthTestHost.Username);
        Assert.Equal((0, $"Contraseña de demo.usuario restablecida y sesiones revocadas.{Environment.NewLine}", ""), result.Values);
        AssertNoSecrets(result, NewPassword, await PasswordHashAsync(host, userId));
        Assert.Equal(0L, Convert.ToInt64(await host.ScalarAsync("SELECT COUNT(*) FROM loginlockouts")));
        Assert.Equal("password_reset", await host.ScalarAsync("SELECT revokereason FROM sessions WHERE publicid = @id",
            new NpgsqlParameter("@id", previous.SessionId)));
        Assert.Equal(0L, Convert.ToInt64(await host.ScalarAsync("SELECT COUNT(*) FROM sessions WHERE revokedat IS NULL")));

        await AuthTestHost.LoginAsync(client, NewPassword);
        using (var oldPassword = await AuthTestHost.AttemptLoginAsync(client, AuthTestHost.Username, AuthTestHost.Password))
            Assert.Equal(HttpStatusCode.Unauthorized, oldPassword.StatusCode);
        using (var refresh = await client.PostAsJsonAsync("/auth/refresh", new { refreshToken = previous.RefreshToken }, CancellationToken))
            Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);

        host.Clock.Advance(TimeSpan.FromSeconds(31));
        using var me = new HttpRequestMessage(HttpMethod.Get, "/auth/me");
        me.Headers.Authorization = new AuthenticationHeaderValue("Bearer", previous.AccessToken);
        using var meResponse = await client.SendAsync(me, CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, meResponse.StatusCode);
    }

    [Theory]
    [InlineData("isactive", false)]
    [InlineData("isbanned", true)]
    public async Task SetPassword_DisabledUser_ChangesHashWithoutReenabling(string column, bool disabledValue)
    {
        await using var host = await AuthTestHost.CreateAsync();
        await host.ExecuteAsync($"UPDATE users SET {column} = @value", new NpgsqlParameter("@value", disabledValue));

        var result = await RunAsync(host.ConnectionString, UserAdminRunner.SetPasswordAsync, NewPassword + "\n", AuthTestHost.Username);

        var userId = await host.UserIdAsync(AuthTestHost.Username);
        var hash = await PasswordHashAsync(host, userId);
        Assert.Equal(0, result.ExitCode);
        AssertNoSecrets(result, NewPassword, hash);
        Assert.Equal(disabledValue, await host.ScalarAsync($"SELECT {column} FROM users"));
        Assert.Equal(PasswordVerificationResult.Success, new PasswordLogic().Verify(new User { Passwordhash = hash }, NewPassword));
        using var client = host.CreateClient();
        using var login = await AuthTestHost.AttemptLoginAsync(client, AuthTestHost.Username, NewPassword);
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact]
    public async Task SetPassword_InvalidInputOrUnknownUser_ReturnsErrorAndWritesNothing()
    {
        await using var host = await AuthTestHost.CreateAsync();
        using var client = host.CreateClient();
        await AuthTestHost.LoginAsync(client);
        await host.ExecuteAsync("INSERT INTO loginlockouts (username, failedattempts, lastfailureat) VALUES ('demo.usuario', 1, now())");
        var userId = await host.UserIdAsync(AuthTestHost.Username);
        var originalHash = await PasswordHashAsync(host, userId);
        var validInput = NewPassword + "\n";
        var cases = new (string Username, string Input, string[]? Hidden, string Error)[]
        {
            ("desconocido", validInput, null, "Error: no existe ningún usuario con ese nombre."),
            (new string('a', 31), validInput, null, "Error: el nombre de usuario debe tener entre 1 y 30 caracteres."),
            ("demo\u0000usuario", validInput, null, "Error: el nombre de usuario no puede contener caracteres de control."),
            (AuthTestHost.Username, new string('x', 14) + "\n", null, "Error: la contraseña debe tener entre 15 y 128 caracteres."),
            (AuthTestHost.Username, new string('x', 129) + "\n", null, "Error: la contraseña debe tener entre 15 y 128 caracteres."),
            (AuthTestHost.Username, "", null, "Error: no se ha recibido ninguna contraseña."),
            (AuthTestHost.Username, "", [NewPassword, NewPassword + "x"], "Error: las contraseñas no coinciden.")
        };

        foreach (var (username, input, hidden, expectedError) in cases)
        {
            var hiddenInput = hidden is null ? null : new Queue<string>(hidden);
            var result = await RunAsync(host.ConnectionString, UserAdminRunner.SetPasswordAsync, input, username, hiddenInput is null ? null : hiddenInput.Dequeue);

            Assert.Equal(1, result.ExitCode);
            Assert.Equal(expectedError + Environment.NewLine, result.Error);
            AssertNoSecrets(result, NewPassword, originalHash);
            Assert.Equal(originalHash, await PasswordHashAsync(host, userId));
            Assert.Equal(0L, Convert.ToInt64(await host.ScalarAsync("SELECT COUNT(*) FROM sessions WHERE revokedat IS NOT NULL")));
            Assert.Equal(1L, Convert.ToInt64(await host.ScalarAsync("SELECT COUNT(*) FROM loginlockouts")));
        }
    }

    private static async Task<string> PasswordHashAsync(AuthTestHost host, int userId) =>
        Assert.IsType<string>(await host.ScalarAsync("SELECT passwordhash FROM users WHERE userid = @id", Id(userId)));

    private static NpgsqlParameter Id(int userId) => new("@id", userId);
}
