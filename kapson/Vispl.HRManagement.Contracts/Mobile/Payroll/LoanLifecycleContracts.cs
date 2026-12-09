using System.ComponentModel.DataAnnotations;

namespace Vispl.HRManagement.Contracts.Mobile.Payroll;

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
