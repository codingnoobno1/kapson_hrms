using System.ComponentModel.DataAnnotations;

namespace Vispl.HRManagement.Contracts.Mobile.Operations;

public sealed record HrSupportTicketDto(
    string Id,
    string TicketNumber,
    long? EmployeeId,
    string Category,
    string Subject,
    string Description,
    string Priority,
    string Status,
    string? AssignedToUserId,
    string? ResolutionNotes,
    DateTimeOffset CreatedUtc,
    DateTimeOffset? ResolvedUtc);

public sealed class CreateHrSupportTicketRequest
{
    public long? EmployeeId { get; set; }
    [StringLength(60)] public string Category { get; set; } = "General";
    [Required, StringLength(200)] public string Subject { get; set; } = string.Empty;
    [Required, StringLength(4000)] public string Description { get; set; } = string.Empty;
    [StringLength(20)] public string Priority { get; set; } = "Normal";
}

public sealed class ResolveHrSupportTicketRequest
{
    [Required, StringLength(30)] public string Status { get; set; } = "Resolved";
    [StringLength(2000)] public string? ResolutionNotes { get; set; }
    [StringLength(450)] public string? AssignedToUserId { get; set; }
}
