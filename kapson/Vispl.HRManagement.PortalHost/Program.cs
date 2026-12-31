using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Vispl.HRManagement.BM.ITF.Admin;
using Vispl.HRManagement.BM.ITF.Shared;
using Vispl.HRManagement.BM.Shared;
using Vispl.HRManagement.Contracts.Admin;
using Vispl.HRManagement.DL.ITF.Admin;
using Vispl.HRManagement.DL.ITF.Employee;
using Vispl.HRManagement.DL.ITF.Workforce;
using Vispl.HRManagement.PortalApi;
using Vispl.HRManagement.PortalHost;
using Vispl.HRManagement.UI.Components;
using Vispl.HRManagement.UI.Components.Hr.Shared;

var builder = WebApplication.CreateBuilder(args);

if (string.IsNullOrWhiteSpace(builder.Configuration["URLS"]) && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PORT")))
{
    builder.WebHost.UseUrls("http://localhost:7030");
}

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<HrPortalCaller>();
builder.Services.AddScoped<HrToastService>();
builder.Services.Configure<EnterpriseSsoOptions>(builder.Configuration.GetSection(EnterpriseSsoOptions.SectionName));

builder.Services.AddSingleton<Db>();
builder.Services.AddSingleton<SchemaGuard>();
builder.Services.AddSingleton<Accounts>();
builder.Services.AddSingleton<ITenantRepository, SingleCompany>();
builder.Services.AddSingleton<IUserThemePreferenceRepository, DefaultThemeOnly>();
builder.Services.AddSingleton<IMasterOptionRepository, MasterStore>();
builder.Services.AddSingleton<IDesignationRepository, DesignationStore>();
builder.Services.AddSingleton(services => PartialProxy.Create<ILeaveRepository>(new LeaveStore(services.GetRequiredService<Db>())));
builder.Services.AddSingleton(services => PartialProxy.Create<IShiftRepository>(new ShiftStore(services.GetRequiredService<Db>())));
builder.Services.AddSingleton(services => PartialProxy.Create<IEmployeeRepository>(new EmployeeStore(services.GetRequiredService<Db>())));
builder.Services.AddSingleton<FileStore>();
builder.Services.AddSingleton<IMediaStorage>(services => services.GetRequiredService<FileStore>());
builder.Services.AddSingleton<IMediaAssetRepository>(services => services.GetRequiredService<FileStore>());
builder.Services.AddSingleton<ISensitiveValueProtector, PlainValueProtector>();
builder.Services.AddSingleton<IEmployeeWorkspaceRepository, WorkspaceStore>();
builder.Services.AddSingleton<IEnterpriseLifecyclePublisher, NoLifecycleEvents>();
builder.Services.AddSingleton(_ => PartialProxy.Create<IGradeSalaryRepository>(new NoGradeSalaries()));
builder.Services.AddSingleton(_ => PartialProxy.Create<IBankAccountRepository>(new NoCompanyAccounts()));
builder.Services.AddHrManagementBusiness();
builder.Services.AddNotConnected();

builder.Services.AddAuthentication(Accounts.Scheme).AddCookie(Accounts.Scheme, options =>
{
    options.Cookie.Name = "Vispl.HR.Portal.Auth.v1";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.LoginPath = "/hr";
    options.AccessDeniedPath = "/hr/access-denied";
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;
    options.Events.OnValidatePrincipal = async context =>
    {
        if (!await context.HttpContext.RequestServices.GetRequiredService<Accounts>().IsCurrentAsync(context.Principal!))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(Accounts.Scheme);
        }
    };
});

builder.Services.AddAuthorizationBuilder()
    .AddPolicy("HrPortal", policy => policy.RequireAuthenticatedUser())
    .AddPolicy("HrAuthenticated", policy => policy.RequireAuthenticatedUser())
    // The platform administration pages are not part of this site.
    .AddPolicy("AdminPortal", policy => policy.RequireAssertion(_ => false))
    .AddPolicy("AdminAuthenticated", policy => policy.RequireAssertion(_ => false));

var app = builder.Build();

// Never create or change the schema here. If the database is not exactly the script's, do not start.
SchemaReport report;
try
{
    report = await app.Services.GetRequiredService<SchemaGuard>().CheckAsync();
}
catch (SqlException ex)
{
    app.Logger.LogCritical("Cannot open the HR database: {Message}", ex.Message);
    return 1;
}
if (!report.Matches)
{
    app.Logger.LogCritical(
        "Database {Database} does not match the approved SQL script: {Missing} missing or changed columns, {Unexpected} not in the script. First: {First}",
        report.Database, report.Missing.Count, report.Unexpected.Count, report.Missing.Concat(report.Unexpected).First());
    return 1;
}

