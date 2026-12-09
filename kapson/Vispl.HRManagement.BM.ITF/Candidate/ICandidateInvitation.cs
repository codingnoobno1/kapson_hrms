namespace Vispl.HRManagement.BM.ITF.Candidate;

/// <summary>
/// Issues a candidate's activation link and emails it.
///
/// One place, because there are two ways to apply — the public API and the career site's own
/// apply page — and the orchestration used to live in the API controller. Only API
/// submissions got an email; somebody applying through the website was told one had been sent
/// and never received it, which is the worst of both.
///
/// It stays out of <c>IApplicationService</c> deliberately. Recruitment does not know about
/// identity or mail and should not learn; this is the seam where those three meet.
/// </summary>
public sealed record CandidateOnboardingCredentials(
    string LoginId,
    string Email,
    string TemporaryPassword,
    string DownloadUrl,
    bool EmailSent,
    string? EmailFailure = null,
    string? Phone = null,
    bool SmsSent = false,
    string? SmsFailure = null);

public sealed record InterviewInviteDispatchResult(
    string Email,
    bool EmailSent,
    string? EmailFailure = null,
    string? Phone = null,
    bool SmsSent = false,
    string? SmsFailure = null);

public interface ICandidateInvitation
{
    /// <summary>
    /// Never throws. Applying has already succeeded by the time this runs, and losing a CV
    /// because a mail server was unreachable is the wrong trade — a missing link can be
    /// requested again from the onboarding page.
    /// </summary>
    Task InviteAsync(
        string tenantKey,
        string email,
        string candidateName,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends the branded Interview Invitation email (with meeting link / venue, date, time, mode)
    /// and optional SMS when HR schedules an interview for a shortlisted candidate.
    /// </summary>
    Task<InterviewInviteDispatchResult> SendInterviewInviteAsync(
        string tenantKey,
        string email,
        string candidateName,
        string jobTitle,
        string roundLabel,
        string formattedDate,
        string formattedTime,
        int durationMinutes,
        string mode,
        string? locationOrLink,
        string? instructions,
        string? phone = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Provisions or refreshes temporary mobile login credentials for an accepted candidate
    /// and dispatches them via Email and Managed SMS along with the Android app download link.
    /// </summary>
    Task<CandidateOnboardingCredentials> IssueTemporaryOnboardingAccessAsync(
        string tenantKey,
        long candidateId,
        string email,
        string candidateName,
        string jobTitle,
        CancellationToken cancellationToken = default,
        string? phone = null);
}
