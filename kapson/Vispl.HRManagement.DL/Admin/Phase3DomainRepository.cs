using Microsoft.EntityFrameworkCore;
using Vispl.HRManagement.DL.ITF.Admin;
using Vispl.HRManagement.DL.Shared;
using Vispl.HRManagement.VO.Admin;

namespace Vispl.HRManagement.DL.Admin;

public sealed class Phase3DomainRepository(HrManagementDbContext dbContext) : IPhase3DomainRepository
{
    public async Task<IReadOnlyList<LoanSuretyRecord>> GetLoanSuretiesAsync(string tenantKey, long loanId, CancellationToken ct = default)
    {
        var rows = await dbContext.LoanSureties.AsNoTracking()
            .Where(x => x.TenantKey == tenantKey && x.LoanId == loanId)
            .OrderByDescending(x => x.IsPrimary).ThenBy(x => x.Id)
            .ToListAsync(ct);
        return rows.Select(x => new LoanSuretyRecord(
            x.Id, x.TenantKey, x.LoanId, x.SuretyName, x.Relation, x.PhoneNumber, x.Address, x.IsPrimary, x.CreatedUtc)).ToList();
    }

    public async Task<long> AddLoanSuretyAsync(LoanSuretyRecord record, CancellationToken ct = default)
    {
        var entity = new LoanSuretyEntity
        {
            TenantKey = record.TenantKey,
            LoanId = record.LoanId,
            SuretyName = record.SuretyName,
            Relation = record.Relation,
            PhoneNumber = record.PhoneNumber,
            Address = record.Address,
            IsPrimary = record.IsPrimary,
            CreatedUtc = record.CreatedUtc
        };
        dbContext.LoanSureties.Add(entity);
        await dbContext.SaveChangesAsync(ct);
        return entity.Id;
    }

    public async Task<IReadOnlyList<LoanApprovalActionRecord>> GetLoanApprovalActionsAsync(string tenantKey, long loanId, CancellationToken ct = default)
    {
        var rows = await dbContext.LoanApprovalActions.AsNoTracking()
            .Where(x => x.TenantKey == tenantKey && x.LoanId == loanId)
            .OrderBy(x => x.StepOrder).ThenBy(x => x.ActedUtc)
            .ToListAsync(ct);
        return rows.Select(x => new LoanApprovalActionRecord(
            x.Id, x.TenantKey, x.LoanId, x.StepOrder, x.ApproverUserId, x.ApproverName, x.Action, x.Remarks, x.ActedUtc)).ToList();
    }

    public async Task<long> AddLoanApprovalActionAsync(LoanApprovalActionRecord record, CancellationToken ct = default)
    {
        var entity = new LoanApprovalActionEntity
        {
            TenantKey = record.TenantKey,
            LoanId = record.LoanId,
            StepOrder = record.StepOrder,
            ApproverUserId = record.ApproverUserId,
            ApproverName = record.ApproverName,
            Action = record.Action,
            Remarks = record.Remarks,
            ActedUtc = record.ActedUtc
        };
        dbContext.LoanApprovalActions.Add(entity);
        await dbContext.SaveChangesAsync(ct);
        return entity.Id;
    }

    public async Task<IReadOnlyList<LoanClearanceRecord>> GetLoanClearancesAsync(string tenantKey, long loanId, CancellationToken ct = default)
    {
        var rows = await dbContext.LoanClearanceRecords.AsNoTracking()
            .Where(x => x.TenantKey == tenantKey && x.LoanId == loanId)
            .OrderByDescending(x => x.PaymentDate).ThenByDescending(x => x.Id)
            .ToListAsync(ct);
        return rows.Select(x => new LoanClearanceRecord(
            x.Id, x.TenantKey, x.LoanId, x.AmountPaid, x.PaymentDate, x.PaymentMethod,
            x.ReferenceChequeNo, x.Remarks, x.RecordedBy, x.RecordedUtc)).ToList();
    }

