namespace Vispl.HRManagement.VO.Admin;

public sealed record LoanSuretyRecord(
    long Id,
    string TenantKey,
    long LoanId,
    string SuretyName,
    string? Relation,
    string? PhoneNumber,
    string? Address,
    bool IsPrimary,
    DateTimeOffset CreatedUtc);

public sealed record LoanApprovalActionRecord(
    long Id,
    string TenantKey,
    long LoanId,
    int StepOrder,
    string? ApproverUserId,
    string? ApproverName,
    string Action,
    string? Remarks,
    DateTimeOffset ActedUtc);

public sealed record LoanClearanceRecord(
    long Id,
    string TenantKey,
    long LoanId,
    decimal AmountPaid,
    DateOnly PaymentDate,
    string PaymentMethod,
    string? ReferenceChequeNo,
    string? Remarks,
    string? RecordedBy,
    DateTimeOffset RecordedUtc);

public sealed record SupportTicketRecord(
    long Id,
    string TenantKey,
    string TicketNumber,
    long EmployeeId,
    string Category,
    string Subject,
    string Description,
    string Priority,
    string Status,
    string? AssignedToUserId,
    string? ResolutionNotes,
    DateTimeOffset CreatedUtc,
    DateTimeOffset? ResolvedUtc);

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
