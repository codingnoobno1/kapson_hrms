using System.ComponentModel.DataAnnotations;

namespace Vispl.HRManagement.Contracts.Mobile.Operations;

public sealed record LoanSuretyDto(
    string Id,
    long LoanId,
    string SuretyName,
    string? Relation,
    string? PhoneNumber,
    string? Address,
    bool IsPrimary,
    DateTimeOffset CreatedUtc);

public sealed class AddLoanSuretyRequest
{
    [Required, StringLength(160)] public string SuretyName { get; set; } = string.Empty;
    [StringLength(60)] public string? Relation { get; set; }
    [StringLength(30)] public string? PhoneNumber { get; set; }
    [StringLength(500)] public string? Address { get; set; }
    public bool IsPrimary { get; set; } = true;
}

public sealed record LoanApprovalActionDto(
    string Id,
    long LoanId,
    int StepOrder,
    string? ApproverUserId,
    string? ApproverName,
    string Action,
    string? Remarks,
    DateTimeOffset ActedUtc);

public sealed class AddLoanApprovalActionRequest
{
    [Range(1, 20)] public int StepOrder { get; set; } = 1;
    [Required, StringLength(30)] public string Action { get; set; } = "Approved";
    [StringLength(1000)] public string? Remarks { get; set; }
}

public sealed record LoanClearanceDto(
    string Id,
    long LoanId,
    decimal AmountPaid,
    DateOnly PaymentDate,
    string PaymentMethod,
    string? ReferenceChequeNo,
    string? Remarks,
    string? RecordedBy,
    DateTimeOffset RecordedUtc);

public sealed class AddLoanClearanceRequest
{
    [Range(1, 99999999)] public decimal AmountPaid { get; set; }
    public DateOnly? PaymentDate { get; set; }
    [StringLength(40)] public string PaymentMethod { get; set; } = "BankTransfer";
    [StringLength(100)] public string? ReferenceChequeNo { get; set; }
    [StringLength(1000)] public string? Remarks { get; set; }
}

public sealed record HrSupportTicketDto(
    string Id,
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
