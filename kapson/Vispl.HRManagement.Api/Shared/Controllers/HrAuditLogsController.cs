using Microsoft.AspNetCore.Mvc;
using Vispl.HRManagement.Api.Shared;
using Vispl.HRManagement.BM.ITF.Mobile;
using Vispl.HRManagement.Contracts.Mobile.Operations;
using Vispl.HRManagement.Contracts.Mobile.Shared;

namespace Vispl.HRManagement.Api.Shared.Controllers;

[Route("api/mobile/v1/audit")]
public sealed class HrAuditLogsController(IHrAuditService audit) : MobileApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiEnvelope<IReadOnlyList<HrAuditLogDto>>>> Query(
        [FromQuery] string? entityName, [FromQuery] string? entityId, [FromQuery] int limit = 50, CancellationToken ct = default) =>
        OkEnvelope(await audit.QueryAsync(Caller, entityName, entityId, limit, ct));

    [HttpPost]
    public async Task<ActionResult<ApiEnvelope<MutationResultDto>>> Record(
        [FromBody] CreateHrAuditLogRequest request, CancellationToken ct) =>
        MutationEnvelope(await audit.RecordAsync(Caller, request, HttpContext.Connection.RemoteIpAddress?.ToString(), ct));
}
