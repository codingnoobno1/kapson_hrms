using System.Globalization;
using System.Text.Json;
using Vispl.HRManagement.BM.ITF.Mobile;
using Vispl.HRManagement.Contracts.Mobile.Operations;
using Vispl.HRManagement.Contracts.Mobile.Shared;
using Vispl.HRManagement.DL.ITF.Admin;
using Vispl.HRManagement.VO.Admin;

namespace Vispl.HRManagement.BM.Mobile;

public sealed class Phase3DomainService(IPhase3DomainRepository repo) : IPhase3DomainService
{
    public async Task<IReadOnlyList<LoanSuretyDto>> GetLoanSuretiesAsync(MobileCallerContext caller, long loanId, CancellationToken ct)
    {
        var rows = await repo.GetLoanSuretiesAsync(caller.TenantKey, loanId, ct);
        return rows.Select(x => new LoanSuretyDto(
            x.Id.ToString(CultureInfo.InvariantCulture), x.LoanId, x.SuretyName, x.Relation,
            x.PhoneNumber, x.Address, x.IsPrimary, x.CreatedUtc)).ToList();
    }

    public async Task<MutationResultDto> AddLoanSuretyAsync(MobileCallerContext caller, long loanId, AddLoanSuretyRequest request, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var id = await repo.AddLoanSuretyAsync(new LoanSuretyRecord(
            0, caller.TenantKey, loanId, request.SuretyName.Trim(), request.Relation?.Trim(),
            request.PhoneNumber?.Trim(), request.Address?.Trim(), request.IsPrimary, now), ct);
        await WriteAuditAsync(caller, "payroll", "LoanSureties", id.ToString(CultureInfo.InvariantCulture), "Create", null, request, now, ct);
        return new MutationResultDto(id.ToString(CultureInfo.InvariantCulture), "Saved", null, now, $"Surety '{request.SuretyName.Trim()}' recorded.");
    }

    public async Task<IReadOnlyList<LoanApprovalActionDto>> GetLoanApprovalActionsAsync(MobileCallerContext caller, long loanId, CancellationToken ct)
    {
        var rows = await repo.GetLoanApprovalActionsAsync(caller.TenantKey, loanId, ct);
        return rows.Select(x => new LoanApprovalActionDto(
            x.Id.ToString(CultureInfo.InvariantCulture), x.LoanId, x.StepOrder, x.ApproverUserId,
            x.ApproverName, x.Action, x.Remarks, x.ActedUtc)).ToList();
    }

    public async Task<MutationResultDto> AddLoanApprovalActionAsync(MobileCallerContext caller, long loanId, AddLoanApprovalActionRequest request, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var id = await repo.AddLoanApprovalActionAsync(new LoanApprovalActionRecord(
            0, caller.TenantKey, loanId, request.StepOrder, caller.UserId, caller.UserId,
            request.Action.Trim(), request.Remarks?.Trim(), now), ct);
        await WriteAuditAsync(caller, "payroll", "LoanApprovalActions", id.ToString(CultureInfo.InvariantCulture), request.Action.Trim(), null, request, now, ct);
        return new MutationResultDto(id.ToString(CultureInfo.InvariantCulture), request.Action.Trim(), null, now, $"Loan approval step {request.StepOrder} recorded.");
    }

    public async Task<IReadOnlyList<LoanClearanceDto>> GetLoanClearancesAsync(MobileCallerContext caller, long loanId, CancellationToken ct)
    {
        var rows = await repo.GetLoanClearancesAsync(caller.TenantKey, loanId, ct);
        return rows.Select(x => new LoanClearanceDto(
            x.Id.ToString(CultureInfo.InvariantCulture), x.LoanId, x.AmountPaid, x.PaymentDate,
            x.PaymentMethod, x.ReferenceChequeNo, x.Remarks, x.RecordedBy, x.RecordedUtc)).ToList();
    }

    public async Task<MutationResultDto> AddLoanClearanceAsync(MobileCallerContext caller, long loanId, AddLoanClearanceRequest request, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var payDate = request.PaymentDate ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var id = await repo.AddLoanClearanceAsync(new LoanClearanceRecord(
            0, caller.TenantKey, loanId, request.AmountPaid, payDate,
            string.IsNullOrWhiteSpace(request.PaymentMethod) ? "BankTransfer" : request.PaymentMethod.Trim(),
            request.ReferenceChequeNo?.Trim(), request.Remarks?.Trim(), caller.UserId, now), ct);
        await WriteAuditAsync(caller, "payroll", "LoanClearanceRecords", id.ToString(CultureInfo.InvariantCulture), "Clearance", null, request, now, ct);
        return new MutationResultDto(id.ToString(CultureInfo.InvariantCulture), "Recorded", null, now, $"Clearance of {request.AmountPaid:N2} recorded.");
    }

