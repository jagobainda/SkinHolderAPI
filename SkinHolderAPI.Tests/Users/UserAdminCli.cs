using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SkinHolderAPI.Application;
using SkinHolderAPI.Application.Users;
using SkinHolderAPI.DataService.Contexts;
using System.Diagnostics;

namespace SkinHolderAPI.Tests.Users;

internal static class UserAdminCli
{
    public const string NewPassword = "otra contraseña nueva y larga";

    private const string HashPrefix = "AQAAAA";

    public delegate Task<int> Command(IUserAdminLogic logic, string username, TextReader input, Func<string>? readHiddenLine,
        TextWriter output, TextWriter error, CancellationToken cancellationToken);

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public static async Task<CliResult> RunAsync(string connectionString, Command command, string input, string username,
        Func<string>? readHiddenLine = null)
    {
        var services = new ServiceCollection();
        services.AddDbContext<SkinHolderDbContext>(options => options.UseNpgsql(connectionString));
        services.AddUserAdminServices();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        using var reader = new StringReader(input);
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exitCode = await command(scope.ServiceProvider.GetRequiredService<IUserAdminLogic>(), username, reader, readHiddenLine, output, error,
            CancellationToken);
        return new CliResult(exitCode, output.ToString(), error.ToString());
    }

    public static async Task<CliResult> RunProcessAsync(string connectionString, string input, params string[] args)
    {
        var startInfo = new ProcessStartInfo("dotnet")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetTempPath()
        };
        startInfo.ArgumentList.Add(typeof(Program).Assembly.Location);
        foreach (var arg in args)
            startInfo.ArgumentList.Add(arg);
        startInfo.Environment["ASPNETCORE_ENVIRONMENT"] = "Testing";
        startInfo.Environment["ConnectionStrings__DefaultConnection"] = connectionString;

        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("No se pudo iniciar la CLI.");
        await process.StandardInput.WriteAsync(input);
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync(CancellationToken);
        var error = process.StandardError.ReadToEndAsync(CancellationToken);
        await process.WaitForExitAsync(CancellationToken);
        return new CliResult(process.ExitCode, await output, await error);
    }

    public static void AssertNoSecrets(CliResult result, string password, string? hash = null)
    {
        foreach (var text in new[] { result.Output, result.Error })
        {
            Assert.DoesNotContain(password, text);
            Assert.DoesNotContain(HashPrefix, text);
            if (hash is not null) Assert.DoesNotContain(hash, text);
        }
    }

    public sealed record CliResult(int ExitCode, string Output, string Error)
    {
        public (int, string, string) Values => (ExitCode, Output, Error);
    }
}
