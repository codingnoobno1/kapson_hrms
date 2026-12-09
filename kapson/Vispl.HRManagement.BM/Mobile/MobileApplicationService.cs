using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Vispl.HRManagement.BM.ITF.Candidate;
using Vispl.HRManagement.BM.ITF.Mobile;
using Vispl.HRManagement.BM.ITF.Recruitment;
using Vispl.HRManagement.Contracts.Mobile.Recruitment;
using Vispl.HRManagement.Contracts.Mobile.Shared;
using Vispl.HRManagement.Contracts.Recruitment;
using Vispl.HRManagement.DL.ITF.Recruitment;
using Vispl.HRManagement.VO.Recruitment;
using MobileApplicationDetailDto = Vispl.HRManagement.Contracts.Mobile.Recruitment.ApplicationDetailDto;
using MobileApplicationListItemDto = Vispl.HRManagement.Contracts.Mobile.Recruitment.ApplicationListItemDto;

namespace Vispl.HRManagement.BM.Mobile;

/// <summary>
/// Real mobile applicant decisioning and pipeline service.
/// Shortlisting or approving an applicant immediately initializes their onboarding checklist,
/// provisions temporary mobile login credentials, emails the app download link + credentials,
/// and returns the credentials in <see cref="MutationResultDto.Details"/> so HR can share or verify them.
/// </summary>
public sealed class MobileApplicationService(
    IApplicationRepository applications,
    IJobOpeningRepository openings,
    IOnboardingService onboarding,
    IServiceProvider serviceProvider) : IMobileApplicationService
{
    private const string ApplicationsPermission = "RECRUITMENT.APPLICATIONS";
    private const string DecisionPermission = "RECRUITMENT.DECISION";

    public async Task<CursorPage<MobileApplicationListItemDto>> ListAsync(
        MobileCallerContext caller, ApplicationListQuery query, CancellationToken ct)
    {
        Require(caller, ApplicationsPermission);
        var rows = await applications.GetSummariesAsync(caller.TenantKey, query.Stage, query.Query, ct);
        IEnumerable<ApplicationSummaryRecord> filtered = rows;
        if (query.JobId.HasValue)
        {
            filtered = filtered.Where(r => r.Application.JobOpeningId == query.JobId.Value);
        }
        var items = filtered.Take(Math.Clamp(query.PageSize, 1, 100)).Select(MapListItem).ToList();
        return new CursorPage<MobileApplicationListItemDto>(items, null, false, query.PageSize, items.Count);
    }

    public async Task<ApplicantPipelineDto> GetPipelineAsync(
        MobileCallerContext caller, long jobId, CancellationToken ct)
    {
        Require(caller, ApplicationsPermission);
        var opening = await openings.GetByIdAsync(jobId, ct)
            ?? throw new MobileNotFoundException($"Job opening {jobId} was not found.");
        var rows = (await applications.GetSummariesAsync(caller.TenantKey, null, null, ct))
            .Where(r => r.Application.JobOpeningId == jobId)
            .ToList();

        var stages = ApplicationStages.All
            .Select(stage =>
            {
                var group = rows
                    .Where(r => string.Equals(r.Application.Stage, stage, StringComparison.OrdinalIgnoreCase))
                    .Select(MapListItem)
                    .ToList();
                return new ApplicantPipelineStageDto(stage, stage, group.Count, group, false);
            })
            .Where(s => s.Count > 0)
            .ToList();

        return new ApplicantPipelineDto(jobId, opening.Title, stages, DateTimeOffset.UtcNow);
    }

    public async Task<MobileApplicationDetailDto> GetAsync(
        MobileCallerContext caller, string applicationId, CancellationToken ct)
    {
        Require(caller, ApplicationsPermission);
        var id = ParseId(applicationId);
        var app = await applications.GetAsync(caller.TenantKey, id, ct)
            ?? throw new MobileNotFoundException($"Application {applicationId} was not found.");
        var candidate = await applications.GetCandidateByIdAsync(caller.TenantKey, app.CandidateId, ct)
            ?? throw new MobileNotFoundException("Candidate not found.");
        var opening = await openings.GetByIdAsync(app.JobOpeningId, ct);
        var docs = await applications.GetDocumentsAsync(caller.TenantKey, id, ct);
        var events = await applications.GetEventsAsync(caller.TenantKey, id, ct);
        var feedback = await applications.GetFeedbackAsync(caller.TenantKey, id, ct);
        var offer = await applications.GetOfferAsync(caller.TenantKey, id, ct);

        var summary = MapListItem(new ApplicationSummaryRecord(app, candidate, opening?.Title ?? "Job Opening", opening?.Department ?? string.Empty));
        return new MobileApplicationDetailDto(
            summary,
            app.Source,
            docs.Select(d => new AttachmentMetadataDto(d.Id.ToString(CultureInfo.InvariantCulture), d.OriginalFileName, d.ContentType, d.SizeBytes, d.ScanState)).ToList(),
            events.Select(e => new AuditEntryDto(e.Id.ToString(CultureInfo.InvariantCulture), e.ToStage, new PersonReferenceDto(e.ActorId ?? "system", e.ActorKind), e.OccurredUtc, e.Reason ?? $"Moved to {e.ToStage}")).ToList(),
            null,
            feedback.Select(f => new ApplicationFeedbackDto(
                f.Id.ToString(CultureInfo.InvariantCulture),
                f.ActionType,
                f.Rating,
                f.Reason,
                f.DetailedFeedback,
                f.KeyStrengths,
                f.AreasToAssess,
                f.SuggestionForImprovement,
                f.NextRoundType,
                f.ExpectedInterviewUtc,
                f.InterviewMode,
                f.NotificationMethod,
                f.AssignedHrEmployeeId,
                f.PriorityLevel,
                f.ConsiderForFuture,
                f.AddToTalentPool,
                f.InternalRemarks,
                f.CreatedBy,
                f.CreatedUtc)).ToList(),
            offer is null ? null : new OnboardingOfferDto(
                offer.Id.ToString(CultureInfo.InvariantCulture),
                offer.JoiningDate,
                offer.DepartmentCode,
                offer.ReportingManagerEmployeeId,
                offer.LocationCode,
                offer.AnnualCtc,
                offer.Notes,
                offer.OfferStatus,
                offer.LinkedEmployeeId,
                offer.CreatedUtc,
                offer.UpdatedUtc));
    }

    public async Task<MutationResultDto> ChangeStageAsync(
        MobileCallerContext caller, string applicationId, ChangeApplicationStageRequest request, CancellationToken ct)
    {
        Require(caller, ApplicationsPermission);
        var id = ParseId(applicationId);
        var app = await applications.GetAsync(caller.TenantKey, id, ct)
            ?? throw new MobileNotFoundException($"Application {applicationId} was not found.");

        var target = request.TargetStage.Trim();
        var now = DateTimeOffset.UtcNow;

        await applications.UpsertApplicationAsync(
            app with
            {
                Stage = target,
                StageChangedUtc = now,
                StageChangedBy = caller.UserId,
                UpdatedUtc = now
            },
            ct);

        await applications.AddEventAsync(
            new ApplicationEventRecord(0, caller.TenantKey, id, app.Stage, target, request.Reason, caller.UserId, "Hr", now),
            ct);

        return new MutationResultDto(applicationId, target, null, now);
    }

    public async Task<MutationResultDto> DecideAsync(
        MobileCallerContext caller, string applicationId, ApplicationDecisionRequest request, CancellationToken ct)
    {
        Require(caller, DecisionPermission);
        var id = ParseId(applicationId);
        var app = await applications.GetAsync(caller.TenantKey, id, ct)
            ?? throw new MobileNotFoundException($"Application {applicationId} was not found.");
        var candidate = await applications.GetCandidateByIdAsync(caller.TenantKey, app.CandidateId, ct)
            ?? throw new MobileNotFoundException("Candidate record was not found.");
        var opening = await openings.GetByIdAsync(app.JobOpeningId, ct);

        var decision = request.Decision.Trim().ToLowerInvariant();
        var reason = request.Reason?.Trim();

        if (decision == "reject" && string.IsNullOrWhiteSpace(reason))
        {
            throw new MobileValidationException("REASON_REQUIRED", "Add a reason when rejecting an applicant.");
        }

        var targetStage = decision switch
        {
            "shortlist" => ApplicationStages.Shortlisted,
            "approve" or "accept" => ApplicationStages.Offered,
            "reject" => ApplicationStages.Rejected,
            "return" => ApplicationStages.Screening,
            _ => throw new MobileValidationException("DECISION_INVALID", "Decision must be shortlist, approve, accept, reject or return.")
        };

        var now = DateTimeOffset.UtcNow;

        await applications.UpsertApplicationAsync(
            app with
            {
                Stage = targetStage,
                RejectionReason = targetStage == ApplicationStages.Rejected ? reason : app.RejectionReason,
                StageChangedUtc = now,
                StageChangedBy = caller.UserId,
                UpdatedUtc = now
            },
            ct);

        await applications.AddEventAsync(
            new ApplicationEventRecord(
                0,
                caller.TenantKey,
                id,
                app.Stage,
                targetStage,
                string.IsNullOrWhiteSpace(reason) ? $"Marked {targetStage} by HR" : reason,
                caller.UserId,
                "Hr",
                now),
            ct);

        // Persist structured feedback into recruitment.ApplicationFeedbackRecords
        var actionType = decision switch
        {
            "shortlist" => "Shortlist",
            "reject" => "Reject",
            "return" => "Stall",
            _ => "Approve"
        };
        var feedbackId = await applications.AddFeedbackAsync(
            new ApplicationFeedbackRecord(
                0,
                caller.TenantKey,
                id,
                actionType,
                request.Rating,
                reason,
                request.DetailedFeedback?.Trim(),
                request.KeyStrengths?.Trim(),
                request.AreasToAssess?.Trim(),
                request.SuggestionForImprovement?.Trim(),
                request.NextRoundType?.Trim(),
                request.ExpectedInterviewUtc,
                request.InterviewMode?.Trim(),
                request.NotificationMethod?.Trim(),
                request.AssignedHrEmployeeId,
                request.PriorityLevel?.Trim(),
                request.ConsiderForFuture,
                request.AddToTalentPool,
                request.InternalRemarks?.Trim(),
                caller.UserId,
                now),
            ct);

        // Step 1 (Shortlist): moves candidate to Shortlisted so HR can schedule & send the Interview link first.
        // Step 3 (Accept / Approve): after interview, accepting the candidate creates a formal OnboardingOffer, initializes onboarding, and sends the Android App download & credentials email.
        if (targetStage != ApplicationStages.Offered)
        {
            var stageMsg = targetStage switch
            {
                ApplicationStages.Shortlisted => $"{candidate.FullName} shortlisted. Next: tap Invite Interview to email the interview link.",
                ApplicationStages.Rejected => "Applicant rejected.",
                _ => $"Moved to {targetStage}."
            };
            var nonOfferDetails = new Dictionary<string, string>
            {
                ["feedbackId"] = feedbackId.ToString(CultureInfo.InvariantCulture)
            };
            return new MutationResultDto(applicationId, targetStage, null, now, stageMsg, nonOfferDetails);
        }

        // Accepted / Approved for Onboarding: upsert formal Offer in recruitment.OnboardingOffers, start onboarding & send branded Android App download + temp login email.
        var offerId = await applications.UpsertOfferAsync(
            new OnboardingOfferRecord(
                0,
                caller.TenantKey,
                id,
                candidate.Id,
                request.JoiningDate,
                request.DepartmentCode?.Trim() ?? opening?.Department,
                request.ReportingManagerEmployeeId,
                request.LocationCode?.Trim() ?? opening?.Location,
                request.AnnualCtc ?? app.ExpectedCtc ?? 0m,
                request.OfferNotes?.Trim() ?? reason,
                "Issued",
                null,
                caller.UserId,
                now,
                now),
            ct);

        var onboardingId = await onboarding.EnsureStartedForShortlistAsync(caller.TenantKey, id, candidate.Id, ct);
        var details = new Dictionary<string, string>
        {
            ["feedbackId"] = feedbackId.ToString(CultureInfo.InvariantCulture),
            ["offerId"] = offerId.ToString(CultureInfo.InvariantCulture),
            ["onboardingId"] = onboardingId.ToString(CultureInfo.InvariantCulture),
            ["candidateName"] = candidate.FullName,
            ["email"] = candidate.Email
        };

        var message = $"{candidate.FullName} accepted and onboarding initialized.";
        var invitation = serviceProvider.GetService<ICandidateInvitation>();
        if (invitation is not null)
        {
            var creds = await invitation.IssueTemporaryOnboardingAccessAsync(
                caller.TenantKey,
                candidate.Id,
                candidate.Email,
                candidate.FullName,
                opening?.Title ?? "Kapsons Role",
                ct,
                phone: candidate.Phone);

            details["loginId"] = creds.LoginId;
            details["email"] = creds.Email;
            if (!string.IsNullOrWhiteSpace(creds.Phone))
            {
                details["phone"] = creds.Phone;
            }
            details["temporaryPassword"] = creds.TemporaryPassword;
            details["downloadUrl"] = creds.DownloadUrl;
            details["emailSent"] = creds.EmailSent ? "true" : "false";
            details["smsSent"] = creds.SmsSent ? "true" : "false";
            if (!string.IsNullOrWhiteSpace(creds.EmailFailure))
            {
                details["emailFailure"] = creds.EmailFailure;
            }
            if (!string.IsNullOrWhiteSpace(creds.SmsFailure))
            {
                details["smsFailure"] = creds.SmsFailure;
            }

            message = (creds.EmailSent, creds.SmsSent) switch
            {
                (true, true) => $"{candidate.FullName} accepted. Onboarding app invite emailed to {creds.Email} and texted to {creds.Phone}.",
                (true, false) => $"{candidate.FullName} accepted. Onboarding app invite & temporary credentials emailed to {creds.Email}.",
                (false, true) => $"{candidate.FullName} accepted. Onboarding app invite & temporary credentials texted to {creds.Phone}.",
                _ => $"{candidate.FullName} accepted. Temporary login ready (share credentials directly)."
            };
        }

        return new MutationResultDto(applicationId, targetStage, null, now, message, details);
    }

    public async Task<MutationResultDto> RateAsync(
        MobileCallerContext caller, string applicationId, RateApplicationRequest request, CancellationToken ct)
    {
        Require(caller, ApplicationsPermission);
        var id = ParseId(applicationId);
        var app = await applications.GetAsync(caller.TenantKey, id, ct)
            ?? throw new MobileNotFoundException($"Application {applicationId} was not found.");
        var now = DateTimeOffset.UtcNow;

        await applications.UpsertApplicationAsync(
            app with { Rating = request.Rating, UpdatedUtc = now },
            ct);

        return new MutationResultDto(applicationId, app.Stage, null, now, "Rating saved.");
    }

    public Task<ScreeningScorecardDto> GetScreeningAsync(
        MobileCallerContext caller, string applicationId, CancellationToken ct)
    {
        Require(caller, ApplicationsPermission);
        return Task.FromResult(new ScreeningScorecardDto(applicationId, [], null, null, "Draft", null));
    }

    public Task<MutationResultDto> SaveScreeningAsync(
        MobileCallerContext caller, string applicationId, SaveScreeningRequest request, CancellationToken ct)
    {
        Require(caller, ApplicationsPermission);
        return Task.FromResult(new MutationResultDto(applicationId, request.Submit ? "Submitted" : "Draft", null, DateTimeOffset.UtcNow));
    }

    private static long ParseId(string value) =>
        long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : throw new MobileValidationException("INVALID_ID", $"'{value}' is not a valid application id.");

    private static MobileApplicationListItemDto MapListItem(ApplicationSummaryRecord row) => new(
        row.Application.Id.ToString(CultureInfo.InvariantCulture),
        new PersonReferenceDto(row.Candidate.Id.ToString(CultureInfo.InvariantCulture), row.Candidate.FullName),
        row.Application.JobOpeningId,
        row.JobTitle,
        new StatusDto(row.Application.Stage, row.Application.Stage, ApplicationStages.Tone(row.Application.Stage)),
        row.Application.Rating,
        row.Application.AppliedUtc,
        []);

    private static void Require(MobileCallerContext caller, string permission)
    {
        if (!caller.Has(permission))
        {
            throw new MobileAccessDeniedException(permission);
        }
    }
}
