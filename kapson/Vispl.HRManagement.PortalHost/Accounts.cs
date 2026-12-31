using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Vispl.HRManagement.Contracts.Admin;
using Vispl.HRManagement.PortalApi;

namespace Vispl.HRManagement.PortalHost;

public enum SignInOutcome { Succeeded, Invalid, Locked, Denied }

/// <summary>HR portal accounts, held only in dbo.Users and dbo.Roles.</summary>
public sealed class Accounts(Db db, IConfiguration configuration)
{
    public const string Scheme = "HrPortalCookie";
    private const string StampClaim = "credential_stamp";
    private const int MaxFailures = 5;
    private const int LockMinutes = 15;

    // dbo.Users has no lock-expiry column, so a temporary lock keeps its end time in LockReason.
    private const string AutoLockPrefix = "Too many failed sign-ins; locked until ";

    /// <summary>The script has no role-permission table. These need a deliberate grant, so no role receives them.</summary>
    private static readonly HashSet<string> Withheld = ["PAYROLL.TRANSFER", "PAYROLL.APPROVE", "GATEPASS.VERIFY"];

    private static readonly PasswordHasher<string> Hasher = new();
    private static readonly string DummyHash = Hasher.HashPassword("", Guid.NewGuid().ToString());

    private const string UserSql = """
        SELECT u.UserNo, u.Username, u.PasswordHash, u.IsLocked, u.LockReason, u.FailedLoginCount, r.RoleCode, r.RoleName,
               e.EmployeeCode, CASE WHEN e.EmployeeNo IS NULL THEN u.Username ELSE CONCAT(e.FirstName, ' ', e.LastName) END AS DisplayName,
               DATEADD(MINUTE, DATEDIFF(MINUTE, GETDATE(), GETUTCDATE()), u.LastLoginAt) AS LastLoginUtc
        FROM dbo.Users u
        JOIN dbo.Roles r ON r.RoleNo = u.RoleNo
        LEFT JOIN dbo.Employee e ON e.EmployeeNo = u.EmployeeNo
        WHERE u.IsActive = 1 AND r.Status = 1
        """;

    public async Task<(SignInOutcome Outcome, ClaimsPrincipal? Principal)> SignInAsync(string email, string password)
    {
        var user = (await db.QueryAsync(UserSql + " AND u.Email = @email", ("@email", email.Trim()))).SingleOrDefault();
        var valid = Verify(user?["PasswordHash"] as string ?? DummyHash, password);
        if (user is null)
        {
            return (SignInOutcome.Invalid, null);
        }

        // Only somebody who knows the password is told the account is locked.
        var locked = IsLocked(user);
        if (locked)
        {
            return (valid ? SignInOutcome.Locked : SignInOutcome.Invalid, null);
        }

        if (!valid)
        {
            // An expired temporary lock starts a fresh count.
            var expired = (bool)user["IsLocked"]!;
            var until = DateTimeOffset.UtcNow.AddMinutes(LockMinutes).ToString("O", CultureInfo.InvariantCulture);
            await db.ExecuteAsync("""
                UPDATE dbo.Users
                SET FailedLoginCount = n.Failures,
                    IsLocked = CASE WHEN n.Failures >= @max THEN 1 ELSE 0 END,
                    LockReason = CASE WHEN n.Failures >= @max THEN @reason END
                FROM dbo.Users u
                CROSS APPLY (SELECT CASE WHEN @expired = 1 THEN 1 WHEN u.FailedLoginCount >= @max THEN @max ELSE u.FailedLoginCount + 1 END AS Failures) n
                WHERE u.UserNo = @id
                """, ("@max", MaxFailures), ("@reason", AutoLockPrefix + until), ("@expired", expired), ("@id", user["UserNo"]));
            return (SignInOutcome.Invalid, null);
        }

        if (!CanUsePortal(user))
        {
            return (SignInOutcome.Denied, null);
        }

        await db.ExecuteAsync(
            "UPDATE dbo.Users SET FailedLoginCount = 0, IsLocked = 0, LockReason = NULL, LastLoginAt = GETDATE() WHERE UserNo = @id",
            ("@id", user["UserNo"]));
        return (SignInOutcome.Succeeded, CreatePrincipal(user));
    }

