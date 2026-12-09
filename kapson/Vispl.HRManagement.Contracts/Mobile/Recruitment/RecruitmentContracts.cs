using System.ComponentModel.DataAnnotations;
using Vispl.HRManagement.Contracts.Mobile.Home;
using Vispl.HRManagement.Contracts.Mobile.Shared;

namespace Vispl.HRManagement.Contracts.Mobile.Recruitment;

public sealed class JobListQuery : MobileListQuery
{
    [StringLength(80)] public string? Department { get; set; }
    [StringLength(180)] public string? Location { get; set; }
    [StringLength(40)] public string? Status { get; set; }
}

public sealed record JobListItemDto(
    long Id,
    string Slug,
    string Title,
    string Department,
    string Location,
    string EmploymentType,
    string WorkMode,
    string Experience,
    string Summary,
    bool IsPublished,
    DateTimeOffset? PublishedUtc,
    DateTimeOffset UpdatedUtc,
    // Fields the reference job card renders. Status is the four-state lifecycle;
    // IsPublished stays for callers that only care whether it is live.
    string Status = "Draft",
    DateOnly? ExpiresOn = null,
    string? SalaryRange = null,
    DateOnly? LastStatusUpdatedOn = null);

public sealed record JobDetailDto(
    long Id,
    string Slug,
    string Title,
    string Department,
    string Location,
    string EmploymentType,
    string WorkMode,
    string Experience,
    string Summary,
    IReadOnlyList<string> Responsibilities,
    IReadOnlyList<string> Requirements,
    bool IsPublished,
    DateTimeOffset? PublishedUtc,
    DateTimeOffset UpdatedUtc,
    IReadOnlyList<ActionAvailabilityDto> Actions,
    string Status = "Draft",
    DateOnly? ExpiresOn = null,
    string? SalaryRange = null,
    DateOnly? LastStatusUpdatedOn = null);

public sealed record RecruitmentDashboardDto(
    IReadOnlyList<KpiDto> Kpis,
    IReadOnlyDictionary<string, int> PipelineCounts,
    IReadOnlyList<InterviewListItemDto> UpcomingInterviews);

public sealed record RequisitionListItemDto(
    string Id,
    string Title,
    string Department,
    string Location,
    int Headcount,
    PersonReferenceDto Owner,
    StatusDto Status,
    DateTimeOffset UpdatedUtc,
    string? RowVersion);

public sealed record RequisitionDetailDto(
    RequisitionListItemDto Summary,
    string Justification,
    MoneyDto? BudgetMinimum,
    MoneyDto? BudgetMaximum,
    IReadOnlyList<WorkflowStepDto> ApprovalSteps,
    IReadOnlyList<ActionAvailabilityDto> Actions);

public sealed record ApplicationListItemDto(
    string Id,
    PersonReferenceDto Candidate,
    long JobId,
    string JobTitle,
    StatusDto Stage,
    decimal? Rating,
    DateTimeOffset AppliedUtc,
    IReadOnlyList<ActionAvailabilityDto> Actions);

public sealed record ApplicationFeedbackDto(
    string Id,
    string ActionType,
    int? Rating,
    string? Reason,
    string? DetailedFeedback,
    string? KeyStrengths,
    string? AreasToAssess,
    string? SuggestionForImprovement,
    string? NextRoundType,
    DateTimeOffset? ExpectedInterviewUtc,
    string? InterviewMode,
    string? NotificationMethod,
    long? AssignedHrEmployeeId,
    string? PriorityLevel,
    bool ConsiderForFuture,
    bool AddToTalentPool,
    string? InternalRemarks,
    string? CreatedBy,
    DateTimeOffset CreatedUtc);

public sealed record OnboardingOfferDto(
    string Id,
    DateOnly? JoiningDate,
    string? DepartmentCode,
    long? ReportingManagerEmployeeId,
    string? LocationCode,
    decimal AnnualCtc,
    string? Notes,
    string OfferStatus,
    long? LinkedEmployeeId,
    DateTimeOffset CreatedUtc,
    DateTimeOffset UpdatedUtc);

