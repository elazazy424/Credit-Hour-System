using Asp.Versioning;
using Azure.Identity;
using CHS.Api.Authorization;
using CHS.Api.Infrastructure;
using CHS.BLL;
using CHS.BLL.Common;
using CHS.BLL.Services;
using CHS.DAL;
using CHS.DAL.Entities;
using CHS.DAL.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.OData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OData.ModelBuilder;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Swashbuckle.AspNetCore.SwaggerGen;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
var configuration = builder.Configuration;

// Secrets from Azure Key Vault (managed identity in Azure, developer login locally). Names use "--" for ":".
if (configuration["KeyVault:Uri"] is { Length: > 0 } vaultUri)
    configuration.AddAzureKeyVault(new Uri(vaultUri), new DefaultAzureCredential());

builder.Host.UseSerilog((context, logger) => logger.ReadFrom.Configuration(context.Configuration).WriteTo.Console());

#region Data
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserAccessor, HttpCurrentUserAccessor>();
builder.Services.AddScoped<AuditSaveChangesInterceptor>();
if (!builder.Environment.IsEnvironment("Testing"))
{
    var connectionString = configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection is not set.");
    builder.Services.AddDbContext<AppDbContext>((sp, options) => options
        .UseSqlServer(connectionString, sql => sql.CommandTimeout(60))
        .AddInterceptors(sp.GetRequiredService<AuditSaveChangesInterceptor>()));
}

builder.Services.AddIdentityCore<AppUser>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.Password.RequiredLength = 8;
        options.Password.RequireNonAlphanumeric = false;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders();

builder.Services.AddBusinessServices(configuration);
#endregion

#region Authentication and authorization
var jwtOptions = configuration.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
using (var loggerFactory = LoggerFactory.Create(l => l.AddConsole()))
    builder.Services.AddSingleton(new JwtKeyRing(jwtOptions, builder.Environment, loggerFactory.CreateLogger("Jwt")));
builder.Services.AddSingleton<IAccessTokenFactory, JwtAccessTokenFactory>();

builder.Services.AddAuthentication(AuthSchemes.Local)
    .AddJwtBearer(AuthSchemes.Local, _ => { })
    .AddJwtBearer(AuthSchemes.Sso, options =>
    {
        // University identity provider. Without Sso:Authority every SSO token is rejected.
        options.MapInboundClaims = false;
        options.Authority = configuration["Sso:Authority"];
        options.Audience = configuration["Sso:Audience"];
        options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
        if (string.IsNullOrEmpty(options.Authority))
            options.TokenValidationParameters = new TokenValidationParameters { ValidateIssuerSigningKey = true, IssuerSigningKeys = [] };
    });

// Local tokens are validated with every key in the key ring, so keys can be rotated without signing everyone out.
builder.Services.AddOptions<JwtBearerOptions>(AuthSchemes.Local).Configure<JwtKeyRing>((options, keys) =>
{
    options.MapInboundClaims = false;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidIssuer = keys.Options.Issuer,
        ValidAudience = keys.Options.Audience,
        IssuerSigningKeys = keys.SecurityKeys,
        ValidateIssuerSigningKey = true,
        ValidateLifetime = true,
        ClockSkew = TimeSpan.FromSeconds(30),
        NameClaimType = AppClaimTypes.Name,
        RoleClaimType = AppClaimTypes.Role
    };
});

builder.Services.AddAuthorization(Policies.Add);
builder.Services.AddScoped<IAuthorizationHandler, StudentAccessHandler>();
builder.Services.AddScoped<IAuthorizationHandler, SectionAccessHandler>();
builder.Services.AddScoped<IAuthorizationHandler, EnrollmentAdvisorHandler>();
#endregion

#region MVC, OData, versioning, Swagger
var odata = new ODataConventionModelBuilder();
odata.EntitySet<RequestLog>("Logs");

builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
    .AddOData(o => o.Select().Filter().OrderBy().Count().SetMaxTop(1000).AddRouteComponents("odata", odata.GetEdmModel()));
builder.Services.AddRouting(o => o.LowercaseUrls = true);

builder.Services.AddApiVersioning(o =>
    {
        o.DefaultApiVersion = new ApiVersion(1, 0);
        o.ReportApiVersions = true;
        o.ApiVersionReader = new UrlSegmentApiVersionReader();
    })
    .AddMvc()
    .AddApiExplorer(o =>
    {
        o.GroupNameFormat = "'v'VVV";
        o.SubstituteApiVersionInUrl = true;
    });

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddTransient<IConfigureOptions<SwaggerGenOptions>, ConfigureSwaggerOptions>();
builder.Services.AddSwaggerGen();
#endregion

