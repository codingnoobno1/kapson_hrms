using Microsoft.Extensions.DependencyInjection;
using Vispl.HRManagement.BM.ITF.Candidate;
using Vispl.HRManagement.BM.ITF.Mobile;
using Vispl.HRManagement.BM.ITF.Recruitment;
using Vispl.HRManagement.BM.Mobile;
using Vispl.HRManagement.Contracts.Mobile.Recruitment;
using Vispl.HRManagement.Contracts.Recruitment;
using Vispl.HRManagement.DL.ITF.Recruitment;
using Vispl.HRManagement.VO.Recruitment;
using Xunit;

namespace Vispl.HRManagement.Tests;

public sealed class MobileRecruitmentWorkflowTests
{
    private static readonly MobileCallerContext HrCaller = new(
        "kapson",
        "hr-admin-1",
        null,
        [
            "RECRUITMENT.VIEW",
            "RECRUITMENT.MANAGE",
            "RECRUITMENT.PUBLISH",
            "RECRUITMENT.APPLICATIONS",
            "RECRUITMENT.DECISION"
        ],
        "corr-test-1");

    [Fact]
    public async Task SaveDraftAsync_publishes_active_job_for_careers_page()
    {
        var openings = new InMemoryJobOpeningService();
        var apps = new StubApplicationRepository();
        var service = new MobileJobService(openings, apps);

        var result = await service.SaveDraftAsync(
            HrCaller,
            null,
            new SaveJobRequest
            {
                Title = "Senior Merchandising Manager",
                Department = "Merchandising",
                Location = "Chandigarh",
                EmploymentType = "Full-time",
                WorkMode = "On-site",
                Experience = "4-6 years",
                Summary = "Own retail merchandising across North India stores.",
                Responsibilities = ["Plan seasonal assortment", "Drive store sell-through"],
                Requirements = ["MBA or Retail Management degree"],
                Skills = ["Merchandising", "Allocation"],
                ClosesOn = new DateOnly(2027, 3, 31),
                SalaryRange = "800000 - 1200000",
                Status = "Active",
                PublishImmediately = true
            },
            CancellationToken.None);

        Assert.Equal("Active", result.State);
        Assert.NotNull(result.Details);
        Assert.Equal("true", result.Details["isPublished"]);
        Assert.Equal("senior-merchandising-manager", result.Details["slug"]);

        var published = await openings.GetPublishedAsync("kapson");
        Assert.Single(published);
        Assert.Equal("Senior Merchandising Manager", published[0].Title);
        Assert.Equal(800000m, published[0].SalaryMinimum);
        Assert.Equal(1200000m, published[0].SalaryMaximum);
        Assert.Contains("Key Skills: Merchandising, Allocation", published[0].Requirements);
    }

    [Fact]
    public async Task DecideAsync_shortlist_waits_for_interview_before_onboarding()
    {
        var apps = new StubApplicationRepository();
        var openings = new StubJobOpeningRepository();
        var onboarding = new StubOnboardingService();

        var services = new ServiceCollection();
        services.AddSingleton<ICandidateInvitation>(new StubCandidateInvitation());
        var sp = services.BuildServiceProvider();

        var service = new MobileApplicationService(apps, openings, onboarding, sp);
        var result = await service.DecideAsync(
            HrCaller,
            "101",
            new ApplicationDecisionRequest
            {
                Decision = "shortlist",
                Reason = "Strong portfolio"
            },
            CancellationToken.None);

        Assert.Equal(ApplicationStages.Shortlisted, result.State);
        Assert.Equal(ApplicationStages.Shortlisted, apps.StoredApplication.Stage);
        Assert.False(onboarding.StartedForShortlist);
        Assert.NotNull(result.Details);
        Assert.DoesNotContain("temporaryPassword", result.Details.Keys);
    }

