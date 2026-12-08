using Mapster;
using MapsterMapper;
using SkinHolderAPI.Application.Auth;
using SkinHolderAPI.Application.Background;
using SkinHolderAPI.Application.Catalog;
using SkinHolderAPI.Application.Items;
using SkinHolderAPI.Application.Loggers;
using SkinHolderAPI.Application.Registros;
using SkinHolderAPI.Application.Stats;
using SkinHolderAPI.Application.UserItems;
using SkinHolderAPI.Application.Users;
using SkinHolderAPI.DataService.Auth;
using SkinHolderAPI.DataService.Catalog;
using SkinHolderAPI.DataService.Items;
using SkinHolderAPI.DataService.Log;
using SkinHolderAPI.DataService.Registros;
using SkinHolderAPI.DataService.Stats;
using SkinHolderAPI.DataService.UserItems;
using SkinHolderAPI.DataService.Users;
using System.Net;

namespace SkinHolderAPI.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<ILogDataService, LogDataService>();
        services.AddScoped<IUserDataService, UserDataService>();
        services.AddScoped<ISessionDataService, SessionDataService>();
        services.AddScoped<ILoginLockoutDataService, LoginLockoutDataService>();
        services.AddScoped<IItemsDataService, ItemsDataService>();
        services.AddScoped<IUserItemsDataService, UserItemsDataService>();
        services.AddScoped<IRegistrosDataService, RegistrosDataService>();
        services.AddScoped<IStatsDataService, StatsDataService>();

        services.AddScoped<ILogLogic, LogLogic>();
        services.AddScoped<IAuthLogic, AuthLogic>();
        services.AddScoped<LoginLockoutLogic>();
        services.AddScoped<ISessionLogic, SessionLogic>();
        services.AddScoped<IUserLogic, UserLogic>();
        services.AddScoped<IItemsLogic, ItemsLogic>();
        services.AddScoped<IUserItemsLogic, UserItemsLogic>();
        services.AddScoped<IRegistrosLogic, RegistrosLogic>();
        services.AddScoped<IStatsLogic, StatsLogic>();

        services.AddMemoryCache();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<PasswordLogic>();
        services.AddSingleton<JwtTokenLogic>();
        services.AddSingleton<SessionCache>();

        services.AddOptions<AuthOptions>()
            .Bind(configuration.GetSection("Auth"))
            .Validate(auth => auth.IsValid())
            .ValidateOnStart();
        services.Configure<TurnstileOptions>(configuration.GetSection("Turnstile"));
        services.AddOptions<MarketFees>()
            .BindConfiguration(nameof(MarketFees))
            .Validate(fees => fees.IsValid())
            .ValidateOnStart();
        services.AddHttpClient<TurnstileLogic>(client => client.Timeout = TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
            .RemoveAllLoggers();

        services.AddHostedService<AuthCleanupService>();
        services.AddHostedService<LogCleanupService>();

        var mapsterConfig = TypeAdapterConfig.GlobalSettings;
        mapsterConfig.Scan(typeof(DependencyInjection).Assembly);
        services.AddSingleton(mapsterConfig);
        services.AddSingleton<IMapper, ServiceMapper>();

        return services;
    }

    public static IServiceCollection AddCatalogImportServices(this IServiceCollection services)
    {
        services.AddScoped<IItemsDataService, ItemsDataService>();
        services.AddScoped<ICatalogImportLogic, CatalogImportLogic>();
        services.AddHttpClient<ICatalogSourceDataService, CatalogSourceDataService>(client => client.Timeout = TimeSpan.FromSeconds(60))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
            {
                AllowAutoRedirect = false,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Brotli | DecompressionMethods.Deflate
            })
            .RemoveAllLoggers();

        return services;
    }

    public static IServiceCollection AddUserAdminServices(this IServiceCollection services)
    {
        services.AddScoped<IUserDataService, UserDataService>();
        services.AddScoped<ISessionDataService, SessionDataService>();
        services.AddScoped<ILoginLockoutDataService, LoginLockoutDataService>();
        services.AddScoped<IUserAdminLogic, UserAdminLogic>();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<PasswordLogic>();

        return services;
    }
}