#region Cross-cutting
var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(o => o.AddDefaultPolicy(policy =>
{
    if (allowedOrigins.Length > 0)
        policy.WithOrigins(allowedOrigins);
    else if (builder.Environment.IsDevelopment())
        policy.AllowAnyOrigin();
    policy.AllowAnyMethod().AllowAnyHeader().WithExposedHeaders("api-supported-versions");
}));

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    static string UserOrIp(HttpContext c) => c.User.GetUserId() ?? c.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    options.AddPolicy(RateLimitPolicies.Auth, c => RateLimitPartition.GetFixedWindowLimiter(
        c.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = configuration.GetValue("RateLimits:AuthPerMinute", 20), Window = TimeSpan.FromMinutes(1) }));
    options.AddPolicy(RateLimitPolicies.ChatBot, c => RateLimitPartition.GetFixedWindowLimiter(UserOrIp(c),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
    options.AddPolicy(RateLimitPolicies.Registration, c => RateLimitPartition.GetTokenBucketLimiter(UserOrIp(c),
        _ => new TokenBucketRateLimiterOptions
        {
            TokenLimit = configuration.GetValue("RateLimits:EnrollBurst", 10),
            TokensPerPeriod = 1,
            ReplenishmentPeriod = TimeSpan.FromSeconds(2),
            QueueLimit = 0
        }));
});

builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database", tags: ["ready"]);

builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService(configuration["OpenTelemetry:ServiceName"] ?? "credit-hours-api"))
    .WithTracing(t => t.AddAspNetCoreInstrumentation(o => o.Filter = c => !c.Request.Path.StartsWithSegments("/health"))
        .AddHttpClientInstrumentation())
    .WithMetrics(m => m.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation());
if (!string.IsNullOrEmpty(configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
    builder.Services.AddOpenTelemetry().UseOtlpExporter();

builder.Services.AddSingleton<RequestLogQueue>();
builder.Services.AddHostedService<RequestLogWriter>();

builder.Services.Configure<SmtpOptions>(configuration.GetSection("Smtp"));
builder.Services.AddScoped<IEmailSender, SmtpEmailSender>();
builder.Services.Configure<OutboxOptions>(configuration.GetSection("Outbox"));
builder.Services.AddHttpClient(OutboxDispatcher.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddSingleton<OutboxDispatcher>();
if (configuration.GetValue("Outbox:Enabled", true))
    builder.Services.AddHostedService(sp => sp.GetRequiredService<OutboxDispatcher>());
if (configuration.GetValue("Jobs:ExpireIncompletes", true))
    builder.Services.AddHostedService<IncompleteExpiryJob>();

builder.Services.Configure<OpenAIOptions>(configuration.GetSection("OpenAI"));
builder.Services.AddHttpClient<ChatBotService>(c => c.Timeout = TimeSpan.FromSeconds(30));
#endregion

var app = builder.Build();

try
{
    await Seeder.RunAsync(app.Services, app.Configuration, app.Logger);
}
catch (Exception ex)
{
    // Keep the API up (health/ready reports the database) instead of crash-looping.
    app.Logger.LogError(ex, "Startup seeding failed. Check ConnectionStrings:DefaultConnection.");
}

if (configuration.GetValue<bool>("ForwardedHeaders:Enabled"))
    app.UseForwardedHeaders();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSecurityHeaders();

if (!app.Environment.IsDevelopment())
    app.UseHsts();
if (configuration.GetValue("Https:Redirect", true))
    app.UseHttpsRedirection();

if (app.Environment.IsDevelopment() || configuration.GetValue<bool>("Swagger:Enabled"))
{
    app.UseSwagger();
    app.UseSwaggerUI(ui =>
    {
        foreach (var description in app.DescribeApiVersions())
            ui.SwaggerEndpoint($"/swagger/{description.GroupName}/swagger.json", $"Credit Hours System API {description.GroupName}");
    });
}

app.UseCors();
app.UseAuthentication();
app.UseRateLimiter();
app.UseMiddleware<RequestLoggingMiddleware>();
app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") });

app.Run();

/// <summary>Entry point; public so integration tests can host the API with WebApplicationFactory.</summary>
public partial class Program { }
