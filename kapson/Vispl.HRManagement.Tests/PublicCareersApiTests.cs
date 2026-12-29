using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Vispl.HRManagement.Api.Recruitment.Controllers;
using Vispl.HRManagement.BM.ITF.Candidate;
using Vispl.HRManagement.BM.ITF.Recruitment;
using Vispl.HRManagement.Contracts.Recruitment;
using Xunit;

namespace Vispl.HRManagement.Tests;

public sealed class PublicCareersApiTests
{
    [Fact]
    public async Task ListOpenings_requires_tenant_query_parameter()
    {
        var controller = CreateController([]);
        var result = await controller.ListOpeningsAsync("", CancellationToken.None);

        var badRequest = Assert.IsType<BadRequestObjectResult>(result.Result);
        var problem = Assert.IsType<ProblemDetails>(badRequest.Value);
        Assert.Equal("TENANT_REQUIRED", problem.Extensions["code"]);
    }

    [Fact]
    public async Task ListOpenings_returns_only_active_published_jobs_and_sets_public_cache_header()
    {
        var now = DateTimeOffset.UtcNow;
        var seed = new List<JobOpeningDto>
        {
            new()
            {
                Id = 1, TenantKey = "kapson", Slug = "store-manager-chandigarh",
                Title = "Store Manager", Department = "Retail Operations", Location = "Chandigarh",
                EmploymentType = "Full Time", WorkMode = "On-site", Experience = "5-8 years",
                Summary = "Lead flagship store operations.", Status = "Active", IsPublished = true,
                SalaryMinimum = 900000, SalaryMaximum = 1400000, PublishedUtc = now.AddDays(-2)
            },
            new()
            {
                Id = 2, TenantKey = "kapson", Slug = "expired-role",
                Title = "Expired Role", Department = "HR", Location = "Mohali",
                EmploymentType = "Full Time", WorkMode = "On-site", Experience = "2-5 years",
                Summary = "Should be filtered out.", Status = "Expired", IsPublished = true,
                ExpiresOn = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-5)), PublishedUtc = now.AddDays(-30)
            },
            new()
            {
                Id = 3, TenantKey = "kapson", Slug = "draft-role",
                Title = "Draft Role", Department = "Digital", Location = "Mohali",
                EmploymentType = "Full Time", WorkMode = "Hybrid", Experience = "2-5 years",
                Summary = "Should be filtered out.", Status = "Draft", IsPublished = false
            }
        };

        var controller = CreateController(seed);
        var result = await controller.ListOpeningsAsync("kapson", CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var items = Assert.IsAssignableFrom<IReadOnlyList<PublicOpeningSummaryDto>>(ok.Value);

        var only = Assert.Single(items);
        Assert.Equal("store-manager-chandigarh", only.Slug);
        Assert.Equal("Store Manager", only.Title);
        Assert.Equal("public, max-age=120", controller.Response.Headers.CacheControl.ToString());
        Assert.Null(typeof(PublicOpeningSummaryDto).GetProperty("SalaryMinimum"));
        Assert.Null(typeof(PublicOpeningSummaryDto).GetProperty("SalaryMaximum"));
    }

    private static PublicApplyController CreateController(IReadOnlyList<JobOpeningDto> openings)
    {
        var controller = new PublicApplyController(
            new FakeJobOpeningService(openings),
            new FakeApplicationService(),
            new FakeCandidateInvitation())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        return controller;
    }

    private sealed class FakeJobOpeningService(IReadOnlyList<JobOpeningDto> items) : IJobOpeningService
    {
        public Task<IReadOnlyList<JobOpeningDto>> GetPublishedAsync(string tenantKey, CancellationToken cancellationToken = default) =>
            Task.FromResult(items);
        public Task<IReadOnlyList<JobOpeningDto>> GetAllAsync(string tenantKey, CancellationToken cancellationToken = default) =>
            Task.FromResult(items);
        public Task<JobOpeningDto?> GetPublishedBySlugAsync(string tenantKey, string slug, CancellationToken cancellationToken = default) =>
            Task.FromResult(items.FirstOrDefault(i => i.Slug == slug));
        public Task<JobOpeningDto?> GetByIdAsync(long id, CancellationToken cancellationToken = default) =>
            Task.FromResult(items.FirstOrDefault(i => i.Id == id));
        public Task<long> SaveAsync(JobOpeningDto opening, CancellationToken cancellationToken = default) => Task.FromResult(opening.Id);
        public Task SetPublishedAsync(long id, bool isPublished, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeApplicationService : IApplicationService
    {
        public Task<PublicOpeningDto?> GetPublicOpeningAsync(string tenantKey, string slug, CancellationToken cancellationToken = default) =>
            Task.FromResult<PublicOpeningDto?>(null);
        public Task<SubmitApplicationResultDto> SubmitAsync(string tenantKey, string slug, SubmitApplicationRequest request, IReadOnlyList<UploadedFile> files, CancellationToken cancellationToken = default) =>
            throw new NotImplementedException();
        public Task<IReadOnlyList<ApplicationListItemDto>> GetSummariesAsync(string tenantKey, string? stage, string? query, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ApplicationListItemDto>>([]);
        public Task<ApplicationDetailDto?> GetDetailAsync(string tenantKey, long applicationId, CancellationToken cancellationToken = default) =>
            Task.FromResult<ApplicationDetailDto?>(null);
        public Task ChangeStageAsync(string tenantKey, long applicationId, ChangeStageRequest request, string? actorId, bool canManage, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
        public Task<DocumentStream?> OpenDocumentAsync(string tenantKey, long documentId, CancellationToken cancellationToken = default) =>
            Task.FromResult<DocumentStream?>(null);
    }

    private sealed class FakeCandidateInvitation : ICandidateInvitation
    {
        public Task InviteAsync(string tenantKey, string email, string fullName, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<InterviewInviteDispatchResult> SendInterviewInviteAsync(
            string tenantKey, string email, string candidateName, string jobTitle, string roundLabel,
            string formattedDate, string formattedTime, int durationMinutes, string mode,
            string? locationOrLink, string? instructions, string? phone = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new InterviewInviteDispatchResult(email, true));

        public Task<CandidateOnboardingCredentials> IssueTemporaryOnboardingAccessAsync(
            string tenantKey,
            long candidateId,
            string email,
            string fullName,
            string jobTitle,
            CancellationToken cancellationToken = default,
            string? phone = null) =>
            Task.FromResult(new CandidateOnboardingCredentials(
                $"KAP-ONB-{candidateId:D4}",
                email,
                "Kapsons@1234",
                "https://app-kapson-dev-um4u7q.azurewebsites.net/download",
                false,
                null));
    }
}