    /// <summary>Ends a session once its account is disabled, locked, re-roled or given a new password.</summary>
    public async Task<bool> IsCurrentAsync(ClaimsPrincipal principal)
    {
        var user = await FindAsync(principal);
        return user is not null && !IsLocked(user) && CanUsePortal(user)
            && principal.HasClaim(ClaimTypes.Role, (string)user["RoleName"]!)
            && principal.HasClaim(StampClaim, Stamp((string)user["PasswordHash"]!));
    }

    public async Task<(string? Error, ClaimsPrincipal? Principal)> ChangePasswordAsync(ClaimsPrincipal principal, string current, string next)
    {
        var user = await FindAsync(principal);
        if (user is null || !Verify((string)user["PasswordHash"]!, current))
        {
            return ("The current password is not correct.", null);
        }
        if (PasswordProblem(next) is { } problem)
        {
            return (problem, null);
        }
        var hash = Hasher.HashPassword("", next);
        await StorePasswordAsync("UserNo = @key", user["UserNo"]!, hash);
        user["PasswordHash"] = hash;
        return (null, CreatePrincipal(user));
    }

    public async Task<bool> SetPasswordAsync(string email, string password) =>
        await StorePasswordAsync("Email = @key", email, Hasher.HashPassword("", password)) == 1;

    public static string? PasswordProblem(string password) =>
        password.Length >= 10 && password.Any(char.IsUpper) && password.Any(char.IsLower) && password.Any(char.IsDigit)
        && password.Any(c => !char.IsLetterOrDigit(c))
            ? null
            : "Use at least 10 characters, with upper case, lower case, a digit and a symbol.";

    // filter is one of the two constants above, never request input.
    private Task<int> StorePasswordAsync(string filter, object key, string hash) => db.ExecuteAsync($"""
        UPDATE dbo.Users
        SET PasswordHash = @hash, PasswordSalt = NULL, FailedLoginCount = 0, IsLocked = 0, LockReason = NULL,
            RefreshToken = NULL, RefreshTokenExpiry = NULL
        WHERE {filter}
        """, ("@hash", hash), ("@key", key));

    private async Task<Dictionary<string, object?>?> FindAsync(ClaimsPrincipal principal) =>
        int.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? (await db.QueryAsync(UserSql + " AND u.UserNo = @id", ("@id", id))).SingleOrDefault()
            : null;

    private ClaimsPrincipal CreatePrincipal(Dictionary<string, object?> user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user["UserNo"]!.ToString()!),
            new(ClaimTypes.Name, (string)user["Username"]!),
            new(ClaimTypes.Role, (string)user["RoleName"]!),
            new("display_name", (string)user["DisplayName"]!),
            new("tenant_key", configuration["Company:Key"]!),
            new("account_portal", nameof(AccountPortal.Hr)),
            new("account_active", "true"),
            new("must_change_password", "false"),
            new(StampClaim, Stamp((string)user["PasswordHash"]!)),
            new("last_login_utc", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture))
        };
        if (user["EmployeeCode"] is string employeeCode)
        {
            claims.Add(new Claim("employee_number", employeeCode));
        }
        if (user["LastLoginUtc"] is DateTime previous)
        {
            claims.Add(new Claim("previous_login_utc",
                new DateTimeOffset(previous, TimeSpan.Zero).ToString("O", CultureInfo.InvariantCulture)));
        }
        claims.AddRange(HrPermissionCatalog.All
            .Where(permission => permission.Portal == AccountPortal.Hr && !Withheld.Contains(permission.Key))
            .Select(permission => new Claim("permission", permission.Key)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme));
    }

    private static bool CanUsePortal(Dictionary<string, object?> user) => user["RoleCode"] is "Admin" or "HR_Manager";

    private static bool IsLocked(Dictionary<string, object?> user) =>
        (bool)user["IsLocked"]!
        && !(user["LockReason"] is string reason
             && reason.StartsWith(AutoLockPrefix, StringComparison.Ordinal)
             && DateTimeOffset.TryParse(reason[AutoLockPrefix.Length..], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var until)
             && until <= DateTimeOffset.UtcNow);

    private static string Stamp(string passwordHash) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(passwordHash)))[..16];

    private static bool Verify(string hash, string password)
    {
        try
        {
            return Hasher.VerifyHashedPassword("", hash, password) != PasswordVerificationResult.Failed;
        }
        catch (FormatException)
        {
            return false; // The script's sample accounts hold placeholder text, not usable hashes.
        }
    }
}
