using System.ComponentModel.DataAnnotations;

namespace Vispl.HRManagement.Contracts.Recruitment;

public sealed record OnboardingWizardDraftDto(
    long Id,
    long? ApplicationId,
    long? CandidateId,
    long? EmployeeId,
    int CurrentStep,
    string StepDataJson,
    DateTimeOffset LastSavedUtc,
    bool IsSubmitted,
    DateTimeOffset? SubmittedUtc);

public sealed class SaveOnboardingWizardDraftRequest
{
    public long? ApplicationId { get; set; }
    [Range(1, 9)] public int CurrentStep { get; set; } = 1;
    [Required] public string StepDataJson { get; set; } = "{}";
    public bool IsSubmitted { get; set; }
}
