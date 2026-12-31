using System.Net;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Vispl.HRManagement.Api.Shared;
using Vispl.HRManagement.Composition.Shared;
using Vispl.HRManagement.DL.Shared;
using Vispl.HRManagement.Identity.Admin;

var builder = WebApplication.CreateBuilder(args);

var syncfusionLicenseKey = builder.Configuration["Syncfusion:LicenseKey"]
    ?? Environment.GetEnvironmentVariable("SYNCFUSION_LICENSE_KEY");

if (!string.IsNullOrWhiteSpace(syncfusionLicenseKey))
{
    Syncfusion.Licensing.SyncfusionLicenseProvider.RegisterLicense(syncfusionLicenseKey);
}

builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Logging.AddDebug();

var isAzureAppService = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WEBSITE_SITE_NAME"));
if (!isAzureAppService &&
    string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")) &&
    string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PORT")))
{
    builder.WebHost.UseUrls("http://localhost:7000");
}

var dataProtectionApplicationName = builder.Configuration["DataProtection:ApplicationName"]
    ?? "Vispl.HRManagement";
var configuredKeysPath = builder.Configuration["DataProtection:KeysPath"]
    ?? ".data-protection-keys";
var dataProtectionKeysPath = Path.IsPathRooted(configuredKeysPath)
    ? configuredKeysPath
    : Path.Combine(builder.Environment.ContentRootPath, configuredKeysPath);

Directory.CreateDirectory(dataProtectionKeysPath);

builder.Services
    .AddDataProtection()
    .SetApplicationName(dataProtectionApplicationName)
    .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysPath));

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    if (isAzureAppService || builder.Configuration.GetValue("ForwardedHeaders:TrustAllProxies", false))
    {
        options.KnownNetworks.Clear();
        options.KnownProxies.Clear();
    }
    foreach (var proxy in builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [])
    {
        if (IPAddress.TryParse(proxy, out var address))
        {
            options.KnownProxies.Add(address);
        }
    }
});

// CORS for decoupled web portals (e.g. Vispl.HRManagement.Portal on :7010)
const string PortalCorsPolicy = "HrPortalCors";
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:7010", "http://127.0.0.1:7010"];

builder.Services.AddCors(options =>
{
    options.AddPolicy(PortalCorsPolicy, policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials()
            .WithExposedHeaders("X-Correlation-ID", "ETag");
    });
});

// Pure backend composition: Data, Business, Identity, Mail, Workers, REST API & SignalR — zero UI coupling.
builder.Services.AddHrManagement(builder.Configuration);
builder.Services.AddMobileApi(builder.Configuration);
builder.Services
    .AddControllers()
    .AddApplicationPart(typeof(MobileApiAssemblyMarker).Assembly);

var app = builder.Build();

await app.InitializeHrManagementAsync();

app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment() && !isAzureAppService)
{
    app.UseHttpsRedirection();
}

app.UseCors(PortalCorsPolicy);
app.UseMobileApiCorrelation();
app.UseAuthentication();
app.UseAuthorization();
app.UseMobileRealtimeNotifications();

app.MapGet("/", () => Results.Ok(new
{
    service = "Vispl.HRManagement.ApiHost",
    mode = "Standalone Backend API (UI decoupled)",
    utc = DateTimeOffset.UtcNow,
    endpoints = new
    {
        live = "/health/live",
        ready = "/health/ready",
        migrations = "/health/migrations",
        authToken = "/api/mobile/v1/auth/token",
        dashboard = "/api/mobile/v1/dashboard",
        employees = "/api/hr/v1/employees/explorer",
        masters = "/api/hr/v1/masters",
        designations = "/api/hr/v1/designations",
        leaveApprovals = "/api/mobile/v1/leave/approvals",
        recruitmentPipeline = "/api/mobile/v1/recruitment/openings/pipeline",
        publicOpenings = "/api/public/v1/openings?tenant=kapson",
        signalR = "/hubs/hr"
    }
})).AllowAnonymous();

app.MapGet("/health/live", () => Results.Ok(new
{
    status = "Live",
    service = "Vispl.HRManagement.ApiHost",
    utc = DateTimeOffset.UtcNow
})).AllowAnonymous();

app.MapGet("/health/migrations", async (
    HrManagementDbContext hrDb,
    AdminIdentityDbContext identityDb,
    CancellationToken ct) =>
{
    var hrApplied = (await hrDb.Database.GetAppliedMigrationsAsync(ct)).ToList();
    var hrPending = (await hrDb.Database.GetPendingMigrationsAsync(ct)).ToList();
    var idApplied = (await identityDb.Database.GetAppliedMigrationsAsync(ct)).ToList();
    var idPending = (await identityDb.Database.GetPendingMigrationsAsync(ct)).ToList();

    return Results.Ok(new
    {
        database = hrDb.Database.GetDbConnection().Database,
        dataSource = hrDb.Database.GetDbConnection().DataSource,
        hrManagement = new
        {
            appliedCount = hrApplied.Count,
            pendingCount = hrPending.Count,
            latestApplied = hrApplied.LastOrDefault(),
            pending = hrPending
        },
        identity = new
        {
            appliedCount = idApplied.Count,
            pendingCount = idPending.Count,
            latestApplied = idApplied.LastOrDefault(),
            pending = idPending
        }
    });
}).AllowAnonymous();

app.MapHrManagement();
app.MapControllers();
app.MapHub<MobileRealtimeHub>("/hubs/hr");

app.Run();
