using FluentValidation;
using FluentValidation.AspNetCore;
using global::Hangfire;
using EmsPortal.Api.Filters;
using EmsPortal.Api.Hangfire;
using EmsPortal.Api.Logging;
using EmsPortal.Api.Middleware;
using EmsPortal.Api.OpenApi;
using EmsPortal.Api.RateLimiting;
using EmsPortal.Api.Security;
using EmsPortal.Api.Tenancy;
using Scalar.AspNetCore;
using EmsPortal.Application;
using EmsPortal.Application.Abstractions.Tenancy;
using EmsPortal.Infrastructure;
using EmsPortal.Infrastructure.Hangfire;
using EmsPortal.Infrastructure.Logging;
using EmsPortal.Infrastructure.Persistence;
using EmsPortal.Shared.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Serilog;

// Secrets such as the Microsoft sign-in keys live in a .env file: beside the project under Visual Studio /
// `dotnet run`, beside EmsPortal.Api.dll on a server. Its lines become environment variables before
// configuration is built, so `Authentication__Microsoft__ClientId=…` sets Authentication:Microsoft:ClientId.
var dotEnvPath = DotEnv.Load(Directory.GetCurrentDirectory(), AppContext.BaseDirectory);

var builder = WebApplication.CreateBuilder(args);

// Structured logging to SQL Server, enriched with correlation ID, service, environment.
builder.Host.UseSerilog((context, services, loggerConfiguration) =>
    SerilogConfigurator.Configure(
        loggerConfiguration,
        context.Configuration,
        "EmsPortal.Api",
        context.HostingEnvironment.EnvironmentName,
        new TenantLogEnricher(services.GetRequiredService<IHttpContextAccessor>())));

// API host services.
builder.Services.AddControllers(options =>
{
    options.Filters.Add<ValidationActionFilter>();
    // Every page and limit query value lands inside Limits:Paging before any action reads it.
    options.Filters.Add<PagingClampFilter>();
    // "REMS" in a response message is said as the tenant's site name.
    options.Filters.Add<SiteWordingResultFilter>();
});
builder.Services.Configure<Microsoft.AspNetCore.Mvc.ApiBehaviorOptions>(
    options => options.SuppressModelStateInvalidFilter = true);

// FluentValidation: auto-validate request DTOs into ModelState, which the
// ValidationActionFilter then turns into the ApiResponseFactory.ValidationError envelope.
builder.Services.AddFluentValidationAutoValidation();
builder.Services.AddValidatorsFromAssembly(typeof(Program).Assembly);

builder.Services.AddEmsPortalOpenApi();

// Authentication (JWT + API key), the AnyOf composite scheme, and RBAC policies.
builder.Services.AddEmsPortalAuthentication(builder.Configuration);

// Hangfire storage for the dashboard and the enqueue side, plus (unless Hangfire:ServerEnabled is off) the
// server that runs the queued and recurring jobs, so one publish of the API carries everything.
builder.Services.AddEmsPortalHangfireDashboard(builder.Configuration);
if (HangfireServerExtensions.ServerEnabled(builder.Configuration))
{
    builder.Services.AddEmsPortalHangfireServer(builder.Configuration);
}

// Clean Architecture composition root.
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

// File uploads: one local-disk store for every module, plus the resolver that names the folder a
// record owns in the tree (media-uploads/{tenant}/{EntityType}/{recordKey}/{purpose}/).
builder.Services.AddScoped<EmsPortal.Application.Abstractions.Storage.IFileStorage, EmsPortal.Api.Storage.LocalFileStorage>();
builder.Services.AddScoped<EmsPortal.Api.Storage.IUploadRecordKeyResolver, EmsPortal.Api.Storage.UploadRecordKeyResolver>();

// Dashboard (WO-72): short-lived in-process cache (singleton) + scoped read-model aggregator.
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<EmsPortal.Api.Dashboard.IDashboardCacheService, EmsPortal.Api.Dashboard.DashboardCacheService>();
builder.Services.AddScoped<EmsPortal.Api.Dashboard.IDashboardQueryService, EmsPortal.Api.Dashboard.DashboardQueryService>();
// STATIC-APPROVAL-POLICY
builder.Services.AddScoped<EmsPortal.Api.Approval.IRemsApprovalPolicy, EmsPortal.Api.Approval.RemsApprovalPolicy>();
builder.Services.AddScoped<EmsPortal.Api.Rems.RemsClientIntake>();
builder.Services.AddScoped<EmsPortal.Api.Rems.RemsIntakeSubmission>();

