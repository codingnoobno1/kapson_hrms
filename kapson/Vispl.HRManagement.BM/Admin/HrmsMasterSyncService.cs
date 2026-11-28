using Vispl.HRManagement.BM.ITF.Admin;
using Vispl.HRManagement.Contracts.Admin;
using Vispl.HRManagement.DL.ITF.Admin;

namespace Vispl.HRManagement.BM.Admin;

public sealed class HrmsMasterSyncService(IHrmsMasterSyncRepository repository) : IHrmsMasterSyncService
{
    public Task<OrgMasterSyncResultDto> SyncOrgMastersAsync(OrgMasterSyncRequest request, CancellationToken cancellationToken = default) =>
        repository.SyncOrgMastersAsync(request, cancellationToken);

    public Task<TenantPolicySyncResultDto> SyncTenantPolicyAsync(TenantPolicySyncRequest request, CancellationToken cancellationToken = default) =>
        repository.SyncTenantPolicyAsync(request, cancellationToken);

    public Task<IReadOnlyList<SyncedLocationOptionDto>> GetActiveLocationsAsync(string tenantKey, CancellationToken cancellationToken = default) =>
        repository.GetActiveLocationsAsync(tenantKey, cancellationToken);
}