public sealed record ApplicationDetailDto(
    ApplicationListItemDto Summary,
    string Source,
    IReadOnlyList<AttachmentMetadataDto> Documents,
    IReadOnlyList<AuditEntryDto> Activity,
    string? RowVersion,
    IReadOnlyList<ApplicationFeedbackDto>? Feedback = null,
    OnboardingOfferDto? Offer = null);

public sealed record CandidateProfileDto(
    string Id,
    string DisplayName,
    string? Email,
    string? Phone,
    IReadOnlyList<string> Skills,
    decimal? TotalExperienceYears,
    IReadOnlyList<FieldAccessDto> FieldAccess);

public sealed record InterviewListItemDto(
    string Id,
    PersonReferenceDto Candidate,
    string JobTitle,
    string Round,
    DateTimeOffset StartsUtc,
    int DurationMinutes,
    string Mode,
    StatusDto Status,
    IReadOnlyList<ActionAvailabilityDto> Actions);

public sealed record InterviewDetailDto(
    InterviewListItemDto Summary,
    IReadOnlyList<PersonReferenceDto> Panel,
    string? Location,
    string? JoinUrl,
    string? RowVersion);

public sealed record OfferListItemDto(
    string Id,
    PersonReferenceDto Candidate,
    string JobTitle,
    StatusDto Status,
    DateOnly? ExpiresOn,
    MoneyDto? TotalCompensation,
    IReadOnlyList<ActionAvailabilityDto> Actions);

public sealed record OfferDetailDto(
    OfferListItemDto Summary,
    IReadOnlyList<WorkflowStepDto> ApprovalSteps,
    AttachmentMetadataDto? OfferDocument,
    string? RowVersion);

public sealed class ChangeApplicationStageRequest
{
    [Required, StringLength(80)] public string TargetStage { get; set; } = string.Empty;
    [Required, StringLength(1000)] public string Reason { get; set; } = string.Empty;
    [Required, StringLength(200)] public string RowVersion { get; set; } = string.Empty;
}

public sealed class ApplicationDecisionRequest
{
    [Required, RegularExpression("^(shortlist|approve|accept|reject|return)$")] public string Decision { get; set; } = string.Empty;
    [StringLength(1000)] public string? Reason { get; set; }
    public bool NotifyCandidate { get; set; } = true;
    [StringLength(200)] public string? RowVersion { get; set; }

    // Structured Feedback fields (recruitment.ApplicationFeedbackRecords)
    public int? Rating { get; set; }
    [StringLength(2000)] public string? DetailedFeedback { get; set; }
    [StringLength(1000)] public string? KeyStrengths { get; set; }
    [StringLength(1000)] public string? AreasToAssess { get; set; }
    [StringLength(1000)] public string? SuggestionForImprovement { get; set; }
    [StringLength(80)] public string? NextRoundType { get; set; }
    public DateTimeOffset? ExpectedInterviewUtc { get; set; }
    [StringLength(40)] public string? InterviewMode { get; set; }
    [StringLength(40)] public string? NotificationMethod { get; set; }
    public long? AssignedHrEmployeeId { get; set; }
    [StringLength(20)] public string? PriorityLevel { get; set; }
    public bool ConsiderForFuture { get; set; }
    public bool AddToTalentPool { get; set; }
    [StringLength(2000)] public string? InternalRemarks { get; set; }

    // Structured Offer fields (recruitment.OnboardingOffers) on approve/accept
    public DateOnly? JoiningDate { get; set; }
    [StringLength(80)] public string? DepartmentCode { get; set; }
    public long? ReportingManagerEmployeeId { get; set; }
    [StringLength(80)] public string? LocationCode { get; set; }
    public decimal? AnnualCtc { get; set; }
    [StringLength(2000)] public string? OfferNotes { get; set; }
}
