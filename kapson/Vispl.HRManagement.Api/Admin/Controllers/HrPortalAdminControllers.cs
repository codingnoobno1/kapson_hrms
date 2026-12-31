using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Vispl.HRManagement.Api.Shared;
using Vispl.HRManagement.BM.ITF.Admin;
using Vispl.HRManagement.Contracts.Admin;
using Vispl.HRManagement.Contracts.Mobile.Shared;

namespace Vispl.HRManagement.Api.Admin.Controllers;

/// <summary>
/// Full HR master-data CRUD surface for decoupled web portals (Department, Gender, Qualification,
/// Skills, Location, Grade, etc.). Strictly delegates to IMasterDataService.
/// </summary>
[Route("api/hr/v1/masters")]
public sealed class HrMastersController(IMasterDataService masterDataService)
    : MobileApiControllerBase
{
    [HttpGet]
    [RequirePermission("MASTERS.VIEW")]
    [ProducesResponseType<ApiEnvelope<IReadOnlyList<MasterOptionDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiEnvelope<IReadOnlyList<MasterOptionDto>>>> ListAsync(
        [FromQuery] string? category,
        [FromQuery] bool includeInactive = true,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(TenantKey))
        {
            return TenantClaimRequired<IReadOnlyList<MasterOptionDto>>();
        }

        var all = await masterDataService.GetAllAsync(TenantKey, cancellationToken);
        IEnumerable<MasterOptionDto> query = all;

        if (!string.IsNullOrWhiteSpace(category))
        {
            var cat = category.Trim();
            query = query.Where(item => string.Equals(item.Category, cat, StringComparison.OrdinalIgnoreCase));
        }

        if (!includeInactive)
        {
            query = query.Where(item => item.IsActive);
        }

        var items = query
            .OrderBy(item => item.Category, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.SortOrder)
            .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return OkEnvelope<IReadOnlyList<MasterOptionDto>>(items);
    }

    [HttpPost]
    [RequirePermission("MASTERS.MANAGE")]
    [ProducesResponseType<ApiEnvelope<MasterSaveResultDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ApiEnvelope<MasterSaveResultDto>>> SaveAsync(
        [FromBody] MasterOptionDto request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(TenantKey))
        {
            return TenantClaimRequired<MasterSaveResultDto>();
        }

        request.TenantKey = TenantKey;

        try
        {
            var id = await masterDataService.SaveAsync(request, cancellationToken);
            return OkEnvelope(new MasterSaveResultDto(id, request.Category, request.Code.Trim().ToUpperInvariant(), request.Name.Trim()));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new ProblemDetails
            {
                Title = ex.Message,
                Status = StatusCodes.Status400BadRequest,
                Instance = HttpContext.Request.Path
            });
        }
    }

    [HttpDelete("{id:long}")]
    [RequirePermission("MASTERS.MANAGE")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteAsync(
        long id,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(TenantKey))
        {
            return Unauthorized();
        }

        try
        {
            await masterDataService.DeleteAsync(TenantKey, id, cancellationToken);
            return NoContent();
        }
        catch (MasterInUseException ex)
        {
            return Conflict(new ProblemDetails
            {
                Title = ex.Message,
                Status = StatusCodes.Status409Conflict,
                Instance = HttpContext.Request.Path
            });
        }
    }
}

public sealed record MasterSaveResultDto(long Id, string Category, string Code, string Name);

/// <summary>
/// HR Designation CRUD surface for decoupled web portals. Strictly delegates to IDesignationService.
/// </summary>
[Route("api/hr/v1/designations")]
public sealed class HrDesignationsController(IDesignationService designationService)
    : MobileApiControllerBase
{
    [HttpGet]
    [RequirePermission("MASTERS.VIEW")]
    [ProducesResponseType<ApiEnvelope<IReadOnlyList<DesignationDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiEnvelope<IReadOnlyList<DesignationDto>>>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(TenantKey))
        {
            return TenantClaimRequired<IReadOnlyList<DesignationDto>>();
        }

        var items = await designationService.GetAllAsync(TenantKey, cancellationToken);
        return OkEnvelope(items);
    }

    [HttpPost]
    [RequirePermission("MASTERS.MANAGE")]
    [ProducesResponseType<ApiEnvelope<DesignationSaveResultDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ApiEnvelope<DesignationSaveResultDto>>> SaveAsync(
        [FromBody] SaveDesignationRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(TenantKey))
        {
            return TenantClaimRequired<DesignationSaveResultDto>();
        }

        try
        {
            var id = await designationService.SaveAsync(TenantKey, request, cancellationToken);
            return OkEnvelope(new DesignationSaveResultDto(id, request.Code.Trim().ToUpperInvariant(), request.Name.Trim()));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return BadRequest(new ProblemDetails
            {
                Title = ex.Message,
                Status = StatusCodes.Status400BadRequest,
                Instance = HttpContext.Request.Path
            });
        }
    }

    [HttpDelete("{id}")]
    [RequirePermission("MASTERS.MANAGE")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(TenantKey))
        {
            return Unauthorized();
        }

        var deleted = await designationService.DeleteAsync(TenantKey, id, cancellationToken);
        return deleted ? NoContent() : NotFound();
    }
}

public sealed record DesignationSaveResultDto(string Id, string Code, string Name);

/// <summary>
/// Employee Explorer REST endpoint for decoupled HR portals (search, department, division, status).
/// </summary>
[Route("api/hr/v1/employees")]
public sealed class HrEmployeesExplorerController(IEmployeeWorkspaceService employeeWorkspace)
    : MobileApiControllerBase
{
    [HttpGet("explorer")]
    [RequirePermission("EMPLOYEES.VIEW")]
    [ProducesResponseType<ApiEnvelope<IReadOnlyList<EmployeeExplorerRowDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiEnvelope<IReadOnlyList<EmployeeExplorerRowDto>>>> ExplorerAsync(
        [FromQuery] string? search,
        [FromQuery] string? departmentCode,
        [FromQuery] string? divisionCode,
        [FromQuery] string? status,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(TenantKey))
        {
            return TenantClaimRequired<IReadOnlyList<EmployeeExplorerRowDto>>();
        }

        var rows = await employeeWorkspace.GetExplorerAsync(
            Caller,
            new EmployeeExplorerQuery
            {
                Search = search,
                DepartmentCode = departmentCode,
                DivisionCode = divisionCode,
                Status = status
            },
            cancellationToken);

        return OkEnvelope(rows);
    }
}
