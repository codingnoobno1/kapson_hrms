using Microsoft.AspNetCore.Mvc;
using Vispl.HRManagement.Api.Shared;
using Vispl.HRManagement.BM.ITF.Mobile;
using Vispl.HRManagement.Contracts.Mobile.Operations;
using Vispl.HRManagement.Contracts.Mobile.Shared;

namespace Vispl.HRManagement.Api.Shared.Controllers;

[Route("api/mobile/v1/loans/{loanId:long}")]
public sealed class LoanExtensionsController(IPhase3DomainService service) : MobileApiControllerBase
{
    [HttpGet("sureties")]
    public async Task<ActionResult<ApiEnvelope<IReadOnlyList<LoanSuretyDto>>>> Sureties(long loanId, CancellationToken ct) =>
        OkEnvelope(await service.GetLoanSuretiesAsync(Caller, loanId, ct));

    [HttpPost("sureties")]
    public async Task<ActionResult<ApiEnvelope<MutationResultDto>>> AddSurety(
        long loanId, [FromBody] AddLoanSuretyRequest request, CancellationToken ct) =>
        MutationEnvelope(await service.AddLoanSuretyAsync(Caller, loanId, request, ct));

    [HttpGet("approvals")]
    public async Task<ActionResult<ApiEnvelope<IReadOnlyList<LoanApprovalActionDto>>>> Approvals(long loanId, CancellationToken ct) =>
        OkEnvelope(await service.GetLoanApprovalActionsAsync(Caller, loanId, ct));

    [HttpPost("approvals")]
    public async Task<ActionResult<ApiEnvelope<MutationResultDto>>> AddApproval(
        long loanId, [FromBody] AddLoanApprovalActionRequest request, CancellationToken ct) =>
        MutationEnvelope(await service.AddLoanApprovalActionAsync(Caller, loanId, request, ct));

    [HttpGet("clearances")]
    public async Task<ActionResult<ApiEnvelope<IReadOnlyList<LoanClearanceDto>>>> Clearances(long loanId, CancellationToken ct) =>
        OkEnvelope(await service.GetLoanClearancesAsync(Caller, loanId, ct));

    [HttpPost("clearances")]
    public async Task<ActionResult<ApiEnvelope<MutationResultDto>>> AddClearance(
        long loanId, [FromBody] AddLoanClearanceRequest request, CancellationToken ct) =>
        MutationEnvelope(await service.AddLoanClearanceAsync(Caller, loanId, request, ct));
}

[Route("api/mobile/v1/hr-tickets")]
public sealed class HrSupportTicketsController(IPhase3DomainService service) : MobileApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiEnvelope<IReadOnlyList<HrSupportTicketDto>>>> List(
        [FromQuery] long? employeeId, [FromQuery] string? status, CancellationToken ct) =>
        OkEnvelope(await service.ListSupportTicketsAsync(Caller, employeeId, status, ct));

    [HttpPost]
    public async Task<ActionResult<ApiEnvelope<HrSupportTicketDto>>> Create(
        [FromBody] CreateHrSupportTicketRequest request, CancellationToken ct) =>
        OkEnvelope(await service.CreateSupportTicketAsync(Caller, request, ct));

    [HttpPost("{ticketId:long}/resolve")]
    public async Task<ActionResult<ApiEnvelope<HrSupportTicketDto>>> Resolve(
        long ticketId, [FromBody] ResolveHrSupportTicketRequest request, CancellationToken ct)
    {
        var updated = await service.ResolveSupportTicketAsync(Caller, ticketId, request, ct);
        return updated is null ? NotFound() : OkEnvelope(updated);
    }
}

[Route("api/mobile/v1/audit")]
public sealed class HrAuditLogsController(IPhase3DomainService service) : MobileApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiEnvelope<IReadOnlyList<HrAuditLogDto>>>> Query(
        [FromQuery] string? entityName, [FromQuery] string? entityId, [FromQuery] int limit = 50, CancellationToken ct = default) =>
        OkEnvelope(await service.QueryAuditLogsAsync(Caller, entityName, entityId, limit, ct));

    [HttpPost]
    public async Task<ActionResult<ApiEnvelope<MutationResultDto>>> Record(
        [FromBody] CreateHrAuditLogRequest request, CancellationToken ct) =>
        MutationEnvelope(await service.RecordAuditLogAsync(Caller, request, HttpContext.Connection.RemoteIpAddress?.ToString(), ct));
}
