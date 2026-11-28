using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Vispl.HRManagement.BM.ITF.Admin;
using Vispl.HRManagement.Contracts.Admin;
using Vispl.HRManagement.Identity.Sso;

namespace Vispl.HRManagement.Api.Admin.Controllers;

/// <summary>
/// Internal RS256 M2M endpoints for Kapmanage executive telemetry (Zone B service-to-service).
/// Rejects anonymous callers, customer tokens, candidate tokens, and tokens missing scope hrms.admin.read.
/// </summary>
[ApiController]
[Route("api/internal/v1/kapmanage")]
[AllowAnonymous]
public sealed class KapmanageIntegrationController(
    IEnterpriseSsoTokenValidator tokenValidator,
    IKapmanageSummaryService summaryService) : ControllerBase
{
    [HttpGet("summary")]
    [ProducesResponseType(typeof(KapmanageHrmsSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetSummary(
        [FromQuery] string tenant = "kapson",
        CancellationToken cancellationToken = default)
    {
        var auth = await tokenValidator.ValidateServiceTokenAsync(
            Request.Headers.Authorization.FirstOrDefault(),
            "hrms.admin.read",
            cancellationToken);

        if (!auth.Succeeded)
        {
            return StatusCode(auth.StatusCode, new { error = auth.Error });
        }

        var summary = await summaryService.GetSummaryAsync(tenant, cancellationToken);
        return Ok(summary);
    }
}
