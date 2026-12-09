namespace Vispl.HRManagement.VO.Recruitment;

public sealed record OnboardingWizardDraftRecord(
    long Id,
    string TenantKey,
    long? ApplicationId,
    long? CandidateId,
    long? EmployeeId,
    int CurrentStep,
    string StepDataJson,
    DateTimeOffset LastSavedUtc,
    bool IsSubmitted,
    DateTimeOffset? SubmittedUtc);
