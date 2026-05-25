using System.IdentityModel.Tokens.Jwt;
using System.Text;
using CartPulse.Api.Data;
using CartPulse.Api.Data.Seed;
using CartPulse.Api.Filters;
using CartPulse.Api.Middleware;
using CartPulse.Api.Security;
using CartPulse.Api.Services.Audit;
using CartPulse.Api.Services.Auth;
using CartPulse.Api.Services.Canary;
using CartPulse.Api.Services.Confirmation;
using CartPulse.Api.Services.Coupons;
using CartPulse.Api.Services.Csv;
using CartPulse.Api.Services.Dashboard;
using CartPulse.Api.Services.Interventions;
using CartPulse.Api.Services.Merchandising;
using CartPulse.Api.Services.Notifications;
using CartPulse.Api.Services.Products;
using CartPulse.Api.Services.RateLimit;
using CartPulse.Api.Services.Recommendations;
using CartPulse.Api.Services.Reporting;
using CartPulse.Api.Services.Rules;
using CartPulse.Api.Services.Sessions;
using CartPulse.Api.Services.Users;
using CartPulse.Api.Services.Versioning;
using CartPulse.Api.Util;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

var builder = WebApplication.CreateBuilder(args);

// Fail-fast on missing/weak/placeholder secrets BEFORE any service is constructed.
// This prevents the application from booting in an insecure configuration.
SecretsValidator.Validate(builder.Configuration, builder.Environment);

const string CorsPolicyName = "CartPulseClientCors";

builder.Services.AddHttpContextAccessor();
builder.Services.AddControllers(opts =>
{
    opts.Filters.Add<AuditActionFilter>();
})
.AddJsonOptions(opts =>
{
    // Accept (and emit) enum values as their case-insensitive string names —
    // e.g. `"role": "Analyst"` rather than `"role": 2`. The OpenAPI surface
    // and every existing client (Blazor SPA, pytest API_tests) already use the
    // string form, so this aligns request binding with response serialization.
    opts.JsonSerializerOptions.Converters.Add(
        new System.Text.Json.Serialization.JsonStringEnumConverter(allowIntegerValues: true));
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "CartPulse API",
        Version = "v1",
        Description = "Self-hosted CartPulse Conversion Optimization Platform REST API."
    });
    var bearerScheme = new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Provide the JWT issued by /api/auth/login as: Bearer {token}"
    };
    options.AddSecurityDefinition("Bearer", bearerScheme);
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        [new OpenApiSecurityScheme
        {
            Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
        }] = Array.Empty<string>()
    });
});

builder.Services.AddSingleton<IFieldEncryptor, FieldEncryptor>();
builder.Services.AddSingleton<IPasswordHasher, PasswordHasher>();
builder.Services.AddSingleton<IJwtTokenService, JwtTokenService>();
builder.Services.AddSingleton<IAccountLockoutService, AccountLockoutService>();
builder.Services.AddSingleton<IMenuPermissionService, MenuPermissionService>();
builder.Services.AddSingleton<ITimeFormatter, TimeFormatter>();
builder.Services.AddSingleton<ISessionRateLimiter, SessionRateLimiter>();
builder.Services.AddSingleton<IConfirmationTokenService, ConfirmationTokenService>();
builder.Services.AddScoped<ICurrentUserAccessor, CurrentUserAccessor>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<IAuditLogger, AuditLogger>();
builder.Services.AddSingleton<IJsonDiffer, JsonDiffer>();
builder.Services.AddScoped<IConfigVersionService, ConfigVersionService>();
builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<IProductCsvImporter, ProductCsvImporter>();
builder.Services.AddSingleton<IFunnelStageClassifier, FunnelStageClassifier>();
builder.Services.AddScoped<ISessionService, SessionService>();
builder.Services.AddScoped<ISessionCsvImporter, SessionCsvImporter>();
builder.Services.AddScoped<IAbandonmentRuleService, AbandonmentRuleService>();
builder.Services.AddScoped<IAbandonmentRateCalculator, AbandonmentRateCalculator>();
builder.Services.AddScoped<IRuleEvaluator, RuleEvaluator>();
builder.Services.AddScoped<IDashboardQueryService, DashboardQueryService>();
builder.Services.AddScoped<IRecentAbandonmentMetric, RecentAbandonmentMetric>();
builder.Services.AddSingleton<IPopularityRanker, PopularityRanker>();
builder.Services.AddScoped<IRecommendationService, RecommendationService>();
builder.Services.AddScoped<ICampaignService, CampaignService>();
builder.Services.AddScoped<ISlotService, SlotService>();
builder.Services.AddScoped<IFlashSaleService, FlashSaleService>();
builder.Services.AddScoped<ITagSortService, TagSortService>();
builder.Services.AddSingleton<IVariantSelector, VariantSelector>();
builder.Services.AddScoped<ICooldownTracker, CooldownTracker>();
builder.Services.AddScoped<IInterventionService, InterventionService>();
builder.Services.AddScoped<ICouponEligibilityResolver, CouponEligibilityResolver>();
builder.Services.AddScoped<ICouponService, CouponService>();
builder.Services.AddScoped<ICanaryAssignmentService, CanaryAssignmentService>();
builder.Services.AddScoped<ICanaryEvaluator, CanaryEvaluator>();
builder.Services.AddHostedService<CanaryEvaluatorBackgroundService>();
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<IAlertScanner, AlertScanner>();
builder.Services.AddHostedService<AlertScannerBackgroundService>();
builder.Services.AddScoped<IChartRenderer, ChartRenderer>();
builder.Services.AddSingleton<IPdfDocumentBuilder, PdfDocumentBuilder>();
builder.Services.AddScoped<IReportExportService, ReportExportService>();
builder.Services.AddScoped<AuditActionFilter>();
builder.Services.AddSingleton<IAuthorizationMiddlewareResultHandler, AuditingAuthorizationMiddlewareResultHandler>();

