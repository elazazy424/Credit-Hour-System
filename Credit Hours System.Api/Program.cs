using CHS.BLL;
using CHS.BLL.Interfaces;
using CHS.BLL.Repositories;
using CHS.BLL.Services;
using CHS.DAL;
using Credit_Hours_System.Api.Extenstions;
using Credit_Hours_System.Api.Infrastructure;
using Credit_Hours_System.Api.Services;
using Microsoft.AspNetCore.OData;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.OData.ModelBuilder;
using Microsoft.OpenApi;
using Serilog;
using Serilog.Events;
using System.Security.Claims;
using System.Threading.RateLimiting;

namespace Credit_Hours_System.Api
{
    public class Program
    {
        public static async Task Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // OData model builder
            var odataBuilder = new ODataConventionModelBuilder();
            odataBuilder.EntitySet<LogDto>("Logs");

            // Serilog: console + daily rolling file
            Serilog.Log.Logger = new LoggerConfiguration()
                .MinimumLevel.Information()
                .WriteTo.Console()
                .WriteTo.File("Logs/log-.txt", rollingInterval: RollingInterval.Day)
                .CreateLogger();

            try
            {
                Serilog.Log.Information("Starting Credit Hours System API");

                builder.Host.UseSerilog();

                builder.Services.AddControllers()
                    .AddOData(options =>
                    {
                        options.Select().Filter().OrderBy().Expand().Count().SetMaxTop(100)
                               .AddRouteComponents("odata", odataBuilder.GetEdmModel());
                    });

                // Errors: one global handler, RFC 7807 ProblemDetails bodies
                builder.Services.AddProblemDetails();
                builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

                builder.Services.AddEndpointsApiExplorer();
                builder.Services.AddSwaggerGen(c =>
                {
                    c.SwaggerDoc("v1", new OpenApiInfo { Title = "CreditHours API", Version = "v1" });
                    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
                    {
                        Type = SecuritySchemeType.Http,
                        Scheme = "bearer",
                        BearerFormat = "JWT",
                        Description = "Paste the token from POST /api/Account/login"
                    });
                    c.AddSecurityRequirement(document => new OpenApiSecurityRequirement
                    {
                        [new OpenApiSecuritySchemeReference("Bearer", document)] = new List<string>()
                    });
                });

                // DB contexts
                builder.Services.AddDbContext<CreditHoursSystemContext>(options =>
                    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

                builder.Services.AddDbContext<CHS.DAL.Identity.CreditHoursSystemIdentityDbContext>(options =>
                    options.UseSqlServer(builder.Configuration.GetConnectionString("IdentityConnection")));

                // DI registrations
                builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
                builder.Services.AddScoped<IInstructorRepository, InstructorRepository>();
                builder.Services.AddScoped<IStudentRepository, StudentRepository>();
                builder.Services.AddIdentityServices(builder.Configuration);
                builder.Services.AddScoped<ITokenService, TokenService>();
                builder.Services.AddScoped<ILogsRepository, LogsRepository>();

                builder.Services.Configure<SmtpOptions>(builder.Configuration.GetSection("Smtp"));
                builder.Services.AddScoped<IEmailSender, SmtpEmailSender>();

                builder.Services.Configure<OpenAIOptions>(builder.Configuration.GetSection("OpenAI"));
                builder.Services.AddHttpClient<ChatBotService>(client => client.Timeout = TimeSpan.FromSeconds(30));

                // CORS: only the origins listed in Cors:AllowedOrigins. In Development, any origin if none are listed.
                var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
                builder.Services.AddCors(options =>
                {
                    options.AddDefaultPolicy(policy =>
                    {
                        if (allowedOrigins.Length > 0)
                            policy.WithOrigins(allowedOrigins);
                        else if (builder.Environment.IsDevelopment())
                            policy.AllowAnyOrigin();

                        policy.AllowAnyMethod().AllowAnyHeader();
                    });
                });

                // Rate limits: login/register/reset per IP, chatbot per user
                builder.Services.AddRateLimiter(options =>
                {
                    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                    options.AddPolicy(RateLimitPolicies.Auth, httpContext =>
                        RateLimitPartition.GetFixedWindowLimiter(
                            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                            _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
                    options.AddPolicy(RateLimitPolicies.ChatBot, httpContext =>
                        RateLimitPartition.GetFixedWindowLimiter(
                            httpContext.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                            _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
                });

                var app = builder.Build();

                try
                {
                    await IdentitySeeder.SeedAsync(app.Services, app.Configuration, app.Logger);
                }
                catch (Exception ex)
                {
                    // Don't stop the API if the identity database is unreachable at startup.
                    app.Logger.LogError(ex, "Seeding roles/admin failed. Check the IdentityConnection connection string.");
                }

                app.UseExceptionHandler();

                // Serilog request logging (console/file)
                app.UseSerilogRequestLogging(options =>
                {
                    options.MessageTemplate = "HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0000}ms";
                    options.GetLevel = (httpContext, elapsed, ex) =>
                        ex != null || httpContext.Response.StatusCode > 499
                            ? LogEventLevel.Error
                            : LogEventLevel.Information;

                    options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
                    {
                        diagnosticContext.Set("RequestHost", httpContext.Request.Host.Value);
                        diagnosticContext.Set("RequestScheme", httpContext.Request.Scheme);
                        diagnosticContext.Set("RemoteIP", httpContext.Connection.RemoteIpAddress);
                        diagnosticContext.Set("UserAgent", httpContext.Request.Headers.UserAgent.FirstOrDefault());

                        if (httpContext.User?.Identity?.IsAuthenticated == true)
                        {
                            diagnosticContext.Set("UserId", httpContext.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? httpContext.User.Identity.Name);
                        }
                    };
                });

                // Swagger only in Development (or when Swagger:Enabled is true)
                if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Swagger:Enabled"))
                {
                    app.UseSwagger();
                    app.UseSwaggerUI(c =>
                    {
                        c.SwaggerEndpoint("/swagger/v1/swagger.json", "CreditHours API V1");
                        c.RoutePrefix = "swagger";
                    });
                }

                if (!app.Environment.IsDevelopment())
                {
                    app.UseHsts();
                }

                app.UseStaticFiles();
                app.UseCors();

                app.UseAuthentication();

                // Custom middleware that logs every request to the Logs table (after authentication so the user is known)
                app.UseMiddleware<RequestResponseLoggingMiddleware>();

                app.UseAuthorization();
                app.UseRateLimiter();

                app.MapControllers();

                Serilog.Log.Information("Credit Hours System API started successfully");
                await app.RunAsync();
            }
            catch (Exception ex) when (ex is not HostAbortedException)
            {
                Serilog.Log.Fatal(ex, "Application terminated unexpectedly");
            }
            finally
            {
                Serilog.Log.CloseAndFlush();
            }
        }
    }
}
