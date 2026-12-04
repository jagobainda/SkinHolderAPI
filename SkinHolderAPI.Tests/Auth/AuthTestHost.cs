using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using MySql.Data.MySqlClient;
using SkinHolderAPI.Application.Auth;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace SkinHolderAPI.Tests.Auth;

internal sealed class AuthTestHost : IAsyncDisposable
{
    public const string Username = "demo.usuario";
    public const string Password = "una contraseña de prueba";

    private readonly string _serverConnection;
    private readonly string _database = $"sh_auth_test_{Guid.NewGuid():N}";
    private readonly string _logDatabase = $"sh_log_test_{Guid.NewGuid():N}";
    private readonly Factory _factory;

    private AuthTestHost(MySqlConnectionStringBuilder settings, Dictionary<string, string?> overrides, string environment,
        bool useKestrel, Func<HttpMessageHandler>? turnstileHandler)
    {
        _serverConnection = settings.ConnectionString;
        var connectionString = WithDatabase(_database);
        var logConnectionString = WithDatabase(_logDatabase);
        overrides["ConnectionStrings:DefaultConnection"] = connectionString;
        overrides["ConnectionStrings:LogConnection"] = logConnectionString;
        overrides["Jwt:SigningKey"] = Convert.ToBase64String(SigningKey.Key);
        overrides["Logging:LogLevel:Default"] = "Warning";
        _factory = new Factory(overrides, Clock, environment, turnstileHandler);
        if (useKestrel) _factory.UseKestrel(options => options.Listen(IPAddress.Loopback, 0));
    }

    public TestClock Clock { get; } = new();

    public SymmetricSecurityKey SigningKey { get; } = new(RandomNumberGenerator.GetBytes(64));

    public HttpClient CreateClient() => _factory.CreateClient();

    public static async Task<AuthTestHost> CreateAsync(Dictionary<string, string?>? overrides = null, string environment = "Testing",
        bool useKestrel = false, Func<HttpMessageHandler>? turnstileHandler = null)
    {
        var connectionString = Environment.GetEnvironmentVariable("SKINHOLDER_TEST_MYSQL");
        if (string.IsNullOrWhiteSpace(connectionString)) Assert.Skip("SKINHOLDER_TEST_MYSQL no está configurada.");

        var settings = new MySqlConnectionStringBuilder(connectionString) { Pooling = false };
        if (settings.Server is not ("127.0.0.1" or "::1" or "localhost") || !string.IsNullOrEmpty(settings.Database))
            throw new InvalidOperationException("SKINHOLDER_TEST_MYSQL debe apuntar a MySQL en loopback sin indicar base de datos.");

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

    public Task<object?> ScalarAsync(string sql, params MySqlParameter[] parameters) =>
        WithCommandAsync(sql, (command, cancellationToken) => command.ExecuteScalarAsync(cancellationToken), parameters);

    public Task ExecuteAsync(string sql, params MySqlParameter[] parameters) =>
        WithCommandAsync(sql, (command, cancellationToken) => command.ExecuteNonQueryAsync(cancellationToken), parameters);

    public Task AddUserAsync(string username) => WithCommandAsync(
        "INSERT INTO users (username, passwordhash, createdat) VALUES (@username, @hash, '2025-01-14 16:30:00');",
        (command, cancellationToken) => command.ExecuteNonQueryAsync(cancellationToken),
        [new MySqlParameter("@username", username), new MySqlParameter("@hash", Convert.ToHexString(SHA512.HashData(Encoding.UTF8.GetBytes(Password))))]);

    private async Task<T> WithCommandAsync<T>(string sql, Func<MySqlCommand, CancellationToken, Task<T>> execute,
        MySqlParameter[] parameters)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var connection = new MySqlConnection(WithDatabase(_database));
        await connection.OpenAsync(cancellationToken);
        using var command = new MySqlCommand(sql, connection);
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
            await using var connection = new MySqlConnection(_serverConnection);
            await connection.OpenAsync();
            using var command = new MySqlCommand($"DROP DATABASE IF EXISTS `{_database}`; DROP DATABASE IF EXISTS `{_logDatabase}`;", connection);
            await command.ExecuteNonQueryAsync();
        }
    }

    private async Task InitializeAsync(CancellationToken cancellationToken)
    {
        var scriptPath = Path.Combine(AppContext.BaseDirectory, "create_db_mysql.sql");
        var sql = (await File.ReadAllTextAsync(scriptPath, cancellationToken))
            .Replace("SkinHolderDB", _database, StringComparison.Ordinal)
            .Replace("SkinHolderLog", _logDatabase, StringComparison.Ordinal);

        await using var connection = new MySqlConnection(_serverConnection);
        await connection.OpenAsync(cancellationToken);
        await new MySqlScript(connection, sql).ExecuteAsync(cancellationToken);

        await AddUserAsync(Username);
    }

    private string WithDatabase(string database) =>
        new MySqlConnectionStringBuilder(_serverConnection) { Database = database }.ConnectionString;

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
