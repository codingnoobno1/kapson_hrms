using Vispl.HRManagement.Contracts.Admin;

namespace Vispl.HRManagement.BM.ITF.Admin;

public interface IKapmanageSummaryService
{
    Task<KapmanageHrmsSummaryDto> GetSummaryAsync(string tenantKey, CancellationToken cancellationToken = default);
}
