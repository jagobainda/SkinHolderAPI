using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using SkinHolderAPI.Application.Auth;
using SkinHolderAPI.DTOs.Auth;
using SkinHolderAPI.Models;
using SkinHolderAPI.Utils;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace SkinHolderAPI.Tests.Auth;

internal sealed class AuthTestHost : IAsyncDisposable
{
    public const string Username = "demo.usuario";
    public const string Password = "una contraseña de prueba";

    private static readonly PasswordLogic Passwords = new();
    private readonly string _serverConnection;
    private readonly string _database = $"sh_auth_test_{Guid.NewGuid():N}";
    private readonly string _logDatabase = $"sh_log_test_{Guid.NewGuid():N}";
    private readonly Factory _factory;

    private AuthTestHost(NpgsqlConnectionStringBuilder settings, Dictionary<string, string?> overrides, string environment,
        bool useKestrel, Func<HttpMessageHandler>? turnstileHandler)
    {
        _serverConnection = new NpgsqlConnectionStringBuilder(settings.ConnectionString) { Database = "postgres" }.ConnectionString;
        ConnectionString = WithDatabase(_database);
        var logConnectionString = WithDatabase(_logDatabase);
        overrides["ConnectionStrings:DefaultConnection"] = ConnectionString;
        overrides["ConnectionStrings:LogConnection"] = logConnectionString;
        overrides["Jwt:SigningKey"] = Convert.ToBase64String(SigningKey.Key);
        overrides["Logging:LogLevel:Default"] = "Warning";
        _factory = new Factory(overrides, Clock, environment, turnstileHandler);
        if (useKestrel) _factory.UseKestrel(options => options.Listen(IPAddress.Loopback, 0));
    }

    public string ConnectionString { get; }

    public TestClock Clock { get; } = new();

    public SymmetricSecurityKey SigningKey { get; } = new(RandomNumberGenerator.GetBytes(64));

    public HttpClient CreateClient() => _factory.CreateClient();