    [Fact]
    public async Task DecideAsync_accept_starts_onboarding_and_returns_temp_credentials()
    {
        var apps = new StubApplicationRepository();
        var openings = new StubJobOpeningRepository();
        var onboarding = new StubOnboardingService();

        var services = new ServiceCollection();
        services.AddSingleton<ICandidateInvitation>(new StubCandidateInvitation());
        var sp = services.BuildServiceProvider();

        var service = new MobileApplicationService(apps, openings, onboarding, sp);
        var result = await service.DecideAsync(
            HrCaller,
            "101",
            new ApplicationDecisionRequest
            {
                Decision = "accept",
                Reason = "Strong portfolio"
            },
            CancellationToken.None);

        Assert.Equal(ApplicationStages.Offered, result.State);
        Assert.Equal(ApplicationStages.Offered, apps.StoredApplication.Stage);
        Assert.True(onboarding.StartedForShortlist);
        Assert.NotNull(result.Details);
        Assert.Equal("KAP-ONB-0042", result.Details["loginId"]);
        Assert.Equal("ananya@example.com", result.Details["email"]);
        Assert.Equal("Kapsons#9988", result.Details["temporaryPassword"]);
        Assert.Equal("https://app-kapson-dev-um4u7q.azurewebsites.net/download", result.Details["downloadUrl"]);
        Assert.Equal("77", result.Details["onboardingId"]);
    }

    private sealed class InMemoryJobOpeningService : IJobOpeningService
    {
        private readonly List<JobOpeningDto> _items = [];
        private long _nextId = 1;

