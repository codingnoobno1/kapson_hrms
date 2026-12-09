using Vispl.HRManagement.Contracts.Mobile.Payroll;
using Vispl.HRManagement.Contracts.Mobile.Shared;

namespace Vispl.HRManagement.BM.ITF.Mobile;

public interface ILoanLifecycleService
{
    Task<IReadOnlyList<LoanSuretyDto>> GetSuretiesAsync(MobileCallerContext caller, long loanId, CancellationToken ct);
    Task<MutationResultDto> AddSuretyAsync(MobileCallerContext caller, long loanId, AddLoanSuretyRequest request, CancellationToken ct);

    Task<IReadOnlyList<LoanApprovalActionDto>> GetApprovalActionsAsync(MobileCallerContext caller, long loanId, CancellationToken ct);
    Task<MutationResultDto> AddApprovalActionAsync(MobileCallerContext caller, long loanId, AddLoanApprovalActionRequest request, CancellationToken ct);

    Task<IReadOnlyList<LoanClearanceDto>> GetClearancesAsync(MobileCallerContext caller, long loanId, CancellationToken ct);
    Task<MutationResultDto> AddClearanceAsync(MobileCallerContext caller, long loanId, AddLoanClearanceRequest request, CancellationToken ct);
}
