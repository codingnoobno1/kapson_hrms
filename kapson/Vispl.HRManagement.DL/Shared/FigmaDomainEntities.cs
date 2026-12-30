namespace Vispl.HRManagement.DL.Shared;

public sealed class EmployeeSkillEntity
{
    public long Id { get; set; }
    public string TenantKey { get; set; } = string.Empty;
    public long EmployeeId { get; set; }
    public string SkillCode { get; set; } = string.Empty;
    public string SkillName { get; set; } = string.Empty;
    public string ProficiencyLevel { get; set; } = "Intermediate";
    public decimal? YearsExperience { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
}

public sealed class OnboardingWizardDraftEntity
{
    public long Id { get; set; }
    public string TenantKey { get; set; } = string.Empty;
    public long? ApplicationId { get; set; }
    public long? CandidateId { get; set; }
    public long? EmployeeId { get; set; }
    public int CurrentStep { get; set; } = 1;
    public string StepDataJson { get; set; } = "{}";
    public DateTimeOffset LastSavedUtc { get; set; }
    public bool IsSubmitted { get; set; }
    public DateTimeOffset? SubmittedUtc { get; set; }
}

public sealed class OnboardingOfferEntity
{
    public long Id { get; set; }
    public string TenantKey { get; set; } = string.Empty;
    public long ApplicationId { get; set; }
    public long CandidateId { get; set; }
    public DateOnly? JoiningDate { get; set; }
    public string? DepartmentCode { get; set; }
    public long? ReportingManagerEmployeeId { get; set; }
    public string? LocationCode { get; set; }
    public decimal AnnualCtc { get; set; }
    public string? Notes { get; set; }
    public string OfferStatus { get; set; } = "Issued";
    public long? LinkedEmployeeId { get; set; }
    public string? CreatedBy { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
    public DateTimeOffset UpdatedUtc { get; set; }
}

public sealed class ApplicationFeedbackRecordEntity
{
    public long Id { get; set; }
    public string TenantKey { get; set; } = string.Empty;
    public long ApplicationId { get; set; }
    public string ActionType { get; set; } = "Shortlist"; // Shortlist | Stall | Reject
    public int? Rating { get; set; }
    public string? Reason { get; set; }
    public string? DetailedFeedback { get; set; }
    public string? KeyStrengths { get; set; }
    public string? AreasToAssess { get; set; }
    public string? SuggestionForImprovement { get; set; }
    public string? NextRoundType { get; set; }
    public DateTimeOffset? ExpectedInterviewUtc { get; set; }
    public string? InterviewMode { get; set; }
    public string? NotificationMethod { get; set; }
    public long? AssignedHrEmployeeId { get; set; }
    public string? PriorityLevel { get; set; }
    public bool ConsiderForFuture { get; set; }
    public bool AddToTalentPool { get; set; }
    public string? InternalRemarks { get; set; }
    public string? CreatedBy { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
}

public sealed class LoanSuretyEntity
{
    public long Id { get; set; }
    public string TenantKey { get; set; } = string.Empty;
    public long LoanId { get; set; }
    public string SuretyName { get; set; } = string.Empty;
    public string? Relation { get; set; }
    public string? PhoneNumber { get; set; }
    public string? Address { get; set; }
    public bool IsPrimary { get; set; } = true;
    public DateTimeOffset CreatedUtc { get; set; }
}

public sealed class LoanApprovalActionEntity
{
    public long Id { get; set; }
    public string TenantKey { get; set; } = string.Empty;
    public long LoanId { get; set; }
    public int StepOrder { get; set; } = 1;
    public string? ApproverUserId { get; set; }
    public string? ApproverName { get; set; }
    public string Action { get; set; } = "Approved";
    public string? Remarks { get; set; }
    public DateTimeOffset ActedUtc { get; set; }
}

public sealed class LoanClearanceRecordEntity
{
    public long Id { get; set; }
    public string TenantKey { get; set; } = string.Empty;
    public long LoanId { get; set; }
    public decimal AmountPaid { get; set; }
    public DateOnly PaymentDate { get; set; }
    public string PaymentMethod { get; set; } = "BankTransfer";
    public string? ReferenceChequeNo { get; set; }
    public string? Remarks { get; set; }
    public string? RecordedBy { get; set; }
    public DateTimeOffset RecordedUtc { get; set; }
}

public sealed class SupportTicketEntity
{
    public long Id { get; set; }
    public string TenantKey { get; set; } = string.Empty;
    public string TicketNumber { get; set; } = string.Empty;
    public long? EmployeeId { get; set; }
    public string Category { get; set; } = "General";
    public string Subject { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Priority { get; set; } = "Normal";
    public string Status { get; set; } = "Open";
    public string? AssignedToUserId { get; set; }
    public string? ResolutionNotes { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
    public DateTimeOffset? ResolvedUtc { get; set; }
}

public sealed class HrAuditLogEntity
{
    public long Id { get; set; }
    public string TenantKey { get; set; } = string.Empty;
    public string SchemaName { get; set; } = "dbo";
    public string EntityName { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string? ActorUserId { get; set; }
    public string? ActorName { get; set; }
    public string? OldValuesJson { get; set; }
    public string? NewValuesJson { get; set; }
    public string? IpAddress { get; set; }
    public DateTimeOffset OccurredUtc { get; set; }
}