if (args is ["set-password", var email])
{
    Console.Write($"New password for {email}: ");
    var password = ReadPassword();
    if (Accounts.PasswordProblem(password) is { } problem)
    {
        Console.Error.WriteLine(problem);
        return 1;
    }
    var changed = await app.Services.GetRequiredService<Accounts>().SetPasswordAsync(email, password);
    Console.WriteLine(changed ? "Password set." : "No user has that email.");
    return changed ? 0 : 1;
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
    app.UseHttpsRedirection();
}

// The shared UI also contains the admin, career and employee sites; only the HR portal is served here.
string[] served = ["/hr", "/identity/hr", "/_blazor", "/_framework", "/_content", "/media", "/health", "/Error"];
app.Use((context, next) =>
{
    if (context.Request.Path == "/")
    {
        context.Response.Redirect("/hr");
        return Task.CompletedTask;
    }
    if (served.Any(path => context.Request.Path.StartsWithSegments(path)))
    {
        return next(context);
    }
    context.Response.StatusCode = StatusCodes.Status404NotFound;
    return Task.CompletedTask;
});
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapGet("/health/live", () => Results.Ok(new { status = "Live", service = "Vispl.HRManagement.PortalHost" }));
app.Map("/Error", () => Results.Content(
    "<!doctype html><title>Error</title><h1>Something went wrong</h1><p>The error has been logged. Please try again.</p>", "text/html", statusCode: 500));

app.MapPost("/identity/hr/login", async (
    HttpContext context, Accounts accounts, IConfiguration configuration,
    [FromForm] string userName, [FromForm] string password, [FromForm] string? returnUrl, [FromForm] string? tenantKey, [FromForm] bool keepSignedIn = false) =>
{
    var company = configuration["Company:Key"]!;
    var loginPage = string.Equals(tenantKey, company, StringComparison.OrdinalIgnoreCase) ? $"/hr/{company}" : "/hr";
    var (outcome, principal) = await accounts.SignInAsync(userName, password);
    if (principal is null)
    {
        return Results.Redirect($"{loginPage}?error={outcome.ToString().ToLowerInvariant()}");
    }

    await context.SignInAsync(Accounts.Scheme, principal, keepSignedIn
        ? new AuthenticationProperties { IsPersistent = true, ExpiresUtc = DateTimeOffset.UtcNow.AddDays(30) }
        : new AuthenticationProperties());

    // Only a path on this site is followed, so a crafted link cannot send a signed-in user elsewhere.
    var safe = returnUrl is not null && Regex.IsMatch(returnUrl, @"^/hr(/|\?|$)") && !returnUrl.Contains('\\');
    return Results.Redirect(safe ? returnUrl! : $"/hr/{company}/dashboard");
}).AllowAnonymous();

app.MapPost("/identity/hr/change-password", async (
    HttpContext context, ClaimsPrincipal user, Accounts accounts, IConfiguration configuration,
    [FromForm] string currentPassword, [FromForm] string newPassword, [FromForm] string confirmPassword) =>
{
    if (newPassword != confirmPassword)
    {
        return Results.Redirect("/hr/change-password?error=mismatch");
    }
    var (error, principal) = await accounts.ChangePasswordAsync(user, currentPassword, newPassword);
    if (error is not null)
    {
        return Results.Redirect($"/hr/change-password?error={Uri.EscapeDataString(error)}");
    }

    // Keep the session's own lifetime, so "30 days" survives a password change.
    var session = await context.AuthenticateAsync(Accounts.Scheme);
    await context.SignInAsync(Accounts.Scheme, principal!, session.Properties);
    return Results.Redirect($"/hr/{configuration["Company:Key"]}/dashboard");
}).RequireAuthorization();

app.MapPost("/identity/hr/logout", async (HttpContext context) =>
{
    await context.SignOutAsync(Accounts.Scheme);
    return Results.Redirect("/hr");
}).RequireAuthorization();

app.MapGet("/media/{id:long}", async (long id, HttpContext context, FileStore files) =>
{
    if (files.Find(id) is not { } file)
    {
        return Results.NotFound();
    }
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers.CacheControl = "private, no-store";
    return Results.File(await files.OpenReadAsync(file.StoragePath), file.ContentType);
}).RequireAuthorization();

app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();
return 0;

static string ReadPassword()
{
    if (Console.IsInputRedirected)
    {
        return Console.ReadLine() ?? "";
    }
    var text = new System.Text.StringBuilder();
    while (Console.ReadKey(intercept: true) is { Key: not ConsoleKey.Enter } key)
    {
        if (key.Key == ConsoleKey.Backspace)
        {
            if (text.Length > 0) text.Length--;
        }
        else if (!char.IsControl(key.KeyChar))
        {
            text.Append(key.KeyChar);
        }
    }
    Console.WriteLine();
    return text.ToString();
}
