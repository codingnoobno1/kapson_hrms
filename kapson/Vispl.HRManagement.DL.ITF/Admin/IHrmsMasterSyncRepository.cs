using Vispl.HRManagement.Contracts.Admin;

namespace Vispl.HRManagement.DL.ITF.Admin;

public interface IHrmsMasterSyncRepository
{
    Task<OrgMasterSyncResultDto> SyncOrgMastersAsync(OrgMasterSyncRequest request, CancellationToken cancellationToken = default);
    Task<TenantPolicySyncResultDto> SyncTenantPolicyAsync(TenantPolicySyncRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SyncedLocationOptionDto>> GetActiveLocationsAsync(string tenantKey, CancellationToken cancellationToken = default);
}
