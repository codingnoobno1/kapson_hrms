using Vispl.HRManagement.Contracts.Admin;

namespace Vispl.HRManagement.BM.ITF.Admin;

public interface IHrmsMasterSyncService
{
    Task<OrgMasterSyncResultDto> SyncOrgMastersAsync(OrgMasterSyncRequest request, CancellationToken cancellationToken = default);
    Task<TenantPolicySyncResultDto> SyncTenantPolicyAsync(TenantPolicySyncRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SyncedLocationOptionDto>> GetActiveLocationsAsync(string tenantKey, CancellationToken cancellationToken = default);
}

/// <summary>
/// Best-effort outbound lifecycle publisher notifying Kapson Enterprise Identity
/// when employees are hired, transferred between stores, or terminated in HRMS.
/// No-op when EnterpriseSso is disabled (Standalone VISPL HRMS mode).
/// </summary>
public interface IEnterpriseLifecyclePublisher
{
    Task PublishAsync(EnterpriseLifecycleEventDto lifecycleEvent, CancellationToken cancellationToken = default);
}
