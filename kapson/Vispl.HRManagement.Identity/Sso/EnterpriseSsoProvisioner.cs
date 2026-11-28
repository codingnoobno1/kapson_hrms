using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vispl.HRManagement.BM.ITF.Admin;
using Vispl.HRManagement.Contracts.Admin;
using Vispl.HRManagement.Identity.Admin;

namespace Vispl.HRManagement.Identity.Sso;

public sealed record EnterpriseSsoSignInOutcome(
    bool Succeeded,
    ClaimsPrincipal? Principal,
    string? TenantKey,
    string? ErrorCode,
    string? Reason);

public interface IEnterpriseSsoProvisioner
{
    Task<EnterpriseSsoSignInOutcome> ProvisionAndCreatePrincipalAsync(
        ClaimsPrincipal externalPrincipal,
        CancellationToken cancellationToken = default);

    Task<EnterpriseSsoRevocationResult> RevokeAsync(
        EnterpriseSsoRevocationRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Maps a validated Enterprise OIDC principal (Zone B) onto a native VISPL HRMS AdminUser
/// (Portal=Hr) with JIT provisioning, role sync, and instant back-channel revocation.
/// Leaves all existing HRMS Blazor pages, HrPortalCaller, permissions, and Mobile apps untouched.
/// </summary>
public sealed class EnterpriseSsoProvisioner(
    AdminIdentityDbContext dbContext,
    UserManager<AdminUser> userManager,
    RoleManager<HrRole> roleManager,
    IUserClaimsPrincipalFactory<AdminUser> principalFactory,
    ITenantService tenantService,
    IAccessRoleService accessRoleService,
    IOptions<EnterpriseSsoOptions> ssoOptions,
    ILogger<EnterpriseSsoProvisioner> logger) : IEnterpriseSsoProvisioner
{
    private readonly EnterpriseSsoOptions _options = ssoOptions.Value;

    public async Task<EnterpriseSsoSignInOutcome> ProvisionAndCreatePrincipalAsync(
        ClaimsPrincipal externalPrincipal,
        CancellationToken cancellationToken = default)
    {
        // 1. Strict Zone B check — never accept Customer or Candidate principals
        var authZone = externalPrincipal.FindFirst("auth_zone")?.Value;
        if (!string.Equals(authZone, "enterprise", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning("Rejected SSO sign-in with invalid auth_zone '{AuthZone}'.", authZone ?? "(missing)");
            return new(false, null, null, "sso_denied", "Only Enterprise accounts may sign in to the HR Portal.");
        }

        // 2. Strict Portal gate — only HR or Platform administrators can enter /hr
        var externalPortal = externalPrincipal.FindFirst("account_portal")?.Value;
        if (!string.Equals(externalPortal, "Hr", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(externalPortal, "Platform", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning("Rejected SSO sign-in for portal '{Portal}'.", externalPortal ?? "(missing)");
            return new(false, null, null, "sso_denied", $"Portal '{externalPortal}' is not authorized for the HR Web Portal.");
        }

        // 3. Resolve & verify active tenant + HrPortalEnabled inside HRMS
        var tenantKey = (externalPrincipal.FindFirst("tenant_key")?.Value
            ?? externalPrincipal.FindFirst("tenant_id")?.Value
            ?? _options.TenantKey)
            ?.Trim()
            .ToLowerInvariant();

        if (string.IsNullOrWhiteSpace(tenantKey))
        {
            return new(false, null, null, "sso_denied", "No tenant_key claim was provided by the Identity Provider.");
        }

        var tenant = await tenantService.GetByKeyAsync(tenantKey, cancellationToken);
        if (tenant is null || !tenant.IsActive || !tenant.HrPortalEnabled)
        {
            logger.LogWarning("Rejected SSO sign-in: HR portal disabled or unknown tenant '{TenantKey}'.", tenantKey);
            return new(false, null, tenantKey, "disabled", "The HR portal is currently disabled for this client.");
        }

        var preferredUserName = externalPrincipal.FindFirst("preferred_username")?.Value?.Trim();
        var displayName = externalPrincipal.FindFirst("display_name")?.Value?.Trim()
            ?? externalPrincipal.FindFirst("name")?.Value?.Trim()
            ?? preferredUserName
            ?? "Enterprise HR User";
        var email = externalPrincipal.FindFirst("email")?.Value?.Trim();
        var employeeNumber = externalPrincipal.FindFirst("employee_number")?.Value?.Trim();

        if (string.IsNullOrWhiteSpace(preferredUserName))
        {
            return new(false, null, tenantKey, "sso_failed", "Identity token omitted preferred_username.");
        }

        // Ensure HRMS tenant system roles exist before role assignment
        await accessRoleService.GetAllAsync(tenantKey, AccountPortal.Hr, cancellationToken);

        // 4. Find existing HRMS user by UserName or (TenantKey + EmployeeNumber)
        var user = await userManager.FindByNameAsync(preferredUserName);
        if (user is null && !string.IsNullOrWhiteSpace(employeeNumber))
        {
            user = await dbContext.Users.FirstOrDefaultAsync(
                u => u.TenantKey == tenantKey &&
                     u.Portal == AccountPortal.Hr &&
                     u.EmployeeNumber == employeeNumber,
                cancellationToken);
        }

        var now = DateTimeOffset.UtcNow;
        if (user is null)
        {
            if (!_options.AutoProvisionHrUsers)
            {
                return new(false, null, tenantKey, "sso_denied", "No pre-provisioned HRMS account matched this enterprise login.");
            }

            user = new AdminUser
            {
                UserName = preferredUserName,
                Email = string.IsNullOrWhiteSpace(email) ? $"{preferredUserName.ToLowerInvariant()}@{tenantKey}.local" : email,
                EmailConfirmed = true,
                DisplayName = displayName,
                TenantKey = tenantKey,
                Portal = AccountPortal.Hr,
                EmployeeNumber = employeeNumber,
                IsActive = true,
                MustChangePassword = false,
                MobileAccessEnabled = false,
                LockoutEnabled = true,
                CreatedUtc = now,
                UpdatedUtc = now,
                LastLoginUtc = now
            };

            // Cryptographically random local password so password-guessing the shadow account is impossible
            var randomPassword = $"Sso!{Convert.ToBase64String(RandomNumberGenerator.GetBytes(24))}9aA";
            var createResult = await userManager.CreateAsync(user, randomPassword);
            if (!createResult.Succeeded)
            {
                var err = string.Join(" ", createResult.Errors.Select(e => e.Description));
                logger.LogError("Failed to JIT-provision HRMS SSO account '{UserName}': {Error}", preferredUserName, err);
                return new(false, null, tenantKey, "sso_failed", "Could not provision local HR session account.");
            }

            dbContext.IdentityAudits.Add(new IdentityAuditEntity
            {
                TenantKey = tenantKey,
                ActorUserId = user.Id,
                Action = "SSO_USER_PROVISIONED",
                SubjectType = "Account",
                SubjectId = user.Id,
                DetailJson = JsonSerializer.Serialize(new { user.UserName, user.EmployeeNumber, ExternalPortal = externalPortal }),
                OccurredUtc = now
            });
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        else
        {
            if (user.Portal != AccountPortal.Hr)
            {
                logger.LogWarning("Refused to link SSO HR login '{UserName}' onto non-HR local account ({Portal}).",
                    preferredUserName, user.Portal);
                return new(false, null, tenantKey, "sso_denied", "Local account belongs to a different portal.");
            }

            user.DisplayName = displayName;
            if (!string.IsNullOrWhiteSpace(email)) user.Email = email;
            if (!string.IsNullOrWhiteSpace(employeeNumber)) user.EmployeeNumber = employeeNumber;
            user.IsActive = true;
            user.MustChangePassword = false;
            user.PreviousLoginUtc = user.LastLoginUtc;
            user.LastLoginUtc = now;
            user.UpdatedUtc = now;
            await userManager.UpdateAsync(user);
        }

        // 5. Map & sync HRMS HR role from IdP role_code claim
        var targetRoleName = ResolveHrRoleName(tenantKey, externalPortal, externalPrincipal.FindAll("role_code").Select(c => c.Value));
        if (await roleManager.RoleExistsAsync(targetRoleName))
        {
            var currentRoles = await userManager.GetRolesAsync(user);
            if (!currentRoles.Contains(targetRoleName, StringComparer.OrdinalIgnoreCase))
            {
                await userManager.AddToRoleAsync(user, targetRoleName);
            }
        }

        // 6. Build full native HRMS ClaimsPrincipal (with permissions + employee_number + tenant_key)
        var nativePrincipal = await principalFactory.CreateAsync(user);
        if (nativePrincipal.Identity is ClaimsIdentity nativeIdentity)
        {
            nativeIdentity.AddClaim(new Claim("auth_method", "enterprise_oidc"));
            var externalSub = externalPrincipal.FindFirst("sub")?.Value;
            if (!string.IsNullOrWhiteSpace(externalSub))
            {
                nativeIdentity.AddClaim(new Claim("external_sub", externalSub));
            }
        }

        logger.LogInformation("Federated SSO sign-in succeeded for '{UserName}' (tenant '{TenantKey}', emp '{EmpNo}').",
            user.UserName, tenantKey, user.EmployeeNumber ?? "-");

        return new(true, nativePrincipal, tenantKey, null, null);
    }

    public async Task<EnterpriseSsoRevocationResult> RevokeAsync(
        EnterpriseSsoRevocationRequest request,
        CancellationToken cancellationToken = default)
    {
        var tenantKey = string.IsNullOrWhiteSpace(request.TenantKey)
            ? _options.TenantKey
            : request.TenantKey.Trim().ToLowerInvariant();
        var now = DateTimeOffset.UtcNow;

        List<AdminUser> matchingUsers;
        if (request.RevokeEntireTenantHrPortal)
        {
            matchingUsers = await dbContext.Users
                .Where(u => u.TenantKey == tenantKey && u.Portal == AccountPortal.Hr && u.IsActive)
                .ToListAsync(cancellationToken);
        }
        else
        {
            var userName = request.UserName?.Trim();
            var empNo = request.EmployeeNumber?.Trim();

            matchingUsers = await dbContext.Users
                .Where(u => u.TenantKey == tenantKey &&
                            u.Portal != AccountPortal.Platform &&
                            ((userName != null && u.UserName == userName) ||
                             (empNo != null && u.EmployeeNumber == empNo)))
                .ToListAsync(cancellationToken);
        }

        var deactivated = 0;
        var userIds = new List<string>(matchingUsers.Count);
        foreach (var user in matchingUsers)
        {
            userIds.Add(user.Id);
            if (!request.RevokeEntireTenantHrPortal && user.IsActive)
            {
                user.IsActive = false;
                user.UpdatedUtc = now;
                deactivated++;
            }
        }

        var revokedTokens = 0;
        if (userIds.Count > 0)
        {
            var activeTokens = await dbContext.RefreshTokens
                .Where(t => userIds.Contains(t.UserId) && t.RevokedUtc == null && t.ExpiresUtc > now)
                .ToListAsync(cancellationToken);
            foreach (var token in activeTokens)
            {
                token.RevokedUtc = now;
                token.RevokedReason = string.IsNullOrWhiteSpace(request.Reason) ? "Enterprise SSO Revocation" : request.Reason;
                revokedTokens++;
            }
        }

        dbContext.IdentityAudits.Add(new IdentityAuditEntity
        {
            TenantKey = tenantKey,
            ActorUserId = "service:kapson-enterprise-idp",
            Action = request.RevokeEntireTenantHrPortal ? "SSO_TENANT_REVOKED" : "SSO_USER_REVOKED",
            SubjectType = request.RevokeEntireTenantHrPortal ? "Tenant" : "Account",
            SubjectId = request.UserName ?? request.EmployeeNumber ?? tenantKey,
            DetailJson = JsonSerializer.Serialize(new
            {
                request.UserName,
                request.EmployeeNumber,
                request.RevokeEntireTenantHrPortal,
                request.Reason,
                AccountsDeactivated = deactivated,
                RefreshTokensRevoked = revokedTokens
            }),
            OccurredUtc = now
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "Processed Enterprise SSO revocation for tenant '{TenantKey}': {Accounts} accounts deactivated, {Tokens} refresh tokens revoked.",
            tenantKey, deactivated, revokedTokens);

        return new(tenantKey, deactivated, revokedTokens, now);
    }

    private static string ResolveHrRoleName(string tenantKey, string? externalPortal, IEnumerable<string> roleCodes)
    {
        var prefix = $"TENANT::{tenantKey.ToUpperInvariant()}::HR::";
        if (string.Equals(externalPortal, "Platform", StringComparison.OrdinalIgnoreCase))
        {
            return $"{prefix}HR_ADMINISTRATOR";
        }

        var codes = roleCodes.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (codes.Contains("HR_ADMINISTRATOR") || codes.Contains("VERTEX_ADMINISTRATOR"))
            return $"{prefix}HR_ADMINISTRATOR";
        if (codes.Contains("HR_EXECUTIVE"))
            return $"{prefix}HR_EXECUTIVE";
        if (codes.Contains("RECRUITER"))
            return $"{prefix}RECRUITER";

        return $"{prefix}HR_ADMINISTRATOR";
    }
}
