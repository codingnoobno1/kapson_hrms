using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);

var isAzureAppService = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WEBSITE_SITE_NAME"));
if (!isAzureAppService &&
    string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")) &&
    string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PORT")))
{
    builder.WebHost.UseUrls("http://localhost:7010");
}

var app = builder.Build();

var apiBaseUrl = (builder.Configuration["BackendApi:BaseUrl"] ?? "http://localhost:7000").TrimEnd('/');
var defaultTenant = builder.Configuration["BackendApi:DefaultTenant"] ?? "kapson";

app.MapGet("/config.js", () =>
{
    var payload = JsonSerializer.Serialize(new
    {
        apiBaseUrl,
        defaultTenant,
        portalName = "Kapson HR Portal"
    });
    return Results.Content($"window.HR_PORTAL_CONFIG = {payload};", "application/javascript");
});

app.MapGet("/health/live", () => Results.Ok(new
{
    status = "Live",
    service = "Vispl.HRManagement.Portal",
    backendApi = apiBaseUrl,
    utc = DateTimeOffset.UtcNow
}));

app.UseDefaultFiles();
app.UseStaticFiles();
app.MapFallbackToFile("index.html");

app.Run();
