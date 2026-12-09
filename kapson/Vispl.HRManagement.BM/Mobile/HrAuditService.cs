using System.Globalization;
using System.Text.Json;
using Vispl.HRManagement.BM.ITF.Mobile;
using Vispl.HRManagement.Contracts.Mobile.Operations;
using Vispl.HRManagement.Contracts.Mobile.Shared;
using Vispl.HRManagement.DL.ITF.Admin;
using Vispl.HRManagement.VO.Admin;

namespace Vispl.HRManagement.BM.Mobile;

public sealed class HrAuditService(IHrAuditRepository auditRepo) : IHrAuditService
{
    public async Task<IReadOnlyList<HrAuditLogDto>> QueryAsync(
        MobileCallerContext caller, string? entityName, string? entityId, int limit, CancellationToken ct)
    {
        var rows = await auditRepo.QueryAsync(caller.TenantKey, entityName, entityId, limit, ct);
        return rows.Select(x => new HrAuditLogDto(
            x.Id.ToString(CultureInfo.InvariantCulture), x.SchemaName, x.EntityName, x.EntityId,
            x.Action, x.ActorUserId, x.ActorName, x.OldValuesJson, x.NewValuesJson, x.IpAddress, x.OccurredUtc)).ToList();
    }

    public async Task<MutationResultDto> RecordAsync(
        MobileCallerContext caller, CreateHrAuditLogRequest request, string? ipAddress, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var id = await auditRepo.AddAsync(new HrAuditLogRecord(
            0, caller.TenantKey, request.SchemaName.Trim(), request.EntityName.Trim(), request.EntityId.Trim(),
            request.Action.Trim(), caller.UserId, caller.UserId,
            request.OldValuesJson, request.NewValuesJson, ipAddress, now), ct);
        return new MutationResultDto(id.ToString(CultureInfo.InvariantCulture), "Logged", null, now);
    }

    public Task LogChangeAsync(
        MobileCallerContext caller, string schemaName, string entityName, string entityId,
        string action, object? oldValues, object? newValues, CancellationToken ct) =>
        auditRepo.AddAsync(new HrAuditLogRecord(
            0, caller.TenantKey, schemaName, entityName, entityId, action,
            caller.UserId, caller.UserId,
            oldValues is null ? null : JsonSerializer.Serialize(oldValues),
            newValues is null ? null : JsonSerializer.Serialize(newValues),
            null, DateTimeOffset.UtcNow), ct);
}