// CORS for the browser SPA (WEB/). Cors:AllowedOrigins in appsettings.json is the one list, edited on the
// server after a publish (a restart applies it). A trailing slash is the usual hand-editing slip, so it is forgiven.
const string SpaCorsPolicy = "SpaCors";
var allowedOrigins = (builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
    .Select(origin => origin.Trim().TrimEnd('/'))
    .Where(origin => origin.Length > 0)
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToArray();
builder.Services.AddCors(options =>
    options.AddPolicy(SpaCorsPolicy, policy =>
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            // The one response header the SPA has to read: how long to wait after a 429.
            .WithExposedHeaders("Retry-After")));

// Rate limits, request timeouts and the body-size ceiling: Limits in appsettings.json, edited on the server like the origins.
builder.Services.AddEmsPortalRateLimiting(builder.Configuration);

// JSON is compressed here rather than by IIS, so it ships with the publish and needs no server feature.
builder.Services.AddResponseCompression(options => options.EnableForHttps = true);

var app = builder.Build();

if (dotEnvPath is not null)
{
    app.Logger.LogInformation("Loaded environment overrides from {DotEnvPath}", dotEnvPath);
}

// Said at startup because an origin missing from the list only ever shows as a CORS error in a browser console.
if (allowedOrigins.Length == 0)
{
    app.Logger.LogWarning("Cors:AllowedOrigins is empty: no browser origin can call this API");
}
else
{
    app.Logger.LogInformation("CORS allows browser origins {Origins}", string.Join(", ", allowedOrigins));
}

app.Logger.LogInformation("Limits in force: {Limits}", app.Services.GetRequiredService<IOptions<LimitsOptions>>().Value.Describe());

// The Integration API owns the application schema and applies EF Core migrations
// on startup. The Background Worker and MCP Server must not run migrations.
using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<EmsPortalDbContext>();
    dbContext.Database.Migrate();

    // Seed a bootstrap Super Admin on first run so the platform is usable out of the box.
    await EmsPortal.Api.Startup.BootstrapSeeder.SeedAsync(scope.ServiceProvider, builder.Configuration);
}

// OpenAPI spec (/openapi/v1.json) and the Scalar UI (/scalar/v1) are exposed only in
// Development and Staging.
if (app.Environment.IsDevelopment() || app.Environment.IsStaging())
{
    app.MapOpenApi();
    app.MapScalarApiReference(options => options.WithTitle("COP Portal API"));
}

// Outermost, so error bodies are compressed too.
app.UseResponseCompression();

// Correlation ID is established first so every downstream log entry — and the 500 error body — carries it.
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseMiddleware<RequestResponseLoggingMiddleware>();

// CORS runs before authentication so preflight OPTIONS requests succeed.
app.UseCors(SpaCorsPolicy);

app.UseAuthentication();

// After authentication, so a signed-in caller is counted as themselves rather than as their address.
app.UseEmsPortalRateLimiting();

app.UseAuthorization();

// Resolve the active tenant from the authenticated JWT and populate ITenantContext.
app.UseMiddleware<TenantResolutionMiddleware>();

// Propagate the active tenant into Hangfire job payloads at enqueue time, and restore it when a job runs here.
var httpContextAccessor = app.Services.GetRequiredService<IHttpContextAccessor>();
GlobalJobFilters.Filters.Add(new TenantHangfireJobFilter(() =>
{
    var tenant = httpContextAccessor.HttpContext?.RequestServices.GetService<ITenantContext>();
    return tenant?.IsResolved == true
        ? new TenantSnapshot(tenant.TenantId, tenant.TenantIdentifier)
        : (TenantSnapshot?)null;
}));

// Hangfire dashboard at /hangfire, gated by the TenantAdminOrAbove policy.
app.UseEmsPortalHangfireDashboard(builder.Configuration);

// Controllers are delivered in later phases; routing is wired here.
app.MapControllers();

app.Run();

/// <summary>Exposed so the integration test host (WebApplicationFactory&lt;Program&gt;) can bootstrap the app.</summary>
public partial class Program;
