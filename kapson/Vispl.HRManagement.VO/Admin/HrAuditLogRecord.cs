namespace Vispl.HRManagement.VO.Admin;

public sealed record HrAuditLogRecord(
    long Id,
    string TenantKey,
    string SchemaName,
    string EntityName,
    string EntityId,
    string Action,
    string? ActorUserId,
    string? ActorName,
    string? OldValuesJson,
    string? NewValuesJson,
    string? IpAddress,
    DateTimeOffset OccurredUtc);