    public async Task<HttpClient> LoginAsync(string username)
    {
        var client = CreateClient();
        try
        {
            var tokens = await LoginAsync(client, username: username);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    public static async Task<TokenResponse> LoginAsync(HttpClient client, string password = Password, string username = Username,
        string clientType = "desktop")
    {
        using var response = await AttemptLoginAsync(client, username, password, clientType);
        return await ReadAsync<TokenResponse>(response);
    }

    public static Task<HttpResponseMessage> AttemptLoginAsync(HttpClient client, string username, string password, string clientType = "desktop") =>
        client.PostAsJsonAsync("/auth/login", new { username, password, client = clientType, deviceName = "Integration test" },
            TestContext.Current.CancellationToken);

    public static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<T>(TestContext.Current.CancellationToken);
        return Assert.IsType<T>(result);
    }

    public static void AssertMadridWallTimeInUtcRange(DateTime wallTime, DateTime beforeUtc, DateTime afterUtc)
    {
        wallTime = DateTime.SpecifyKind(wallTime, DateTimeKind.Unspecified);
        Assert.False(SpainTime.Zone.IsInvalidTime(wallTime));
        var offsets = SpainTime.Zone.IsAmbiguousTime(wallTime)
            ? SpainTime.Zone.GetAmbiguousTimeOffsets(wallTime)
            : [SpainTime.Zone.GetUtcOffset(wallTime)];
        var earliestUtc = beforeUtc.AddSeconds(-1);
        var latestUtc = afterUtc.AddSeconds(1);
        var possibleUtcTimes = offsets.Select(offset => new DateTimeOffset(wallTime, offset).UtcDateTime);
        Assert.Contains(possibleUtcTimes, utc => utc >= earliestUtc && utc <= latestUtc);
    }

    public static async Task<AuthTestHost> CreateAsync(Dictionary<string, string?>? overrides = null, string environment = "Testing",
        bool useKestrel = false, Func<HttpMessageHandler>? turnstileHandler = null)
    {
        var connectionString = Environment.GetEnvironmentVariable("SKINHOLDER_TEST_POSTGRES");
        if (string.IsNullOrWhiteSpace(connectionString)) Assert.Skip("SKINHOLDER_TEST_POSTGRES no está configurada.");

        var settings = new NpgsqlConnectionStringBuilder(connectionString);
        if (settings.Host is not ("127.0.0.1" or "::1" or "localhost") || !string.IsNullOrEmpty(settings.Database))
            throw new InvalidOperationException("SKINHOLDER_TEST_POSTGRES debe apuntar a PostgreSQL en loopback sin indicar base de datos.");

        var host = new AuthTestHost(settings, overrides ?? [], environment, useKestrel, turnstileHandler);
        try
        {
            await host.InitializeAsync(TestContext.Current.CancellationToken);
            return host;
        }
        catch
        {
            await host.DisposeAsync();
            throw;
        }
    }

    public Task<object?> ScalarAsync(string sql, params NpgsqlParameter[] parameters) =>
        WithCommandAsync(_database, sql, (command, cancellationToken) => command.ExecuteScalarAsync(cancellationToken), parameters);

    public Task<object?> LogScalarAsync(string sql, params NpgsqlParameter[] parameters) =>
        WithCommandAsync(_logDatabase, sql, (command, cancellationToken) => command.ExecuteScalarAsync(cancellationToken), parameters);

    public Task ExecuteAsync(string sql, params NpgsqlParameter[] parameters) =>
        WithCommandAsync(_database, sql, (command, cancellationToken) => command.ExecuteNonQueryAsync(cancellationToken), parameters);

    public Task AddUserAsync(string username) => ExecuteAsync(
        "INSERT INTO users (username, passwordhash, createdat) VALUES (@username, @hash, '2025-01-14 16:30:00');",
        new NpgsqlParameter("@username", username), new NpgsqlParameter("@hash", Passwords.Hash(new User { Username = username }, Password)));

    public async Task<int> UserIdAsync(string username) => Assert.IsType<int>(
        await ScalarAsync("SELECT userid FROM users WHERE username = @username", new NpgsqlParameter("@username", username)));

    private async Task<T> WithCommandAsync<T>(string database, string sql, Func<NpgsqlCommand, CancellationToken, Task<T>> execute,
        NpgsqlParameter[] parameters)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var connection = new NpgsqlConnection(WithDatabase(database));
        await connection.OpenAsync(cancellationToken);
        using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddRange(parameters);
        return await execute(command, cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await _factory.DisposeAsync();
        }
        finally
        {
            ClearPool(ConnectionString);
            ClearPool(WithDatabase(_logDatabase));
            foreach (var database in new[] { _database, _logDatabase })
                await ExecuteOnServerAsync($"DROP DATABASE IF EXISTS {database} WITH (FORCE)", CancellationToken.None);
        }
    }

    private async Task InitializeAsync(CancellationToken cancellationToken)
    {
        foreach (var (database, script) in new[] { (_database, "skinholderdb.sql"), (_logDatabase, "skinholderlog.sql") })
        {
            await ExecuteOnServerAsync($"CREATE DATABASE {database} ENCODING 'UTF8' TEMPLATE template0", cancellationToken);
            var sql = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, script), cancellationToken);
            await WithCommandAsync(database, sql, (command, token) => command.ExecuteNonQueryAsync(token), []);
        }

        await AddUserAsync(Username);
    }

    private async Task ExecuteOnServerAsync(string sql, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(_serverConnection);
        await connection.OpenAsync(cancellationToken);
        using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static void ClearPool(string connectionString)
    {
        using var connection = new NpgsqlConnection(connectionString);
        NpgsqlConnection.ClearPool(connection);
    }

    private string WithDatabase(string database) =>
        new NpgsqlConnectionStringBuilder(_serverConnection) { Database = database }.ConnectionString;

    internal sealed class TestClock : TimeProvider
    {
        private long _utcTicks = DateTimeOffset.UtcNow.UtcTicks;

        public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref _utcTicks), TimeSpan.Zero);

        public void Advance(TimeSpan duration) => Interlocked.Add(ref _utcTicks, duration.Ticks);
    }

    private sealed class Factory(Dictionary<string, string?> settings, TestClock clock, string environment,
        Func<HttpMessageHandler>? turnstileHandler) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(environment);
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(settings));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
                if (turnstileHandler is not null)
                    services.AddHttpClient<TurnstileLogic>().ConfigurePrimaryHttpMessageHandler(turnstileHandler);
            });
        }
    }
}
