using Microsoft.EntityFrameworkCore;
using Vispl.HRManagement.DL.ITF.Admin;
using Vispl.HRManagement.DL.Shared;
using Vispl.HRManagement.VO.Admin;

namespace Vispl.HRManagement.DL.Admin;

public sealed class SupportTicketRepository(HrManagementDbContext dbContext) : ISupportTicketRepository
{
    public async Task<IReadOnlyList<SupportTicketRecord>> ListAsync(
        string tenantKey, long? employeeId, string? status, CancellationToken cancellationToken = default)
    {
        var query = dbContext.SupportTickets.AsNoTracking().Where(x => x.TenantKey == tenantKey);
        if (employeeId.HasValue) query = query.Where(x => x.EmployeeId == employeeId.Value);
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(x => x.Status == status.Trim());
        var rows = await query.OrderByDescending(x => x.CreatedUtc).Take(100).ToListAsync(cancellationToken);
        return rows.Select(Map).ToList();
    }

    public async Task<long> CreateAsync(
        SupportTicketRecord record, CancellationToken cancellationToken = default)
    {
        var entity = new SupportTicketEntity
        {
            TenantKey = record.TenantKey,
            TicketNumber = record.TicketNumber,
            EmployeeId = record.EmployeeId,
            Category = record.Category,
            Subject = record.Subject,
            Description = record.Description,
            Priority = record.Priority,
            Status = record.Status,
            AssignedToUserId = record.AssignedToUserId,
            ResolutionNotes = record.ResolutionNotes,
            CreatedUtc = record.CreatedUtc,
            ResolvedUtc = record.ResolvedUtc
        };
        dbContext.SupportTickets.Add(entity);
        await dbContext.SaveChangesAsync(cancellationToken);
        return entity.Id;
    }

    public async Task<SupportTicketRecord?> ResolveAsync(
        string tenantKey, long ticketId, string status, string? resolutionNotes,
        string? assignedToUserId, DateTimeOffset resolvedUtc, CancellationToken cancellationToken = default)
    {
        var entity = await dbContext.SupportTickets
            .FirstOrDefaultAsync(x => x.TenantKey == tenantKey && x.Id == ticketId, cancellationToken);
        if (entity is null) return null;

        entity.Status = status;
        entity.ResolutionNotes = resolutionNotes;
        if (!string.IsNullOrWhiteSpace(assignedToUserId)) entity.AssignedToUserId = assignedToUserId;
        if (status is "Resolved" or "Closed") entity.ResolvedUtc = resolvedUtc;

        await dbContext.SaveChangesAsync(cancellationToken);
        return Map(entity);
    }

    private static SupportTicketRecord Map(SupportTicketEntity x) => new(
        x.Id, x.TenantKey, x.TicketNumber, x.EmployeeId, x.Category, x.Subject, x.Description,
        x.Priority, x.Status, x.AssignedToUserId, x.ResolutionNotes, x.CreatedUtc, x.ResolvedUtc);
}
