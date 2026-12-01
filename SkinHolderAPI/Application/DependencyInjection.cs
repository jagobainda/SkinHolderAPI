using Mapster;
using MapsterMapper;
using SkinHolderAPI.Application.Apis;
using SkinHolderAPI.Application.Auth;
using SkinHolderAPI.Application.Background;
using SkinHolderAPI.Application.ItemPrecio;
using SkinHolderAPI.Application.Items;
using SkinHolderAPI.Application.Loggers;
using SkinHolderAPI.Application.Registros;
using SkinHolderAPI.Application.Stats;
using SkinHolderAPI.Application.UserItems;
using SkinHolderAPI.Application.Users;
using SkinHolderAPI.DataService.Apis;
using SkinHolderAPI.DataService.Auth;
using SkinHolderAPI.DataService.ItemPrecio;
using SkinHolderAPI.DataService.Items;
using SkinHolderAPI.DataService.Log;
using SkinHolderAPI.DataService.Registros;
using SkinHolderAPI.DataService.Stats;
using SkinHolderAPI.DataService.UserItems;
using SkinHolderAPI.DataService.Users;

namespace SkinHolderAPI.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services, IConfiguration configuration)
    {
        // DataServives
        services.AddScoped<ILogDataService, LogDataService>();
        services.AddScoped<IUserDataService, UserDataService>();
        services.AddScoped<ISessionDataService, SessionDataService>();
        services.AddScoped<ILoginLockoutDataService, LoginLockoutDataService>();
        services.AddScoped<IApiQueryDataService, ApiQueryDataService>();
        services.AddScoped<IItemsDataService, ItemsDataService>();
        services.AddScoped<IUserItemsDataService, UserItemsDataService>();
        services.AddScoped<IRegistrosDataService, RegistrosDataService>();
        services.AddScoped<IItemPrecioDataService, ItemPrecioDataService>();
        services.AddScoped<IStatsDataService, StatsDataService>();

        // BusinessLogics
        services.AddScoped<ILogLogic, LogLogic>();
        services.AddScoped<IAuthLogic, AuthLogic>();
        services.AddScoped<LoginLockoutLogic>();
        services.AddScoped<ISessionLogic, SessionLogic>();
        services.AddScoped<IUserLogic, UserLogic>();
        services.AddScoped<IApiQueryLogic, ApiQueryLogic>();
        services.AddScoped<IItemsLogic, ItemsLogic>();
        services.AddScoped<IUserItemsLogic, UserItemsLogic>();
        services.AddScoped<IRegistrosLogic, RegistrosLogic>();
        services.AddScoped<IItemPrecioLogic, ItemPrecioLogic>();
        services.AddScoped<IStatsLogic, StatsLogic>();

        // Singletons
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

        // Background Services
        services.AddHostedService<LegacyPasswordMigrationService>();
        services.AddHostedService<AuthCleanupService>();
        services.AddHostedService<LogCleanupService>();

        // Mapper
        var mapsterConfig = TypeAdapterConfig.GlobalSettings;
        mapsterConfig.Scan(typeof(DependencyInjection).Assembly);
        services.AddSingleton(mapsterConfig);
        services.AddSingleton<IMapper, ServiceMapper>();

        return services;
    }
}
