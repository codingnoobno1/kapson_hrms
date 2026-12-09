using Vispl.HRManagement.Contracts.Mobile.Operations;
using Vispl.HRManagement.Contracts.Mobile.Shared;

namespace Vispl.HRManagement.BM.ITF.Mobile;

public interface IHrAuditService
{
    Task<IReadOnlyList<HrAuditLogDto>> QueryAsync(MobileCallerContext caller, string? entityName, string? entityId, int limit, CancellationToken ct);
    Task<MutationResultDto> RecordAsync(MobileCallerContext caller, CreateHrAuditLogRequest request, string? ipAddress, CancellationToken ct);
    Task LogChangeAsync(MobileCallerContext caller, string schemaName, string entityName, string entityId, string action, object? oldValues, object? newValues, CancellationToken ct);
}
