using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Vispl.HRManagement.BM.ITF.Admin;
using Vispl.HRManagement.Contracts.Admin;
using Vispl.HRManagement.Identity.Admin;
using Vispl.HRManagement.Identity.Sso;

namespace Vispl.HRManagement.Api.Admin.Controllers;

/// <summary>
/// Enforces RS256 M2M Bearer JWT &amp; scope validation in the MVC Authorization stage
/// BEFORE model binding so unauthenticated callers never receive 400 schema validation leaks.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class RequireEnterpriseM2mScopeAttribute(string requiredScope) : Attribute, IAsyncAuthorizationFilter
{
    public const string VerifiedScopeItemKey = "__HrmsM2mVerifiedScope";

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var validator = context.HttpContext.RequestServices.GetService<IEnterpriseSsoTokenValidator>();
        if (validator is null)
        {
            return;
        }

        var auth = await validator.ValidateServiceTokenAsync(
            context.HttpContext.Request.Headers.Authorization.FirstOrDefault(),
            requiredScope,
            context.HttpContext.RequestAborted);

        if (!auth.Succeeded)
        {
            context.Result = new ObjectResult(new { error = auth.Error }) { StatusCode = auth.StatusCode };
            return;
        }

        context.HttpContext.Items[VerifiedScopeItemKey] = requiredScope;
    }
}

/// <summary>
/// Internal RS256 M2M endpoints for Kapmanage executive telemetry and governed master-data sync
/// (Zone B service-to-service). Rejects anonymous callers, customer tokens, candidate tokens,
/// and tokens missing the required scope (hrms.admin.read or hrms.masters.sync).
/// </summary>
[ApiController]
[Route("api/internal/v1/kapmanage")]
[AllowAnonymous]
public sealed class KapmanageIntegrationController(
    IEnterpriseSsoTokenValidator tokenValidator,
    IKapmanageSummaryService summaryService,
    IHrmsMasterSyncService? masterSyncService = null,
    IAccountingOutboxService? accountingOutbox = null,
    IIdentityAuditReader? auditReader = null) : ControllerBase
{
    [HttpGet("summary")]
    [RequireEnterpriseM2mScope("hrms.admin.read")]
    [ProducesResponseType(typeof(KapmanageHrmsSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetSummary(
        [FromQuery] string tenant = "kapson",
        CancellationToken cancellationToken = default)
    {
        if (await EnsureScopeAsync("hrms.admin.read", cancellationToken) is { } denied)
        {
            return denied;
        }

        var summary = await summaryService.GetSummaryAsync(tenant, cancellationToken);
        return Ok(summary);
    }

    [HttpPost("masters/sync")]
    [RequireEnterpriseM2mScope("hrms.masters.sync")]
    [ProducesResponseType(typeof(OrgMasterSyncResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> SyncOrgMasters(
        [FromBody] OrgMasterSyncRequest request,
        CancellationToken cancellationToken = default)
    {
        if (await EnsureScopeAsync("hrms.masters.sync", cancellationToken) is { } denied)
        {
            return denied;
        }

        if (masterSyncService is null)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "master_sync_unavailable" });
        }

        var result = await masterSyncService.SyncOrgMastersAsync(request, cancellationToken);
        return Ok(result);
    }

    [HttpPost("tenant-policy/sync")]
    [RequireEnterpriseM2mScope("hrms.masters.sync")]
    [ProducesResponseType(typeof(TenantPolicySyncResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> SyncTenantPolicy(
        [FromBody] TenantPolicySyncRequest request,
        CancellationToken cancellationToken = default)
    {
        if (await EnsureScopeAsync("hrms.masters.sync", cancellationToken) is { } denied)
        {
            return denied;
        }

        if (masterSyncService is null)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "master_sync_unavailable" });
        }

        var result = await masterSyncService.SyncTenantPolicyAsync(request, cancellationToken);
        return Ok(result);
    }

    [HttpGet("masters/locations")]
    [RequireEnterpriseM2mScope("hrms.admin.read")]
    [ProducesResponseType(typeof(IReadOnlyList<SyncedLocationOptionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetSyncedLocations(
        [FromQuery] string tenant = "kapson",
        CancellationToken cancellationToken = default)
    {
        if (await EnsureScopeAsync("hrms.admin.read", cancellationToken) is { } denied)
        {
            return denied;
        }

        if (masterSyncService is null)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "master_sync_unavailable" });
        }

        var locations = await masterSyncService.GetActiveLocationsAsync(tenant, cancellationToken);
        return Ok(locations);
    }

    [HttpGet("accounting/outbox")]
    [RequireEnterpriseM2mScope("hrms.admin.read")]
    [ProducesResponseType(typeof(IReadOnlyList<AccountingOutboxEntryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAccountingOutbox(
        [FromQuery] string tenant = "kapson",
        [FromQuery] int take = 50,
        CancellationToken cancellationToken = default)
    {
        if (await EnsureScopeAsync("hrms.admin.read", cancellationToken) is { } denied)
        {
            return denied;
        }

        if (accountingOutbox is null)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "accounting_outbox_unavailable" });
        }

        var entries = await accountingOutbox.GetOutboxAsync(tenant, take, cancellationToken);
        return Ok(entries);
    }

    [HttpPost("accounting/dispatch")]
    [RequireEnterpriseM2mScope("hrms.masters.sync")]
    [ProducesResponseType(typeof(AccountingDispatchResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> DispatchAccountingOutbox(
        [FromQuery] string? tenant = "kapson",
        CancellationToken cancellationToken = default)
    {
        if (await EnsureScopeAsync("hrms.masters.sync", cancellationToken) is { } denied)
        {
            return denied;
        }

        if (accountingOutbox is null)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "accounting_outbox_unavailable" });
        }

        var result = await accountingOutbox.DispatchPendingAsync(tenant, cancellationToken);
        return Ok(result);
    }

    [HttpGet("audits")]
    [RequireEnterpriseM2mScope("hrms.admin.read")]
    [ProducesResponseType(typeof(IReadOnlyList<HrmsIdentityAuditDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetIdentityAudits(
        [FromQuery] string tenant = "kapson",
        [FromQuery] int take = 50,
        CancellationToken cancellationToken = default)
    {
        if (await EnsureScopeAsync("hrms.admin.read", cancellationToken) is { } denied)
        {
            return denied;
        }

        if (auditReader is null)
        {
            return Ok(Array.Empty<HrmsIdentityAuditDto>());
        }

        var audits = await auditReader.GetRecentAsync(tenant, take, cancellationToken);
        return Ok(audits);
    }

    private async Task<IActionResult?> EnsureScopeAsync(string requiredScope, CancellationToken cancellationToken)
    {
        if (HttpContext?.Items.TryGetValue(RequireEnterpriseM2mScopeAttribute.VerifiedScopeItemKey, out var verified) == true &&
            string.Equals(verified as string, requiredScope, StringComparison.Ordinal))
        {
            return null;
        }

        var auth = await tokenValidator.ValidateServiceTokenAsync(
            Request.Headers.Authorization.FirstOrDefault(),
            requiredScope,
            cancellationToken);

        return auth.Succeeded
            ? null
            : StatusCode(auth.StatusCode, new { error = auth.Error });
    }
}
