using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Vispl.HRManagement.PortalApi;

public sealed record LoginRequest(string? UserName, string? Password);
public sealed record RefreshRequest(string? RefreshToken);

/// <summary>Sign-in backed only by dbo.Users and dbo.Roles.</summary>
public sealed class AuthService(Db db, IDataProtectionProvider protection)
{
    public const int MinPasswordLength = 10;
    private const int MaxFailures = 10; // CK_Users_FL allows at most 10.
    private static readonly TimeSpan AccessLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan RefreshLifetime = TimeSpan.FromHours(12);
    private static readonly PasswordHasher<string> Hasher = new();
    private static readonly string DummyHash = Hasher.HashPassword("", Guid.NewGuid().ToString());

    private readonly ITimeLimitedDataProtector _protector =
        protection.CreateProtector("Vispl.HRManagement.PortalApi.AccessToken").ToTimeLimitedDataProtector();

    private const string UserSql = """
        SELECT u.UserNo, u.Username, u.PasswordHash, u.IsLocked, u.EmployeeNo, u.RefreshToken, r.RoleCode,
               CAST(CASE WHEN u.RefreshTokenExpiry > GETDATE() THEN 1 ELSE 0 END AS bit) AS RefreshValid
        FROM dbo.Users u JOIN dbo.Roles r ON r.RoleNo = u.RoleNo
        WHERE u.IsActive = 1 AND r.Status = 1
        """;

    public async Task<object> SignInAsync(LoginRequest request)
    {
        var user = (await db.QueryAsync(UserSql + " AND u.Username = @name", ("@name", request.UserName ?? ""))).SingleOrDefault();
        var valid = Verify(user?["PasswordHash"] as string ?? DummyHash, request.Password ?? "");
        if (user is null || (bool)user["IsLocked"]!)
        {
            throw new ApiException(401, "Invalid username or password.");
        }

        if (!valid)
        {
            await db.ExecuteAsync("""
                UPDATE dbo.Users
                SET FailedLoginCount = CASE WHEN FailedLoginCount < @max THEN FailedLoginCount + 1 ELSE @max END,
                    IsLocked = CASE WHEN FailedLoginCount + 1 >= @max THEN 1 ELSE IsLocked END,
                    LockReason = CASE WHEN FailedLoginCount + 1 >= @max THEN N'Too many failed sign-ins' ELSE LockReason END
                WHERE UserNo = @id
                """, ("@max", MaxFailures), ("@id", user["UserNo"]));
            throw new ApiException(401, "Invalid username or password.");
        }

        if (!IsHr((string)user["RoleCode"]!))
        {
            throw new ApiException(403, "This account does not have access to the HR portal.");
        }

        await db.ExecuteAsync("UPDATE dbo.Users SET FailedLoginCount = 0, LastLoginAt = GETDATE() WHERE UserNo = @id", ("@id", user["UserNo"]));
        return await IssueAsync(user);
    }

    public async Task<object> RefreshAsync(string? token)
    {
        var user = await FindByRefreshTokenAsync(token);
        if (user is null || (bool)user["IsLocked"]! || !(bool)user["RefreshValid"]! || !IsHr((string)user["RoleCode"]!))
        {
            throw new ApiException(401, "Session expired. Please sign in again.");
        }
        return await IssueAsync(user);
    }

    public Task RevokeAsync(string? token) => string.IsNullOrEmpty(token)
        ? Task.CompletedTask
        : db.ExecuteAsync("UPDATE dbo.Users SET RefreshToken = NULL, RefreshTokenExpiry = NULL WHERE RefreshToken = @hash", ("@hash", Hash(token)));

    public async Task<ClaimsPrincipal?> AuthenticateAsync(string token, string scheme)
    {
        int userNo;
        try
        {
            userNo = int.Parse(_protector.Unprotect(token));
        }
        catch (CryptographicException)
        {
            return null;
        }

        var user = (await db.QueryAsync(UserSql + " AND u.IsLocked = 0 AND u.UserNo = @id", ("@id", userNo))).SingleOrDefault();
        if (user is null)
        {
            return null;
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userNo.ToString()),
            new(ClaimTypes.Name, (string)user["Username"]!),
            new(ClaimTypes.Role, (string)user["RoleCode"]!)
        };
        if (user["EmployeeNo"] is int employeeNo)
        {
            claims.Add(new Claim("employeeNo", employeeNo.ToString()));
        }
        return new ClaimsPrincipal(new ClaimsIdentity(claims, scheme));
    }

    public Task<int> SetPasswordAsync(string userName, string password) => db.ExecuteAsync("""
        UPDATE dbo.Users
        SET PasswordHash = @hash, PasswordSalt = NULL, FailedLoginCount = 0, IsLocked = 0, LockReason = NULL,
            RefreshToken = NULL, RefreshTokenExpiry = NULL
        WHERE Username = @name
        """, ("@hash", Hasher.HashPassword("", password)), ("@name", userName));

    public static bool IsHr(string role) => role is "Admin" or "HR_Manager";

    private async Task<object> IssueAsync(Dictionary<string, object?> user)
    {
        var refresh = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await db.ExecuteAsync(
            "UPDATE dbo.Users SET RefreshToken = @hash, RefreshTokenExpiry = DATEADD(MINUTE, @minutes, GETDATE()) WHERE UserNo = @id",
            ("@hash", Hash(refresh)), ("@minutes", (int)RefreshLifetime.TotalMinutes), ("@id", user["UserNo"]));
        return new
        {
            accessToken = _protector.Protect(user["UserNo"]!.ToString()!, AccessLifetime),
            refreshToken = refresh,
            displayName = user["Username"],
            role = user["RoleCode"]
        };
    }

    private async Task<Dictionary<string, object?>?> FindByRefreshTokenAsync(string? token) => string.IsNullOrEmpty(token)
        ? null
        : (await db.QueryAsync(UserSql + " AND u.RefreshToken = @hash", ("@hash", Hash(token)))).SingleOrDefault();

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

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

public sealed class TokenHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, AuthService auth)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        const string prefix = "Bearer ";
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        var principal = await auth.AuthenticateAsync(header[prefix.Length..].Trim(), Scheme.Name);
        return principal is null
            ? AuthenticateResult.Fail("Invalid or expired token.")
            : AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name));
    }
}