    public async Task<IReadOnlyList<HrSupportTicketDto>> ListSupportTicketsAsync(MobileCallerContext caller, long? employeeId, string? status, CancellationToken ct)
    {
        var rows = await repo.ListSupportTicketsAsync(caller.TenantKey, employeeId, status, ct);
        return rows.Select(MapTicket).ToList();
    }

    public async Task<HrSupportTicketDto> CreateSupportTicketAsync(MobileCallerContext caller, CreateHrSupportTicketRequest request, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var empId = request.EmployeeId ?? (long.TryParse(caller.EmployeeId, out var callerEmpId) ? callerEmpId : 0L);
        var ticketNo = $"TKT-{now:yyyyMMdd}-{Random.Shared.Next(1000, 9999)}";
        var record = new SupportTicketRecord(
            0, caller.TenantKey, ticketNo, empId,
            string.IsNullOrWhiteSpace(request.Category) ? "General" : request.Category.Trim(),
            request.Subject.Trim(), request.Description.Trim(),
            string.IsNullOrWhiteSpace(request.Priority) ? "Normal" : request.Priority.Trim(),
            "Open", null, null, now, null);
        var id = await repo.CreateSupportTicketAsync(record, ct);
        await WriteAuditAsync(caller, "platform", "SupportTickets", id.ToString(CultureInfo.InvariantCulture), "Create", null, new { ticketNo, request.Subject }, now, ct);
        return MapTicket(record with { Id = id });
    }

    public async Task<HrSupportTicketDto?> ResolveSupportTicketAsync(MobileCallerContext caller, long ticketId, ResolveHrSupportTicketRequest request, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var updated = await repo.ResolveSupportTicketAsync(
            caller.TenantKey, ticketId, request.Status.Trim(), request.ResolutionNotes?.Trim(),
            request.AssignedToUserId?.Trim() ?? caller.UserId, now, ct);
        if (updated is null) return null;
        await WriteAuditAsync(caller, "platform", "SupportTickets", ticketId.ToString(CultureInfo.InvariantCulture), request.Status.Trim(), null, request, now, ct);
        return MapTicket(updated);
    }

    public async Task<IReadOnlyList<HrAuditLogDto>> QueryAuditLogsAsync(MobileCallerContext caller, string? entityName, string? entityId, int limit, CancellationToken ct)
    {
        var rows = await repo.QueryAuditLogsAsync(caller.TenantKey, entityName, entityId, limit, ct);
        return rows.Select(x => new HrAuditLogDto(
            x.Id.ToString(CultureInfo.InvariantCulture), x.SchemaName, x.EntityName, x.EntityId,
            x.Action, x.ActorUserId, x.ActorName, x.OldValuesJson, x.NewValuesJson, x.IpAddress, x.OccurredUtc)).ToList();
    }

    public async Task<MutationResultDto> RecordAuditLogAsync(MobileCallerContext caller, CreateHrAuditLogRequest request, string? ipAddress, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var id = await repo.AddAuditLogAsync(new HrAuditLogRecord(
            0, caller.TenantKey, request.SchemaName.Trim(), request.EntityName.Trim(), request.EntityId.Trim(),
            request.Action.Trim(), caller.UserId, caller.UserId,
            request.OldValuesJson, request.NewValuesJson, ipAddress, now), ct);
        return new MutationResultDto(id.ToString(CultureInfo.InvariantCulture), "Logged", null, now);
    }

    private Task WriteAuditAsync(
        MobileCallerContext caller, string schema, string entity, string entityId, string action,
        object? oldValues, object? newValues, DateTimeOffset now, CancellationToken ct) =>
        repo.AddAuditLogAsync(new HrAuditLogRecord(
            0, caller.TenantKey, schema, entity, entityId, action,
            caller.UserId, caller.UserId,
            oldValues is null ? null : JsonSerializer.Serialize(oldValues),
            newValues is null ? null : JsonSerializer.Serialize(newValues),
            null, now), ct);

    private static HrSupportTicketDto MapTicket(SupportTicketRecord x) => new(
        x.Id.ToString(CultureInfo.InvariantCulture), x.TicketNumber, x.EmployeeId, x.Category,
        x.Subject, x.Description, x.Priority, x.Status, x.AssignedToUserId,
        x.ResolutionNotes, x.CreatedUtc, x.ResolvedUtc);
}
