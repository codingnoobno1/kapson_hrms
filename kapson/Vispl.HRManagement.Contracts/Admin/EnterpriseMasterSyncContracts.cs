namespace Vispl.HRManagement.Contracts.Admin;

public sealed record OrgMasterSyncItemDto(
    string Code,
    string Name,
    string? ParentCode,
    string? Description,
    bool IsActive,
    int SortOrder);

public sealed record OrgMasterSyncRequest(
    string TenantKey,
    IReadOnlyList<OrgMasterSyncItemDto> Companies,
    IReadOnlyList<OrgMasterSyncItemDto> Locations,
    IReadOnlyList<OrgMasterSyncItemDto> CostCentres);

public sealed record OrgMasterSyncResultDto(
    string TenantKey,
    int CompaniesUpserted,
    int LocationsUpserted,
    int CostCentresUpserted,
    int TotalActiveLocations,
    DateTimeOffset SyncedUtc);

public sealed record TenantPolicySyncRequest(
    string TenantKey,
    string? DisplayName,
    bool IsActive,
    bool HrPortalEnabled);

public sealed record TenantPolicySyncResultDto(
    string TenantKey,
    bool IsActive,
    bool HrPortalEnabled,
    DateTimeOffset UpdatedUtc);

public sealed record SyncedLocationOptionDto(
    string Code,
    string Name,
    string? ParentCode,
    string? Description,
    bool IsActive);

/// <summary>
/// Outbound workforce lifecycle event pushed from VISPL HRMS to Kapson Enterprise Identity
/// (hrms.employee.hired.v1, hrms.employee.transferred.v1, hrms.employee.terminated.v1).
/// </summary>
public sealed record EnterpriseLifecycleEventDto(
    string IdempotencyKey,
    string EventType,
    string TenantKey,
    string EmployeeNumber,
    string DisplayName,
    string? Email,
    string? DepartmentCode,
    string? LocationCode,
    string? CompanyCode,
    bool IsManager,
    string? Reason,
    DateTimeOffset OccurredUtc);

public static class EnterpriseLifecycleEventTypes
{
    public const string EmployeeHired = "hrms.employee.hired.v1";
    public const string EmployeeTransferred = "hrms.employee.transferred.v1";
    public const string EmployeeTerminated = "hrms.employee.terminated.v1";
}
