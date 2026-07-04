using Asp.Versioning;
using Asp.Versioning.ApiExplorer;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using MiniRag.Api.Features.Documents.Services;
using MiniRag.Api.Features.Security.Services;
using MiniRag.Api.Hosting;
using MiniRag.Api.Hosting.HealthChecks;
using MiniRag.Core.Configuration;
using MiniRag.Core.Constants;
using MiniRag.Core.Features.Documents.Services;
using MiniRag.Core.Features.Search.Contracts;
using MiniRag.Core.Features.Search.Services;
using MiniRag.Core.Features.Security.Contracts;
using MiniRag.Infrastructure;
using MiniRag.Infrastructure.Common.Configuration;
using MiniRag.Infrastructure.Features.Tasks.Services;
using MiniRag.Infrastructure.Persistence;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddDockerSecrets();

var appSettings = builder.Configuration.GetSection(AppSettings.SectionName).Get<AppSettings>() ?? new AppSettings();

if (appSettings.Jwt.Key.Length < 32)
{
    throw new InvalidOperationException("MiniRag:Jwt:Key must be configured with at least 32 characters. Set it via configuration, an environment variable, or a Docker secret.");
}

builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

builder.Services.AddMiniRagInfrastructure(builder.Configuration);
builder.Services.AddMiniRagPublishBus();

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

builder.Services.AddHealthChecks()
    .AddCheck<PostgresHealthCheck>("postgres", tags: ["ready"])
    .AddCheck<RedisHealthCheck>("redis", tags: ["ready"]);

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
{
    if (appSettings.Api.CorsAllowedOrigins.Count > 0)
        policy.WithOrigins([.. appSettings.Api.CorsAllowedOrigins])
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
}));

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.User.Identity?.Name ?? context.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = appSettings.Api.RateLimit.PermitPerMinute,
                Window = TimeSpan.FromMinutes(1),
            }));

    options.AddPolicy("auth", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = appSettings.Api.RateLimit.AuthPermitPerMinute,
                Window = TimeSpan.FromMinutes(1),
            }));

    options.AddPolicy("llm", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.User.Identity?.Name ?? context.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = appSettings.Api.RateLimit.LlmPermitPerMinute,
                Window = TimeSpan.FromMinutes(1),
            }));
});

builder.Services.AddIdentityCore<IdentityUser>(options =>
    {
        options.Password.RequiredLength = 8;
        options.User.RequireUniqueEmail = false;
        options.SignIn.RequireConfirmedAccount = false;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<MiniRagDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<DocumentService>();
builder.Services.AddScoped<NlpQueryService>();
builder.Services.AddSingleton<AuthCookieWriter>();

builder.Services.AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = appSettings.Jwt.Issuer,
            ValidAudience = appSettings.Jwt.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(appSettings.Jwt.Key)),
            ClockSkew = TimeSpan.Zero,
            RoleClaimType = ClaimTypes.Role,
            NameClaimType = ClaimTypes.Name,
        };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                if (context.Request.Headers.ContainsKey("Authorization"))
                {
                    context.Fail("Authorization header is not accepted; authentication uses the AppAuth cookie.");
                    return Task.CompletedTask;
                }

                var token = context.Request.Cookies[AuthCookieWriter.AccessTokenCookie];
                if (!string.IsNullOrEmpty(token))
                {
                    context.Token = token;
                }

                return Task.CompletedTask;
            },
            OnChallenge = context =>
            {
                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/json";
                return context.Response.WriteAsync($"{{\"signal\":\"{ResponseSignal.Unauthorized}\"}}");
            },
            OnForbidden = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/json";
                return context.Response.WriteAsync($"{{\"signal\":\"{ResponseSignal.AccessDenied}\"}}");
            },
        };
    });

builder.Services.AddAntiforgery(options =>
{
    var crossSiteCookies = appSettings.Api.AllowCrossSiteCookies;
    options.Cookie.Name = "AspNetCore.Antiforgery.MiniRag";
    options.Cookie.SameSite = crossSiteCookies ? SameSiteMode.None : SameSiteMode.Lax;
    options.Cookie.SecurePolicy = crossSiteCookies || !builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.Always
        : CookieSecurePolicy.SameAsRequest;
    options.HeaderName = "X-CSRF-TOKEN";
});

builder.Services.AddAuthorization();
builder.Services.AddScoped<IClaimsTransformation, PermissionClaimsTransformation>();
builder.Services.AddScoped<IResourceAuthorizer, ResourceAuthorizer>();
builder.Services.AddSingleton<IAuthorizationHandler, ProjectAccessHandler>();
builder.Services.AddSingleton<IAuthorizationHandler, AssetAccessHandler>();
builder.Services.AddControllers();

builder.Services.AddApiVersioning(options =>
    {
        options.DefaultApiVersion = new ApiVersion(1, 0);
        options.AssumeDefaultVersionWhenUnspecified = true;
        options.ReportApiVersions = true;
        options.ApiVersionReader = new UrlSegmentApiVersionReader();
    })
    .AddMvc()
    .AddApiExplorer(options =>
    {
        options.GroupNameFormat = "'v'VVV";
        options.SubstituteApiVersionInUrl = true;
    });

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.ConfigureOptions<ConfigureSwaggerOptions>();

var otlpEndpoint = builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]
    ?? Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT");

builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("MiniRag.Api"))
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddRuntimeInstrumentation()
        .AddMeter("MassTransit")
        .AddPrometheusExporter())
    .WithTracing(tracing =>
    {
        tracing.AddAspNetCoreInstrumentation();
        tracing.AddHttpClientInstrumentation();
        tracing.AddSource("MassTransit");
        if (!string.IsNullOrEmpty(otlpEndpoint))
        {
            tracing.AddOtlpExporter();
        }
    });

var app = builder.Build();

var settings = app.Services.GetRequiredService<AppSettings>();

var migrateOnly = args.Contains("migrate", StringComparer.OrdinalIgnoreCase);

if (migrateOnly || settings.Database.ApplyMigrationsOnStartup)
{
    using var migrationScope = app.Services.CreateScope();
    var dbFactory = migrationScope.ServiceProvider.GetRequiredService<IDbContextFactory<MiniRagDbContext>>();
    await using (var db = await dbFactory.CreateDbContextAsync())
    {
        await db.Database.MigrateAsync();
    }

    await IdentitySeeder.SeedAsync(migrationScope.ServiceProvider, builder.Configuration);
}

if (migrateOnly)
{
    return;
}

using (var scope = app.Services.CreateScope())
{
    var vectorDb = scope.ServiceProvider.GetRequiredService<IVectorDbProvider>();
    await vectorDb.ConnectAsync();
}

const string metricsPath = "/metrics-CHANGE-ME";

app.UseForwardedHeaders();

app.UseRequestTracing("/health", metricsPath);

app.UseExceptionHandler();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseSecurityHeaders();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        var provider = app.Services.GetRequiredService<IApiVersionDescriptionProvider>();
        foreach (var description in provider.ApiVersionDescriptions)
        {
            options.SwaggerEndpoint($"/swagger/{description.GroupName}/swagger.json", description.GroupName.ToUpperInvariant());
        }
    });
}

app.MapPrometheusScrapingEndpoint(metricsPath).DisableRateLimiting();

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).DisableRateLimiting();
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") }).DisableRateLimiting();

app.UseCors();

app.UseAuthentication();

app.UseCsrfProtection();

app.UseAuthorization();

app.UseRateLimiter();

app.MapControllers();
app.MapTusUploadEndpoint();
app.Run();
