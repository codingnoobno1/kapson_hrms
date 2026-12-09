using Vispl.HRManagement.VO.Admin;

namespace Vispl.HRManagement.DL.ITF.Admin;

public interface IPhase3DomainRepository
{
    Task<IReadOnlyList<LoanSuretyRecord>> GetLoanSuretiesAsync(string tenantKey, long loanId, CancellationToken ct = default);
    Task<long> AddLoanSuretyAsync(LoanSuretyRecord record, CancellationToken ct = default);

    Task<IReadOnlyList<LoanApprovalActionRecord>> GetLoanApprovalActionsAsync(string tenantKey, long loanId, CancellationToken ct = default);
    Task<long> AddLoanApprovalActionAsync(LoanApprovalActionRecord record, CancellationToken ct = default);

    Task<IReadOnlyList<LoanClearanceRecord>> GetLoanClearancesAsync(string tenantKey, long loanId, CancellationToken ct = default);
    Task<long> AddLoanClearanceAsync(LoanClearanceRecord record, CancellationToken ct = default);

    Task<IReadOnlyList<SupportTicketRecord>> ListSupportTicketsAsync(string tenantKey, long? employeeId, string? status, CancellationToken ct = default);
    Task<long> CreateSupportTicketAsync(SupportTicketRecord record, CancellationToken ct = default);
    Task<SupportTicketRecord?> ResolveSupportTicketAsync(string tenantKey, long ticketId, string status, string? resolutionNotes, string? assignedToUserId, DateTimeOffset resolvedUtc, CancellationToken ct = default);

    Task<IReadOnlyList<HrAuditLogRecord>> QueryAuditLogsAsync(string tenantKey, string? entityName, string? entityId, int limit = 50, CancellationToken ct = default);
    Task<long> AddAuditLogAsync(HrAuditLogRecord record, CancellationToken ct = default);
}
