using Microsoft.EntityFrameworkCore;
using Vispl.HRManagement.DL.ITF.Admin;
using Vispl.HRManagement.DL.Shared;
using Vispl.HRManagement.VO.Admin;

namespace Vispl.HRManagement.DL.Admin;

public sealed class HrAuditRepository(HrManagementDbContext dbContext) : IHrAuditRepository
{
    public async Task<IReadOnlyList<HrAuditLogRecord>> QueryAsync(
        string tenantKey, string? entityName, string? entityId, int limit = 50, CancellationToken cancellationToken = default)
    {
        var query = dbContext.AuditLogs.AsNoTracking().Where(x => x.TenantKey == tenantKey);
        if (!string.IsNullOrWhiteSpace(entityName)) query = query.Where(x => x.EntityName == entityName.Trim());
        if (!string.IsNullOrWhiteSpace(entityId)) query = query.Where(x => x.EntityId == entityId.Trim());
        var rows = await query.OrderByDescending(x => x.OccurredUtc).Take(Math.Clamp(limit, 1, 200)).ToListAsync(cancellationToken);
        return rows.Select(x => new HrAuditLogRecord(
            x.Id, x.TenantKey, x.SchemaName, x.EntityName, x.EntityId, x.Action,
            x.ActorUserId, x.ActorName, x.OldValuesJson, x.NewValuesJson, x.IpAddress, x.OccurredUtc)).ToList();
    }

    public async Task<long> AddAsync(
        HrAuditLogRecord record, CancellationToken cancellationToken = default)
    {
        var entity = new HrAuditLogEntity
        {
            TenantKey = record.TenantKey,
            SchemaName = record.SchemaName,
            EntityName = record.EntityName,
            EntityId = record.EntityId,
            Action = record.Action,
            ActorUserId = record.ActorUserId,
            ActorName = record.ActorName,
            OldValuesJson = record.OldValuesJson,
            NewValuesJson = record.NewValuesJson,
            IpAddress = record.IpAddress,
            OccurredUtc = record.OccurredUtc
        };
        dbContext.AuditLogs.Add(entity);
        await dbContext.SaveChangesAsync(cancellationToken);
        return entity.Id;
    }
}
