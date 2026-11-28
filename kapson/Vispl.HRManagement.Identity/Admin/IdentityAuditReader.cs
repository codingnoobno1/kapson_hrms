using Microsoft.EntityFrameworkCore;
using Vispl.HRManagement.Contracts.Admin;

namespace Vispl.HRManagement.Identity.Admin;

public interface IIdentityAuditReader
{
    Task<IReadOnlyList<HrmsIdentityAuditDto>> GetRecentAsync(
        string tenantKey,
        int take = 50,
        CancellationToken cancellationToken = default);
}

public sealed class IdentityAuditReader(AdminIdentityDbContext dbContext) : IIdentityAuditReader
{
    public async Task<IReadOnlyList<HrmsIdentityAuditDto>> GetRecentAsync(
        string tenantKey,
        int take = 50,
        CancellationToken cancellationToken = default)
    {
        var cleanTenant = string.IsNullOrWhiteSpace(tenantKey) ? "kapson" : tenantKey.Trim().ToLowerInvariant();
        var limit = Math.Clamp(take, 1, 200);

        return await dbContext.IdentityAudits
            .AsNoTracking()
            .Where(a => a.TenantKey == cleanTenant || a.TenantKey == null)
            .OrderByDescending(a => a.OccurredUtc)
            .ThenByDescending(a => a.Id)
            .Take(limit)
            .Select(a => new HrmsIdentityAuditDto(
                a.Id,
                a.TenantKey,
                a.ActorUserId,
                a.Action,
                a.SubjectType,
                a.SubjectId,
                a.DetailJson,
                a.OccurredUtc))
            .ToListAsync(cancellationToken);
    }
}
