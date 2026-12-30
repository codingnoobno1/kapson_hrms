namespace Vispl.HRManagement.VO.Admin;

public sealed record SupportTicketRecord(
    long Id,
    string TenantKey,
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
