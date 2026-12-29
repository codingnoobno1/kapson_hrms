using Vispl.HRManagement.VO.Admin;

namespace Vispl.HRManagement.DL.ITF.Admin;

public interface IMasterOptionRepository
{
    Task<IReadOnlyList<MasterOptionRecord>> GetAllAsync(string tenantKey, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MasterOptionRecord>> GetActiveAsync(string tenantKey, string category, CancellationToken cancellationToken = default);
    Task<long> UpsertAsync(MasterOptionRecord option, CancellationToken cancellationToken = default);

    /// <summary>How many records of each kind store this value; kinds with none are left out.</summary>
    Task<IReadOnlyList<(string Kind, int Count)>> GetUsageAsync(MasterOptionRecord option, CancellationToken cancellationToken = default);

    /// <summary>Removes the rows together, and remembers them so startup seeding does not bring them back.</summary>
    Task DeleteAsync(string tenantKey, IReadOnlyCollection<long> ids, CancellationToken cancellationToken = default);
}
