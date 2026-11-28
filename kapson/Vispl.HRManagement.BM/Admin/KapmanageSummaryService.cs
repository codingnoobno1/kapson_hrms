using Vispl.HRManagement.BM.ITF.Admin;
using Vispl.HRManagement.Contracts.Admin;
using Vispl.HRManagement.DL.ITF.Admin;

namespace Vispl.HRManagement.BM.Admin;

public sealed class KapmanageSummaryService(IKapmanageSummaryRepository repository) : IKapmanageSummaryService
{
    public Task<KapmanageHrmsSummaryDto> GetSummaryAsync(string tenantKey, CancellationToken cancellationToken = default) =>
        repository.GetSummaryAsync(tenantKey, cancellationToken);
}
