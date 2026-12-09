using Microsoft.AspNetCore.Mvc;
using Vispl.HRManagement.Api.Shared;
using Vispl.HRManagement.BM.ITF.Mobile;
using Vispl.HRManagement.Contracts.Mobile.Payroll;
using Vispl.HRManagement.Contracts.Mobile.Shared;

namespace Vispl.HRManagement.Api.Employee.Controllers;

[Route("api/mobile/v1/loans/{loanId:long}")]
public sealed class LoanLifecycleController(ILoanLifecycleService loanLifecycle) : MobileApiControllerBase
{
    [HttpGet("sureties")]
    public async Task<ActionResult<ApiEnvelope<IReadOnlyList<LoanSuretyDto>>>> Sureties(long loanId, CancellationToken ct) =>
        OkEnvelope(await loanLifecycle.GetSuretiesAsync(Caller, loanId, ct));

    [HttpPost("sureties")]
    public async Task<ActionResult<ApiEnvelope<MutationResultDto>>> AddSurety(
        long loanId, [FromBody] AddLoanSuretyRequest request, CancellationToken ct) =>
        MutationEnvelope(await loanLifecycle.AddSuretyAsync(Caller, loanId, request, ct));

    [HttpGet("approvals")]
    public async Task<ActionResult<ApiEnvelope<IReadOnlyList<LoanApprovalActionDto>>>> Approvals(long loanId, CancellationToken ct) =>
        OkEnvelope(await loanLifecycle.GetApprovalActionsAsync(Caller, loanId, ct));

    [HttpPost("approvals")]
    public async Task<ActionResult<ApiEnvelope<MutationResultDto>>> AddApproval(
        long loanId, [FromBody] AddLoanApprovalActionRequest request, CancellationToken ct) =>
        MutationEnvelope(await loanLifecycle.AddApprovalActionAsync(Caller, loanId, request, ct));

    [HttpGet("clearances")]
    public async Task<ActionResult<ApiEnvelope<IReadOnlyList<LoanClearanceDto>>>> Clearances(long loanId, CancellationToken ct) =>
        OkEnvelope(await loanLifecycle.GetClearancesAsync(Caller, loanId, ct));

    [HttpPost("clearances")]
    public async Task<ActionResult<ApiEnvelope<MutationResultDto>>> AddClearance(
        long loanId, [FromBody] AddLoanClearanceRequest request, CancellationToken ct) =>
        MutationEnvelope(await loanLifecycle.AddClearanceAsync(Caller, loanId, request, ct));
}
