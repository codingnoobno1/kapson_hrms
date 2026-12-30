using System.Globalization;
using Vispl.HRManagement.BM.ITF.Mobile;
using Vispl.HRManagement.Contracts.Mobile.Operations;
using Vispl.HRManagement.DL.ITF.Admin;
using Vispl.HRManagement.VO.Admin;

namespace Vispl.HRManagement.BM.Mobile;

public sealed class HrSupportTicketService(
    ISupportTicketRepository tickets,
    IHrAuditService audit) : IHrSupportTicketService
{
    public async Task<IReadOnlyList<HrSupportTicketDto>> ListAsync(
        MobileCallerContext caller, long? employeeId, string? status, CancellationToken ct)
    {
        var rows = await tickets.ListAsync(caller.TenantKey, employeeId, status, ct);
        return rows.Select(Map).ToList();
    }

    public async Task<HrSupportTicketDto> CreateAsync(
        MobileCallerContext caller, CreateHrSupportTicketRequest request, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        long? empId = request.EmployeeId is > 0
            ? request.EmployeeId
            : (long.TryParse(caller.EmployeeId, out var callerEmpId) && callerEmpId > 0 ? callerEmpId : null);
        var ticketNo = $"TKT-{now:yyyyMMdd}-{Random.Shared.Next(1000, 9999)}";
        var record = new SupportTicketRecord(
            0, caller.TenantKey, ticketNo, empId,
            string.IsNullOrWhiteSpace(request.Category) ? "General" : request.Category.Trim(),
            request.Subject.Trim(), request.Description.Trim(),
            string.IsNullOrWhiteSpace(request.Priority) ? "Normal" : request.Priority.Trim(),
            "Open", null, null, now, null);

        var id = await tickets.CreateAsync(record, ct);
        await audit.LogChangeAsync(caller, "platform", "SupportTickets", id.ToString(CultureInfo.InvariantCulture), "Create", null, new { ticketNo, request.Subject }, ct);
        return Map(record with { Id = id });
    }

    public async Task<HrSupportTicketDto?> ResolveAsync(
        MobileCallerContext caller, long ticketId, ResolveHrSupportTicketRequest request, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var updated = await tickets.ResolveAsync(
            caller.TenantKey, ticketId, request.Status.Trim(), request.ResolutionNotes?.Trim(),
            request.AssignedToUserId?.Trim() ?? caller.UserId, now, ct);
        if (updated is null) return null;

        await audit.LogChangeAsync(caller, "platform", "SupportTickets", ticketId.ToString(CultureInfo.InvariantCulture), request.Status.Trim(), null, request, ct);
        return Map(updated);
    }

    private static HrSupportTicketDto Map(SupportTicketRecord x) => new(
        x.Id.ToString(CultureInfo.InvariantCulture), x.TicketNumber, x.EmployeeId, x.Category,
        x.Subject, x.Description, x.Priority, x.Status, x.AssignedToUserId,
        x.ResolutionNotes, x.CreatedUtc, x.ResolvedUtc);
}
