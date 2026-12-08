using Npgsql;
using SkinHolderAPI.Application.Users;
using SkinHolderAPI.Tests.Auth;
using System.Net;
using static SkinHolderAPI.Tests.Users.UserAdminCli;

namespace SkinHolderAPI.Tests.Users;

public class UserAdminSecurityTests
{
    private const string ProcessPassword = "contrasena ascii de prueba";
    private const string DuplicateError = "Error: ya existe un usuario con ese nombre.";
    private const string ControlError = "Error: el nombre de usuario no puede contener caracteres de control.";

    [Fact]
    public async Task CreateUser_HostileUnicodeNames_AreTrimmedRejectedOrDuplicated()
    {
        await using var host = await AuthTestHost.CreateAsync();
        var cases = new (string Username, string Error)[]
        {
            ("ｄｅｍｏ．ｕｓｕａｒｉｏ", DuplicateError),
            ("De\u0301mo.Usua\u0301rio", DuplicateError),
            ("demo\u200B.usuario", DuplicateError),
            ("\u0085\u00A0demo.usuario\u3000", DuplicateError),
            ("demo\tusuario", ControlError),
            ("demo\nusuario", ControlError),
            ("demo\u007Fusuario", ControlError),
            ("demo\u0085usuario", ControlError)
        };

        foreach (var (username, expectedError) in cases)
        {
            var result = await RunAsync(host.ConnectionString, UserAdminRunner.CreateUserAsync, NewPassword + "\n", username);

            Assert.Equal((1, "", expectedError + Environment.NewLine), result.Values);
            Assert.Equal(1L, Convert.ToInt64(await host.ScalarAsync("SELECT COUNT(*) FROM users")));
        }
    }

    [Fact]
    public async Task CreateUser_ConcurrentEquivalentNames_CreatesOnlyOne()
    {
        await using var host = await AuthTestHost.CreateAsync();

        var results = await Task.WhenAll(
            RunAsync(host.ConnectionString, UserAdminRunner.CreateUserAsync, NewPassword + "\n", "Paralelo"),
            RunAsync(host.ConnectionString, UserAdminRunner.CreateUserAsync, NewPassword + "\n", "PARALÉLO"));

        Assert.Equal([0, 1], results.Select(result => result.ExitCode).Order());
        Assert.Equal(DuplicateError + Environment.NewLine, results.Single(result => result.ExitCode == 1).Error);
        Assert.Equal(1L, Convert.ToInt64(await host.ScalarAsync("SELECT COUNT(*) FROM users WHERE username = 'paralelo'")));
    }

