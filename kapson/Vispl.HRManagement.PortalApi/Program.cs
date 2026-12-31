using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Data.SqlClient;
using Vispl.HRManagement.PortalApi;

var builder = WebApplication.CreateBuilder(args);

if (string.IsNullOrWhiteSpace(builder.Configuration["URLS"]) && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PORT")))
{
    builder.WebHost.UseUrls("http://localhost:7020");
}

builder.Services.AddSingleton<Db>();
builder.Services.AddSingleton<SchemaGuard>();
builder.Services.AddSingleton<AuthService>();
builder.Services.AddSingleton<Masters>();
builder.Services.AddSingleton<HrQueries>();
builder.Services.AddDataProtection();
builder.Services.AddAuthentication("Token").AddScheme<AuthenticationSchemeOptions, TokenHandler>("Token", null);
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser().RequireRole("Admin", "HR_Manager").Build());
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins(builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
    .AllowAnyHeader()
    .AllowAnyMethod()));

var app = builder.Build();

// Never create or change the schema here. If the database is not exactly the script's, do not start.
SchemaReport report;
try
{
    report = await app.Services.GetRequiredService<SchemaGuard>().CheckAsync();
}
catch (SqlException ex)
{
    app.Logger.LogCritical("Cannot open the HR database: {Message} Create it by running Database/HrManagemtDb_CreateNew29062026NEW.sql.", ex.Message);
    return 1;
}

if (!report.Matches)
{
    app.Logger.LogCritical(
        "Database {Database} does not match the approved SQL script. Missing or changed: {Missing}. Not in the script: {Unexpected}.",
        report.Database, Summarise(report.Missing), Summarise(report.Unexpected));
    return 1;
}

if (args is ["set-password", var userName])
{
    Console.Write($"New password for {userName}: ");
    var password = ReadPassword();
    if (password.Length < AuthService.MinPasswordLength)
    {
        Console.Error.WriteLine($"Use at least {AuthService.MinPasswordLength} characters.");
        return 1;
    }
    var changed = await app.Services.GetRequiredService<AuthService>().SetPasswordAsync(userName, password);
    Console.WriteLine(changed == 1 ? "Password set." : "User not found.");
    return changed == 1 ? 0 : 1;
}

app.UseExceptionHandler(handler => handler.Run(async context =>
{
    var (status, title) = context.Features.Get<IExceptionHandlerFeature>()?.Error switch
    {
        ApiException ex => (ex.Status, ex.Message),
        BadHttpRequestException => (400, "Invalid request."),
        SqlException { Number: 2601 or 2627 } => (409, "A record with this code already exists."),
        SqlException { Number: 547 } => HttpMethods.IsDelete(context.Request.Method)
            ? (409, "This record is in use and cannot be deleted.")
            : (400, "A value is not allowed by the database rules."),
        _ => (500, "Something went wrong.")
    };
    await Results.Problem(title: title, statusCode: status).ExecuteAsync(context);
}));
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => new
{
    service = "Vispl.HRManagement.PortalApi",
    schema = "HrManagemtDb_CreateNew29062026NEW.sql"
}).AllowAnonymous();

app.MapGet("/health/ready", async (SchemaGuard guard) =>
{
    try
    {
        return (await guard.CheckAsync()).Matches
            ? Results.Ok(new { status = "Ready" })
            : Results.Json(new { status = "Degraded", title = "Database does not match the approved SQL script." }, statusCode: 503);
    }
    catch (SqlException)
    {
        return Results.Json(new { status = "Degraded", title = "Database is unavailable." }, statusCode: 503);
    }
}).AllowAnonymous();
app.MapGet("/health/schema", (SchemaGuard guard) => guard.CheckAsync());

app.MapPost("/api/mobile/v1/auth/token", (LoginRequest request, AuthService auth) => auth.SignInAsync(request)).AllowAnonymous();
app.MapPost("/api/mobile/v1/auth/refresh", (RefreshRequest request, AuthService auth) => auth.RefreshAsync(request.RefreshToken)).AllowAnonymous();
app.MapPost("/api/mobile/v1/auth/revoke", async (RefreshRequest request, AuthService auth) =>
{
    await auth.RevokeAsync(request.RefreshToken);
    return Results.NoContent();
}).AllowAnonymous();

app.MapGet("/api/mobile/v1/dashboard", (HrQueries hr) => hr.DashboardAsync());
app.MapGet("/api/mobile/v1/dashboard/attendance-overview", (HrQueries hr, int pageSize = 12) => hr.AttendanceOverviewAsync(pageSize));
app.MapGet("/api/mobile/v1/attendance/reports/late-arrivals", (HrQueries hr, int pageSize = 15) => hr.LateArrivalsAsync(pageSize));
app.MapGet("/api/mobile/v1/attendance/reports/miss-punch", (HrQueries hr, int pageSize = 15) => hr.MissPunchAsync(pageSize));
app.MapGet("/api/mobile/v1/leave/approvals", (ClaimsPrincipal user, HrQueries hr) => hr.PendingLeaveAsync(EmployeeNo(user)));
app.MapPost("/api/mobile/v1/leave/requests/{id:int}/decision", async (int id, LeaveDecision body, ClaimsPrincipal user, HrQueries hr) =>
{
    await hr.DecideLeaveAsync(id, body.Decision, body.Comment, EmployeeNo(user));
    return Results.NoContent();
});
app.MapGet("/api/mobile/v1/recruitment/openings/pipeline", (HrQueries hr) => hr.PipelineAsync());
app.MapGet("/api/public/v1/openings", (HrQueries hr) => hr.PublicOpeningsAsync()).AllowAnonymous();

app.MapGet("/api/hr/v1/employees/explorer", (HrQueries hr, string? search, string? departmentCode) => hr.EmployeesAsync(search, departmentCode));
app.MapGet("/api/hr/v1/masters", (Masters masters, string? category, bool includeInactive = true) => masters.ListAsync(category, includeInactive));
app.MapGet("/api/hr/v1/masters/lookups", (Masters masters) => masters.LookupsAsync());
app.MapPost("/api/hr/v1/masters", (SaveMasterRequest request, Masters masters) => masters.SaveAsync(request));
app.MapDelete("/api/hr/v1/masters/{id}", async (string id, Masters masters) =>
{
    await masters.DeleteAsync(id);
    return Results.NoContent();
});
app.MapGet("/api/hr/v1/designations", (Masters masters) => masters.DesignationsAsync());
app.MapPost("/api/hr/v1/designations", (SaveDesignationRequest request, Masters masters) => masters.SaveDesignationAsync(request));
app.MapDelete("/api/hr/v1/designations/{id:int}", async (int id, Masters masters) =>
{
    await masters.DeleteDesignationAsync(id);
    return Results.NoContent();
});

app.Run();
return 0;

static int? EmployeeNo(ClaimsPrincipal user) => int.TryParse(user.FindFirstValue("employeeNo"), out var id) ? id : null;

static string Summarise(IReadOnlyList<string> lines) =>
    lines.Count == 0 ? "none" : string.Join(", ", lines.Take(10)) + (lines.Count > 10 ? $" and {lines.Count - 10} more" : "");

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

public sealed record LeaveDecision(string? Decision, string? Comment);
