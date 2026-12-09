using System.ComponentModel.DataAnnotations;

namespace Vispl.HRManagement.Contracts.Mobile.Operations;

public sealed record HrAuditLogDto(
    string Id,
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

public sealed class CreateHrAuditLogRequest
{
    [StringLength(60)] public string SchemaName { get; set; } = "dbo";
    [Required, StringLength(120)] public string EntityName { get; set; } = string.Empty;
    [Required, StringLength(120)] public string EntityId { get; set; } = string.Empty;
    [Required, StringLength(40)] public string Action { get; set; } = string.Empty;
    public string? OldValuesJson { get; set; }
    public string? NewValuesJson { get; set; }
}