var jwtSecret = builder.Configuration["Jwt:Secret"]
    ?? throw new InvalidOperationException("Jwt:Secret is not configured.");
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "CartPulse";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "CartPulseClient";

JwtSecurityTokenHandler.DefaultMapInboundClaims = false;

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.RequireHttpsMetadata = false;
        options.SaveToken = true;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = JwtRegisteredClaimNames.UniqueName,
            RoleClaimType = System.Security.Claims.ClaimTypes.Role
        };
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = context =>
            {
                var jti = context.Principal?.FindFirst(JwtRegisteredClaimNames.Jti)?.Value;
                if (!string.IsNullOrEmpty(jti))
                {
                    var revocation = context.HttpContext.RequestServices.GetRequiredService<IJwtTokenService>();
                    if (revocation.IsRevoked(jti))
                    {
                        context.Fail("Token has been revoked.");
                    }
                }
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();

var connectionString = builder.Configuration.GetConnectionString("Default");
var useSqlite = !string.IsNullOrWhiteSpace(connectionString)
    && connectionString.TrimStart().StartsWith("Data Source=", StringComparison.OrdinalIgnoreCase);

builder.Services.AddDbContext<AppDbContext>(options =>
{
    if (string.IsNullOrWhiteSpace(connectionString)) return;

    if (useSqlite)
    {
        options.UseSqlite(connectionString);
    }
    else
    {
        options.UseSqlServer(connectionString, sql =>
        {
            sql.MigrationsAssembly(typeof(AppDbContext).Assembly.GetName().Name);
        });
    }
});

var allowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>() ?? Array.Empty<string>();

builder.Services.AddCors(options =>
{
    options.AddPolicy(CorsPolicyName, policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins)
                  .AllowAnyHeader()
                  .AllowAnyMethod()
                  .AllowCredentials();
        }
        else
        {
            policy.AllowAnyHeader().AllowAnyMethod();
        }
    });
});

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/swagger/v1/swagger.json", "CartPulse API v1");
    options.RoutePrefix = "swagger";
});

// Order matters: UseBlazorFrameworkFiles MUST come before UseStaticFiles
// so that requests under /_framework/* are served by Blazor's own static
// file pipeline (which knows about .wasm / .dat / .br / .gz content types
// and pre-compressed responses). UseStaticFiles only knows the default
// MIME map and would 404 .dat files like icudt_EFIGS.dat, breaking the
// WASM bootstrap with an SRI-integrity-check failure in the browser.
app.UseBlazorFrameworkFiles();
app.UseDefaultFiles();
app.UseStaticFiles();

app.UseRouting();
app.UseCors(CorsPolicyName);

app.UseAuthentication();
app.UseMiddleware<RateLimitMiddleware>();
app.UseAuthorization();

app.MapControllers();

app.MapFallbackToFile("index.html");

await StartupTasks.ApplyMigrationsAndSeedAsync(app);

app.Run();

internal static class StartupTasks
{
    /// <summary>
    /// Runs migrations + seed at startup. By default any failure terminates the process,
    /// because a partially initialized database can cause silent data integrity issues.
    /// Set <c>Startup:FailOnDbInitError=false</c> ONLY for explicit non-production
    /// scenarios (e.g., a degraded health-check probe), and never for normal runtime.
    /// </summary>
    public static async Task ApplyMigrationsAndSeedAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var defaultAdminPassword = configuration["Auth:DefaultAdminPassword"];
        var defaultAnalystPassword = configuration["Auth:DefaultAnalystPassword"];
        var defaultAnalystUsername = configuration["Auth:DefaultAnalystUsername"];
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");
        var failOnError = configuration.GetValue<bool?>("Startup:FailOnDbInitError") ?? true;

        try
        {
            if (db.Database.IsRelational())
            {
                var providerName = db.Database.ProviderName ?? string.Empty;
                if (providerName.Contains("Sqlite", StringComparison.OrdinalIgnoreCase))
                {
                    await db.Database.EnsureCreatedAsync();
                }
                else
                {
                    await db.Database.MigrateAsync();
                }
            }
            await InitialSeed.RunAsync(
                db,
                hasher,
                defaultAdminPassword,
                defaultAnalystPassword,
                defaultAnalystUsername);

            var popularity = scope.ServiceProvider.GetRequiredService<IPopularityRanker>();
            await popularity.RecomputeAsync(default);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Database migration or seed failed. provider={Provider} failOnError={FailOnError}",
                db.Database.ProviderName,
                failOnError);

            if (failOnError)
            {
                // Re-throw so the host terminates rather than serving traffic with
                // an unmigrated / unseeded schema.
                throw new InvalidOperationException(
                    "Aborting startup: database migration or seed failed. "
                    + "Inspect the logs above for the underlying exception.",
                    ex);
            }
        }
    }
}

public partial class Program;
