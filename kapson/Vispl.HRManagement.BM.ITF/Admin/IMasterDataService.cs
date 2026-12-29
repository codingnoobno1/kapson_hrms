using Vispl.HRManagement.Contracts.Admin;

namespace Vispl.HRManagement.BM.ITF.Admin;

public interface IMasterDataService
{
    Task<IReadOnlyList<MasterOptionDto>> GetAllAsync(string tenantKey, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MasterOptionDto>> GetActiveAsync(string tenantKey, string category, CancellationToken cancellationToken = default);
    Task<long> SaveAsync(MasterOptionDto option, CancellationToken cancellationToken = default);

    /// <summary>
    /// Erases the value for good. Throws <see cref="MasterInUseException"/>, changing nothing, while
    /// any employee, job, payroll or other record still uses it.
    /// </summary>
    Task DeleteAsync(string tenantKey, long id, CancellationToken cancellationToken = default);
}
