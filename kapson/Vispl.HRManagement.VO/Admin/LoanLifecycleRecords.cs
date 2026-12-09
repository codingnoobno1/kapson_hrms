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
