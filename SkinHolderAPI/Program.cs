using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using SkinHolderAPI.Application;
using SkinHolderAPI.Application.Auth;
using SkinHolderAPI.Application.Catalog;
using SkinHolderAPI.Application.Users;
using SkinHolderAPI.DataService.Contexts;
using SkinHolderAPI.Utils;
using System.IO.Compression;
using System.Net;
using System.Text;

namespace SkinHolderAPI;

public class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (IsCommand(args, "import-catalog"))
            return await RunImportCatalogAsync(args[1..]);
        if (IsCommand(args, "create-user"))
            return await RunUserAdminAsync(args, UserAdminRunner.CreateUserAsync);
        if (IsCommand(args, "set-password"))
            return await RunUserAdminAsync(args, UserAdminRunner.SetPasswordAsync);

        var builder = WebApplication.CreateBuilder(args);

        builder.Services.AddControllersWithViews().ConfigureApiBehaviorOptions(options =>
        {
            var defaultFactory = options.InvalidModelStateResponseFactory;
            options.InvalidModelStateResponseFactory = context =>
                context.RouteData.Values["controller"] is "Auth" or "UserSettings"
                ? AuthHttp.AuthValidationProblem("body", "El cuerpo de la petición contiene campos no válidos.")
                : defaultFactory(context);
        });
        builder.Services.AddProblemDetails();
        builder.Services.AddResponseCompression(options =>
        {
            options.EnableForHttps = true;
            options.Providers.Add<GzipCompressionProvider>();
            options.Providers.Add<BrotliCompressionProvider>();
            options.MimeTypes = ResponseCompressionDefaults.MimeTypes;
        });
        builder.Services.Configure<BrotliCompressionProviderOptions>(options => options.Level = CompressionLevel.Optimal);
        builder.Services.Configure<GzipCompressionProviderOptions>(options => options.Level = CompressionLevel.Optimal);
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen(options =>
        {
            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT"
            });
            options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", document)] = []
            });
            options.OperationFilter<SwaggerOperationFilter>();
            options.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, $"{typeof(Program).Assembly.GetName().Name}.xml"));
        });

        builder.Services.AddDbContext<SkinHolderDbContext>(options =>
            options.UseNpgsql(
                builder.Configuration.GetConnectionString("DefaultConnection")!));

        builder.Services.AddDbContext<SkinHolderLogDbContext>(options =>
            options.UseNpgsql(
                builder.Configuration.GetConnectionString("LogConnection")!));

        builder.Services.AddApplicationServices(builder.Configuration);

        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;

            foreach (var address in builder.Configuration.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? [])
                options.KnownProxies.Add(IPAddress.Parse(address));

            foreach (var network in builder.Configuration.GetSection("ReverseProxy:KnownIPNetworks").Get<string[]>() ?? [])
                options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
        });

        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<JwtTokenLogic>((options, tokens) =>
            {
                options.MapInboundClaims = false;
                options.SaveToken = false;
                options.IncludeErrorDetails = false;
                options.TokenValidationParameters = tokens.ValidationParameters;
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        if (context.Principal is not { } principal || !principal.TryGetUserId(out var userId) ||
                            !principal.TryGetSessionId(out var sessionId) ||
                            !await context.HttpContext.RequestServices.GetRequiredService<ISessionLogic>()
                                .IsValidAsync(userId, sessionId, context.HttpContext.RequestAborted))
                            context.Fail("Sesión no válida.");
                    }
                };
            });
        builder.Services.AddAuthorization();
        builder.Services.AddRateLimiter(options => RateLimitPolicies.Configure(options, builder.Configuration));
        builder.Services.AddOptions<RateLimiterOptions>().ValidateOnStart();

        var app = builder.Build();
        _ = app.Services.GetRequiredService<JwtTokenLogic>();

        app.UseForwardedHeaders();
        app.UseExceptionHandler();
        app.UseRouting();
        app.UseAuthentication();
        app.UseRateLimiter();
        app.UseAuthorization();
        app.UseWhen(
            context => HttpMethods.IsGet(context.Request.Method) &&
                       string.Equals(context.Request.Path.Value?.TrimEnd('/'), "/items", StringComparison.OrdinalIgnoreCase),
            branch => branch.UseResponseCompression());

        if (app.Environment.IsDevelopment())
        {
            app.UseSwagger();
            app.UseSwaggerUI();
        }

        app.MapControllers();

        await app.RunAsync();
        return 0;
    }

    private static async Task<int> RunImportCatalogAsync(string[] commandArgs)
    {
        if (commandArgs.Length > 1)
        {
            await Console.Error.WriteLineAsync("Uso: dotnet SkinHolderAPI.dll import-catalog [<ruta-o-url>]");
            return 1;
        }

        var primarySource = commandArgs.Length == 1 ? commandArgs[0] : null;
        return await RunCliAsync(services => services.AddCatalogImportServices(), provider =>
            CatalogImportRunner.RunAsync(provider.GetRequiredService<ICatalogImportLogic>(), primarySource, null, Console.Out, Console.Error));
    }

    private static async Task<int> RunUserAdminAsync(string[] args,
        Func<IUserAdminLogic, string, TextReader, Func<string>?, TextWriter, TextWriter, CancellationToken, Task<int>> run)
    {
        if (args.Length != 2)
        {
            await Console.Error.WriteLineAsync($"Uso: dotnet SkinHolderAPI.dll {args[0].ToLowerInvariant()} <usuario>");
            return 1;
        }

        return await RunCliAsync(services => services.AddUserAdminServices(), provider => run(provider.GetRequiredService<IUserAdminLogic>(),
            args[1], Console.In, Console.IsInputRedirected ? null : ReadHiddenLine, Console.Out, Console.Error, CancellationToken.None));
    }

    private static async Task<int> RunCliAsync(Action<IServiceCollection> addServices, Func<IServiceProvider, Task<int>> run)
    {
        var environmentName = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
            ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT");
        var currentDirectory = Directory.GetCurrentDirectory();
        var contentRoot = File.Exists(Path.Combine(currentDirectory, "appsettings.json"))
            ? currentDirectory
            : AppContext.BaseDirectory;

        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = [],
            EnvironmentName = environmentName,
            ContentRootPath = contentRoot
        });
        builder.Logging.ClearProviders();

        var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            await Console.Error.WriteLineAsync("Error: ConnectionStrings:DefaultConnection no está configurada.");
            return 1;
        }

        builder.Services.AddDbContext<SkinHolderDbContext>(options => options.UseNpgsql(connectionString));
        addServices(builder.Services);

        using var host = builder.Build();
        await using var scope = host.Services.CreateAsyncScope();
        return await run(scope.ServiceProvider);
    }

    private static string ReadHiddenLine()
    {
        var line = new StringBuilder();
        for (var key = Console.ReadKey(intercept: true); key.Key != ConsoleKey.Enter; key = Console.ReadKey(intercept: true))
        {
            if (key.Key == ConsoleKey.Backspace && line.Length > 0)
                line.Length--;
            else if (!char.IsControl(key.KeyChar))
                line.Append(key.KeyChar);
        }

        return line.ToString();
    }

    private static bool IsCommand(string[] args, string command) =>
        args.Length > 0 && string.Equals(args[0], command, StringComparison.OrdinalIgnoreCase);
}
