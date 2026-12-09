using Vispl.HRManagement.Contracts.Mobile.Operations;
using Vispl.HRManagement.Contracts.Mobile.Shared;

namespace Vispl.HRManagement.BM.ITF.Mobile;

public interface IPhase3DomainService
{
    Task<IReadOnlyList<LoanSuretyDto>> GetLoanSuretiesAsync(MobileCallerContext caller, long loanId, CancellationToken ct);
    Task<MutationResultDto> AddLoanSuretyAsync(MobileCallerContext caller, long loanId, AddLoanSuretyRequest request, CancellationToken ct);

    Task<IReadOnlyList<LoanApprovalActionDto>> GetLoanApprovalActionsAsync(MobileCallerContext caller, long loanId, CancellationToken ct);
    Task<MutationResultDto> AddLoanApprovalActionAsync(MobileCallerContext caller, long loanId, AddLoanApprovalActionRequest request, CancellationToken ct);

    Task<IReadOnlyList<LoanClearanceDto>> GetLoanClearancesAsync(MobileCallerContext caller, long loanId, CancellationToken ct);
    Task<MutationResultDto> AddLoanClearanceAsync(MobileCallerContext caller, long loanId, AddLoanClearanceRequest request, CancellationToken ct);

    Task<IReadOnlyList<HrSupportTicketDto>> ListSupportTicketsAsync(MobileCallerContext caller, long? employeeId, string? status, CancellationToken ct);
    Task<HrSupportTicketDto> CreateSupportTicketAsync(MobileCallerContext caller, CreateHrSupportTicketRequest request, CancellationToken ct);
    Task<HrSupportTicketDto?> ResolveSupportTicketAsync(MobileCallerContext caller, long ticketId, ResolveHrSupportTicketRequest request, CancellationToken ct);

    Task<IReadOnlyList<HrAuditLogDto>> QueryAuditLogsAsync(MobileCallerContext caller, string? entityName, string? entityId, int limit, CancellationToken ct);
    Task<MutationResultDto> RecordAuditLogAsync(MobileCallerContext caller, CreateHrAuditLogRequest request, string? ipAddress, CancellationToken ct);
}
