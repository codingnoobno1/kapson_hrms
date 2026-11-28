namespace Vispl.HRManagement.Contracts.Admin;

/// <summary>
/// Controls optional Federated Enterprise OIDC Single Sign-On for VISPL HRMS.
/// Defaults to Enabled=false (Standalone mode) so external VISPL HRMS customers
/// operate with zero dependency on Kapson Enterprise Identity.
/// </summary>
public sealed class EnterpriseSsoOptions
{
    public const string SectionName = "EnterpriseSso";
    public const string OidcScheme = "EnterpriseOidc";

    public bool Enabled { get; set; }
    public string Mode { get; set; } = "Standalone";
    public string DisplayName { get; set; } = "Kapson Enterprise SSO";
    public string Authority { get; set; } = string.Empty;
    public string? Issuer { get; set; }
    public string ClientId { get; set; } = "vispl-hrms-web";
    public string ClientSecret { get; set; } = string.Empty;
    public string TenantKey { get; set; } = "kapson";
    public bool AutoProvisionHrUsers { get; set; } = true;
    public bool AllowLocalFallbackLogin { get; set; } = true;
    public bool RequireHttpsMetadata { get; set; } = true;
    public string ServiceTokenAudience { get; set; } = "vispl.hr.api";

    public string EffectiveIssuer =>
        string.IsNullOrWhiteSpace(Issuer) ? Authority.Trim().TrimEnd('/') : Issuer.Trim().TrimEnd('/');
}

public sealed record EnterpriseSsoRevocationRequest(
    string TenantKey,
    string? UserName,
    string? EmployeeNumber,
    bool RevokeEntireTenantHrPortal,
    string Reason);

public sealed record EnterpriseSsoRevocationResult(
    string TenantKey,
    int AccountsDeactivated,
    int RefreshTokensRevoked,
    DateTimeOffset ProcessedUtc);

public sealed record KapmanageHrmsSummaryDto(
    string TenantKey,
    int ActiveEmployees,
    int PublishedOpenings,
    int TotalApplications,
    int PendingLeaveRequests,
    int PendingOnboarding,
    bool IsLive,
    string StatusMessage,
    DateTimeOffset AsOfUtc);

public sealed record HrmsIdentityAuditDto(
    long Id,
    string? TenantKey,
    string? ActorUserId,
    string Action,
    string SubjectType,
    string SubjectId,
    string? DetailJson,
    DateTimeOffset OccurredUtc);
