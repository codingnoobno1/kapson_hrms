using Vispl.HRManagement.VO.Admin;

namespace Vispl.HRManagement.DL.ITF.Admin;

public interface IHrAuditRepository
{
    Task<IReadOnlyList<HrAuditLogRecord>> QueryAsync(
        string tenantKey, string? entityName, string? entityId, int limit = 50, CancellationToken cancellationToken = default);

    Task<long> AddAsync(
        HrAuditLogRecord record, CancellationToken cancellationToken = default);
}
