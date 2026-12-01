using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using SkinHolderAPI.Application;
using SkinHolderAPI.Application.Auth;
using SkinHolderAPI.DataService.Contexts;
using SkinHolderAPI.Utils;
using System.Net;

namespace SkinHolderAPI;

public class Program
{
    public static void Main(string[] args)
    {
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
            options.UseMySQL(
                builder.Configuration.GetConnectionString("DefaultConnection")!));

        builder.Services.AddDbContext<SkinHolderLogDbContext>(options =>
            options.UseMySQL(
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

        if (app.Environment.IsDevelopment())
        {
            app.UseSwagger();
            app.UseSwaggerUI();
        }

        app.MapControllers();

        app.Run();
    }
}