    public async Task<long> AddLoanClearanceAsync(LoanClearanceRecord record, CancellationToken ct = default)
    {
        var entity = new LoanClearanceRecordEntity
        {
            TenantKey = record.TenantKey,
            LoanId = record.LoanId,
            AmountPaid = record.AmountPaid,
            PaymentDate = record.PaymentDate,
            PaymentMethod = record.PaymentMethod,
            ReferenceChequeNo = record.ReferenceChequeNo,
            Remarks = record.Remarks,
            RecordedBy = record.RecordedBy,
            RecordedUtc = record.RecordedUtc
        };
        dbContext.LoanClearanceRecords.Add(entity);
        await dbContext.SaveChangesAsync(ct);
        return entity.Id;
    }

    public async Task<IReadOnlyList<SupportTicketRecord>> ListSupportTicketsAsync(string tenantKey, long? employeeId, string? status, CancellationToken ct = default)
    {
        var query = dbContext.SupportTickets.AsNoTracking().Where(x => x.TenantKey == tenantKey);
        if (employeeId.HasValue) query = query.Where(x => x.EmployeeId == employeeId.Value);
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(x => x.Status == status.Trim());
        var rows = await query.OrderByDescending(x => x.CreatedUtc).Take(100).ToListAsync(ct);
        return rows.Select(MapTicket).ToList();
    }

    public async Task<long> CreateSupportTicketAsync(SupportTicketRecord record, CancellationToken ct = default)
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
        await dbContext.SaveChangesAsync(ct);
        return entity.Id;
    }

    public async Task<SupportTicketRecord?> ResolveSupportTicketAsync(
        string tenantKey, long ticketId, string status, string? resolutionNotes, string? assignedToUserId, DateTimeOffset resolvedUtc, CancellationToken ct = default)
    {
        var entity = await dbContext.SupportTickets
            .FirstOrDefaultAsync(x => x.TenantKey == tenantKey && x.Id == ticketId, ct);
        if (entity is null) return null;

        entity.Status = status;
        entity.ResolutionNotes = resolutionNotes;
        if (!string.IsNullOrWhiteSpace(assignedToUserId)) entity.AssignedToUserId = assignedToUserId;
        if (status is "Resolved" or "Closed") entity.ResolvedUtc = resolvedUtc;

        await dbContext.SaveChangesAsync(ct);
        return MapTicket(entity);
    }

    public async Task<IReadOnlyList<HrAuditLogRecord>> QueryAuditLogsAsync(string tenantKey, string? entityName, string? entityId, int limit = 50, CancellationToken ct = default)
    {
        var query = dbContext.AuditLogs.AsNoTracking().Where(x => x.TenantKey == tenantKey);
        if (!string.IsNullOrWhiteSpace(entityName)) query = query.Where(x => x.EntityName == entityName.Trim());
        if (!string.IsNullOrWhiteSpace(entityId)) query = query.Where(x => x.EntityId == entityId.Trim());
        var rows = await query.OrderByDescending(x => x.OccurredUtc).Take(Math.Clamp(limit, 1, 200)).ToListAsync(ct);
        return rows.Select(x => new HrAuditLogRecord(
            x.Id, x.TenantKey, x.SchemaName, x.EntityName, x.EntityId, x.Action,
            x.ActorUserId, x.ActorName, x.OldValuesJson, x.NewValuesJson, x.IpAddress, x.OccurredUtc)).ToList();
    }

    public async Task<long> AddAuditLogAsync(HrAuditLogRecord record, CancellationToken ct = default)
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
        await dbContext.SaveChangesAsync(ct);
        return entity.Id;
    }

    private static SupportTicketRecord MapTicket(SupportTicketEntity x) => new(
        x.Id, x.TenantKey, x.TicketNumber, x.EmployeeId, x.Category, x.Subject, x.Description,
        x.Priority, x.Status, x.AssignedToUserId, x.ResolutionNotes, x.CreatedUtc, x.ResolvedUtc);
}