        public Task<IReadOnlyList<JobOpeningDto>> GetPublishedAsync(string tenantKey, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<JobOpeningDto>>(_items.Where(i => i.IsPublished).ToList());

        public Task<IReadOnlyList<JobOpeningDto>> GetAllAsync(string tenantKey, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<JobOpeningDto>>(_items.ToList());

        public Task<JobOpeningDto?> GetPublishedBySlugAsync(string tenantKey, string slug, CancellationToken ct = default) =>
            Task.FromResult(_items.FirstOrDefault(i => i.IsPublished && i.Slug == slug));

        public Task<JobOpeningDto?> GetByIdAsync(long id, CancellationToken ct = default) =>
            Task.FromResult(_items.FirstOrDefault(i => i.Id == id));

        public Task<long> SaveAsync(JobOpeningDto opening, CancellationToken ct = default)
        {
            if (opening.Id == 0)
            {
                opening.Id = _nextId++;
                _items.Add(opening);
            }
            return Task.FromResult(opening.Id);
        }

        public Task SetPublishedAsync(long id, bool isPublished, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class StubJobOpeningRepository : IJobOpeningRepository
    {
        public Task<IReadOnlyList<JobOpeningRecord>> GetPublishedAsync(string tenantKey, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<JobOpeningRecord>>([]);

        public Task<IReadOnlyList<JobOpeningRecord>> GetAllAsync(string tenantKey, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<JobOpeningRecord>>([]);

        public Task<JobOpeningRecord?> GetBySlugAsync(string tenantKey, string slug, bool publishedOnly, CancellationToken ct = default) =>
            Task.FromResult<JobOpeningRecord?>(null);

        public Task<JobOpeningRecord?> GetByIdAsync(long id, CancellationToken ct = default) =>
            Task.FromResult<JobOpeningRecord?>(new JobOpeningRecord
            {
                Id = id,
                TenantKey = "kapson",
                Slug = "store-manager",
                Title = "Store Manager",
                Department = "Retail",
                Location = "Chandigarh",
                EmploymentType = "Full-time",
                WorkMode = "On-site",
                Experience = "3-5 years",
                Summary = "Lead store operations.",
                ResponsibilitiesJson = "[]",
                RequirementsJson = "[]"
            });

        public Task<long> UpsertAsync(JobOpeningRecord record, CancellationToken ct = default) => Task.FromResult(record.Id);
    }

    private sealed class StubApplicationRepository : IApplicationRepository
    {
        public ApplicationRecord StoredApplication { get; private set; } = new(
            101,
            "kapson",
            9,
            42,
            ApplicationStages.Applied,
            "CareerSite",
            30,
            900000m,
            "{}",
            null,
            null,
            true,
            "v1",
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow,
            null,
            DateTimeOffset.UtcNow);

        private readonly CandidateRecord _candidate = new(
            42,
            "kapson",
            "ananya@example.com",
            "Ananya Sharma",
            "+919876543210",
            "Chandigarh",
            4.5m,
            null,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow);

        public Task<IReadOnlyList<(long JobOpeningId, string Stage, int Count, DateTimeOffset LatestUtc)>> CountByOpeningAndStageAsync(string tenantKey, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<(long, string, int, DateTimeOffset)>>([]);
        public Task<CandidateRecord?> GetCandidateByEmailAsync(string tenantKey, string email, CancellationToken ct = default) =>
            Task.FromResult<CandidateRecord?>(_candidate);
        public Task<CandidateRecord?> GetCandidateByIdAsync(string tenantKey, long candidateId, CancellationToken ct = default) =>
            Task.FromResult<CandidateRecord?>(candidateId == 42 ? _candidate : null);
        public Task<long> UpsertCandidateAsync(CandidateRecord candidate, CancellationToken ct = default) =>
            Task.FromResult(candidate.Id);
        public Task<ApplicationRecord?> GetAsync(string tenantKey, long applicationId, CancellationToken ct = default) =>
            Task.FromResult<ApplicationRecord?>(applicationId == 101 ? StoredApplication : null);
        public Task<ApplicationRecord?> GetByOpeningAndCandidateAsync(string tenantKey, long jobOpeningId, long candidateId, CancellationToken ct = default) =>
            Task.FromResult<ApplicationRecord?>(StoredApplication);
        public Task<IReadOnlyList<ApplicationSummaryRecord>> GetSummariesAsync(string tenantKey, string? stage, string? query, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ApplicationSummaryRecord>>([]);
        public Task<IReadOnlyList<ApplicationSummaryRecord>> GetForCandidateAsync(string tenantKey, long candidateId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ApplicationSummaryRecord>>([]);
        public Task<long> UpsertApplicationAsync(ApplicationRecord application, CancellationToken ct = default)
        {
            StoredApplication = application;
            return Task.FromResult(application.Id);
        }
        public Task<IReadOnlyList<ApplicationDocumentRecord>> GetDocumentsAsync(string tenantKey, long applicationId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ApplicationDocumentRecord>>([]);
        public Task<ApplicationDocumentRecord?> GetDocumentAsync(string tenantKey, long documentId, CancellationToken ct = default) =>
            Task.FromResult<ApplicationDocumentRecord?>(null);
        public Task<long> AddDocumentAsync(ApplicationDocumentRecord document, CancellationToken ct = default) => Task.FromResult(1L);
        public Task<IReadOnlyList<string>> RemoveDocumentsAsync(string tenantKey, long applicationId, IReadOnlyList<string> categoryCodes, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>([]);
        public Task<IReadOnlyList<ApplicationEventRecord>> GetEventsAsync(string tenantKey, long applicationId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ApplicationEventRecord>>([]);
        public Task AddEventAsync(ApplicationEventRecord entry, CancellationToken ct = default) => Task.CompletedTask;
        public Task<OnboardingRecord?> GetOnboardingAsync(string tenantKey, long onboardingId, CancellationToken ct = default) =>
            Task.FromResult<OnboardingRecord?>(null);
        public Task<OnboardingRecord?> GetOnboardingByApplicationAsync(string tenantKey, long applicationId, CancellationToken ct = default) =>
            Task.FromResult<OnboardingRecord?>(null);
        public Task<long> UpsertOnboardingAsync(OnboardingRecord onboarding, CancellationToken ct = default) => Task.FromResult(77L);
        public Task<IReadOnlyList<OnboardingTaskRecord>> GetOnboardingTasksAsync(string tenantKey, long onboardingId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<OnboardingTaskRecord>>([]);
        public Task<OnboardingTaskRecord?> GetOnboardingTaskAsync(string tenantKey, long taskId, CancellationToken ct = default) =>
            Task.FromResult<OnboardingTaskRecord?>(null);
        public Task AddOnboardingTasksAsync(IReadOnlyList<OnboardingTaskRecord> tasks, CancellationToken ct = default) => Task.CompletedTask;
        public Task UpdateOnboardingTaskAsync(OnboardingTaskRecord task, CancellationToken ct = default) => Task.CompletedTask;
        public Task<long> AddFeedbackAsync(ApplicationFeedbackRecord record, CancellationToken ct = default) => Task.FromResult(1L);
        public Task<IReadOnlyList<ApplicationFeedbackRecord>> GetFeedbackAsync(string tenantKey, long applicationId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ApplicationFeedbackRecord>>([]);
        public Task<long> UpsertOfferAsync(OnboardingOfferRecord offer, CancellationToken ct = default) => Task.FromResult(1L);
        public Task<OnboardingOfferRecord?> GetOfferAsync(string tenantKey, long applicationId, CancellationToken ct = default) =>
            Task.FromResult<OnboardingOfferRecord?>(null);
        public Task<OnboardingWizardDraftRecord?> GetWizardDraftAsync(string tenantKey, long candidateId, CancellationToken ct = default) =>
            Task.FromResult<OnboardingWizardDraftRecord?>(null);
        public Task<long> UpsertWizardDraftAsync(OnboardingWizardDraftRecord draft, CancellationToken ct = default) => Task.FromResult(1L);
    }

    private sealed class StubOnboardingService : IOnboardingService
    {
        public bool StartedForShortlist { get; private set; }

        public Task<long> EnsureStartedForShortlistAsync(string tenantKey, long applicationId, long candidateId, CancellationToken ct = default)
        {
            StartedForShortlist = true;
            return Task.FromResult(77L);
        }

        public Task<OnboardingDto?> GetAsync(string tenantKey, long onboardingId, CancellationToken ct = default) =>
            Task.FromResult<OnboardingDto?>(null);
        public Task<OnboardingDto?> GetByApplicationAsync(string tenantKey, long applicationId, CancellationToken ct = default) =>
            Task.FromResult<OnboardingDto?>(null);
        public Task<CandidateProgressDto> GetCandidateProgressAsync(string tenantKey, long candidateId, CancellationToken ct = default) =>
            throw new NotImplementedException();
        public Task<long> AcceptOfferAsync(string tenantKey, long applicationId, long candidateId, DateOnly? joiningOn, CancellationToken ct = default) =>
            Task.FromResult(77L);
        public Task DeclineOfferAsync(string tenantKey, long applicationId, long candidateId, string? reason, CancellationToken ct = default) =>
            Task.CompletedTask;
        public Task SubmitDocumentTaskAsync(string tenantKey, long onboardingId, long taskId, long candidateId, UploadedFile file, CancellationToken ct = default) =>
            Task.CompletedTask;
        public Task SubmitDocumentByCategoryAsync(string tenantKey, long onboardingId, string categoryCode, long candidateId, UploadedFile file, CancellationToken ct = default) =>
            Task.CompletedTask;
        public Task SubmitFormTaskAsync(string tenantKey, long onboardingId, long taskId, long candidateId, IReadOnlyDictionary<string, string> values, CancellationToken ct = default) =>
            Task.CompletedTask;
        public Task CompleteHrTaskAsync(string tenantKey, long onboardingId, long taskId, IReadOnlyDictionary<string, string> values, string? actorId, CancellationToken ct = default) =>
            Task.CompletedTask;
        public Task<OnboardingWizardDraftDto?> GetWizardDraftAsync(string tenantKey, long candidateId, CancellationToken ct = default) =>
            Task.FromResult<OnboardingWizardDraftDto?>(null);
        public Task<OnboardingWizardDraftDto> SaveWizardDraftAsync(string tenantKey, long candidateId, SaveOnboardingWizardDraftRequest request, CancellationToken ct = default) =>
            throw new NotImplementedException();
        public Task DecideTaskAsync(string tenantKey, long taskId, OnboardingTaskDecisionRequest request, string? actorId, CancellationToken ct = default) =>
            Task.CompletedTask;
    }

    private sealed class StubCandidateInvitation : ICandidateInvitation
    {
        public Task InviteAsync(string tenantKey, string email, string fullName, CancellationToken ct = default) =>
            Task.CompletedTask;

        public Task<InterviewInviteDispatchResult> SendInterviewInviteAsync(
            string tenantKey, string email, string candidateName, string jobTitle, string roundLabel,
            string formattedDate, string formattedTime, int durationMinutes, string mode,
            string? locationOrLink, string? instructions, string? phone = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new InterviewInviteDispatchResult(email, true));

        public Task<CandidateOnboardingCredentials> IssueTemporaryOnboardingAccessAsync(
            string tenantKey, long candidateId, string email, string fullName, string jobTitle, CancellationToken ct = default, string? phone = null) =>
            Task.FromResult(new CandidateOnboardingCredentials(
                $"KAP-ONB-{candidateId:D4}",
                email,
                "Kapsons#9988",
                "https://app-kapson-dev-um4u7q.azurewebsites.net/download",
                true,
                null));
    }
}
