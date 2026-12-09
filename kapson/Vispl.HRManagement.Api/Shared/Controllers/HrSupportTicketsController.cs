using Microsoft.AspNetCore.Mvc;
using Vispl.HRManagement.Api.Shared;
using Vispl.HRManagement.BM.ITF.Mobile;
using Vispl.HRManagement.Contracts.Mobile.Operations;
using Vispl.HRManagement.Contracts.Mobile.Shared;

namespace Vispl.HRManagement.Api.Shared.Controllers;

[Route("api/mobile/v1/hr-tickets")]
public sealed class HrSupportTicketsController(IHrSupportTicketService tickets) : MobileApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiEnvelope<IReadOnlyList<HrSupportTicketDto>>>> List(
        [FromQuery] long? employeeId, [FromQuery] string? status, CancellationToken ct) =>
        OkEnvelope(await tickets.ListAsync(Caller, employeeId, status, ct));

    [HttpPost]
    public async Task<ActionResult<ApiEnvelope<HrSupportTicketDto>>> Create(
        [FromBody] CreateHrSupportTicketRequest request, CancellationToken ct) =>
        OkEnvelope(await tickets.CreateAsync(Caller, request, ct));

    [HttpPost("{ticketId:long}/resolve")]
    public async Task<ActionResult<ApiEnvelope<HrSupportTicketDto>>> Resolve(
        long ticketId, [FromBody] ResolveHrSupportTicketRequest request, CancellationToken ct)
    {
        var updated = await tickets.ResolveAsync(Caller, ticketId, request, ct);
        return updated is null ? NotFound() : OkEnvelope(updated);
    }
}
