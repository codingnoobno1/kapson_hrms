using Vispl.HRManagement.Contracts.Admin;

namespace Vispl.HRManagement.DL.ITF.Admin;

public interface IKapmanageSummaryRepository
{
    Task<KapmanageHrmsSummaryDto> GetSummaryAsync(string tenantKey, CancellationToken cancellationToken = default);
}