    [Fact]
    public async Task SetPassword_RevokesExpiredUnrevokedSessionsAndClearsEquivalentLockoutKey()
    {
        await using var host = await AuthTestHost.CreateAsync();
        using var client = host.CreateClient();
        var expired = await AuthTestHost.LoginAsync(client);
        var loggedOut = await AuthTestHost.LoginAsync(client);
        await host.ExecuteAsync("UPDATE sessions SET expiresat = '2000-01-01' WHERE publicid = @id", new NpgsqlParameter("@id", expired.SessionId));
        await host.ExecuteAsync("UPDATE sessions SET revokedat = '2000-01-01', revokereason = 'logout' WHERE publicid = @id",
            new NpgsqlParameter("@id", loggedOut.SessionId));
        await host.ExecuteAsync("INSERT INTO loginlockouts (username, failedattempts, lockeduntil, lastfailureat) " +
            "VALUES ('de\u0301mo.usua\u0301rio', 9, now() + interval '1 hour', now())");

        var result = await RunAsync(host.ConnectionString, UserAdminRunner.SetPasswordAsync, NewPassword + "\n", "ｄｅｍｏ．ｕｓｕａｒｉｏ");

        Assert.Equal((0, $"Contraseña de demo.usuario restablecida y sesiones revocadas.{Environment.NewLine}", ""), result.Values);
        Assert.Equal("password_reset", await host.ScalarAsync("SELECT revokereason FROM sessions WHERE publicid = @id",
            new NpgsqlParameter("@id", expired.SessionId)));
        Assert.Equal("logout", await host.ScalarAsync("SELECT revokereason FROM sessions WHERE publicid = @id",
            new NpgsqlParameter("@id", loggedOut.SessionId)));
        Assert.Equal(0L, Convert.ToInt64(await host.ScalarAsync("SELECT COUNT(*) FROM loginlockouts")));
        using var login = await AuthTestHost.AttemptLoginAsync(client, "De\u0301mo.Usua\u0301rio", NewPassword);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task SetPassword_FailureAfterHashUpdate_RollsBackAndHidesErrorDetail()
    {
        await using var host = await AuthTestHost.CreateAsync();
        using var client = host.CreateClient();
        var session = await AuthTestHost.LoginAsync(client);
        await host.ExecuteAsync("INSERT INTO loginlockouts (username, failedattempts, lastfailureat) VALUES ('demo.usuario', 1, now())");
        var originalHash = await host.ScalarAsync("SELECT passwordhash FROM users");
        await AddFailingTriggerAsync(host, "BEFORE UPDATE ON sessions");

        var result = await RunAsync(WithErrorDetail(host.ConnectionString), UserAdminRunner.SetPasswordAsync, NewPassword + "\n",
            AuthTestHost.Username);

        Assert.Equal(originalHash, await host.ScalarAsync("SELECT passwordhash FROM users"));
        Assert.Equal(DBNull.Value, await host.ScalarAsync("SELECT revokedat FROM sessions WHERE publicid = @id",
            new NpgsqlParameter("@id", session.SessionId)));
        Assert.Equal(1L, Convert.ToInt64(await host.ScalarAsync("SELECT COUNT(*) FROM loginlockouts")));
        AssertNoSecrets(result, NewPassword);
        Assert.Equal((1, "", $"Error al restablecer la contraseña: P0001: fallo simulado{Environment.NewLine}"), result.Values);
    }

    [Fact]
    public async Task CreateUser_DatabaseFailure_ShowsSqlStateWithoutDetail()
    {
        await using var host = await AuthTestHost.CreateAsync();
        await AddFailingTriggerAsync(host, "AFTER INSERT ON users");

        var result = await RunAsync(WithErrorDetail(host.ConnectionString), UserAdminRunner.CreateUserAsync, NewPassword + "\n", "nuevo");

        Assert.Equal((1, "", $"Error al crear el usuario: P0001: fallo simulado{Environment.NewLine}"), result.Values);
        AssertNoSecrets(result, NewPassword);
        Assert.Equal(1L, Convert.ToInt64(await host.ScalarAsync("SELECT COUNT(*) FROM users")));
    }

    [Fact]
    public async Task Program_ProcessFailureAndSuccess_DoNotLeakPasswordHashOrErrorDetail()
    {
        await using var host = await AuthTestHost.CreateAsync();
        await AddFailingTriggerAsync(host, "AFTER INSERT ON users");
        var connectionString = WithErrorDetail(host.ConnectionString);

        var failed = await RunProcessAsync(connectionString, ProcessPassword + "\r\n", "create-user", "nuevo");
        var reset = await RunProcessAsync(connectionString, ProcessPassword + "\r\n", "set-password", AuthTestHost.Username);

        Assert.Equal(1, failed.ExitCode);
        Assert.Equal("", failed.Output);
        Assert.StartsWith("Error al crear el usuario: ", failed.Error);
        Assert.DoesNotContain(Environment.NewLine, failed.Error.TrimEnd());
        AssertNoSecrets(failed, ProcessPassword);
        AssertNoSecrets(reset, ProcessPassword);
        Assert.Equal(1L, Convert.ToInt64(await host.ScalarAsync("SELECT COUNT(*) FROM users")));
        Assert.Equal((0, $"Contraseña de demo.usuario restablecida y sesiones revocadas.{Environment.NewLine}", ""), reset.Values);
        using var client = host.CreateClient();
        await AuthTestHost.LoginAsync(client, ProcessPassword);
    }

    private static Task AddFailingTriggerAsync(AuthTestHost host, string timing) => host.ExecuteAsync(
        "CREATE FUNCTION fallo_simulado() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN " +
        "RAISE EXCEPTION 'fallo simulado' USING DETAIL = (SELECT string_agg(passwordhash, ',') FROM users); END $$; " +
        $"CREATE TRIGGER fallo_simulado {timing} FOR EACH ROW EXECUTE FUNCTION fallo_simulado();");

    private static string WithErrorDetail(string connectionString) =>
        new NpgsqlConnectionStringBuilder(connectionString) { IncludeErrorDetail = true }.ConnectionString;
}
