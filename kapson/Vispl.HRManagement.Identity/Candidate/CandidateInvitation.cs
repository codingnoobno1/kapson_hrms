using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vispl.HRManagement.BM.ITF.Admin;
using Vispl.HRManagement.BM.ITF.Candidate;
using Vispl.HRManagement.BM.ITF.Shared;
using Vispl.HRManagement.Mail.Shared;

namespace Vispl.HRManagement.Identity.Candidate;

/// <summary>
/// Issues the activation link and mails it. Lives here because this is where the identity side
/// already is; the mail side is a leaf the whole application shares.
/// </summary>
public sealed class CandidateInvitation(
    ICandidateActivationService activation,
    IEmailSender mailer,
    IOptions<MailOptions> mail,
    IConfiguration configuration,
    IHostEnvironment environment,
    IServiceProvider serviceProvider,
    ILogger<CandidateInvitation> logger) : ICandidateInvitation
{
    private const string DefaultDownloadUrl = "https://app-kapson-dev-um4u7q.azurewebsites.net/downloads/kapson-employee.apk";

    public async Task InviteAsync(
        string tenantKey,
        string email,
        string candidateName,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var token = await activation.RequestAsync(tenantKey, email, cancellationToken);

            if (token is null)
            {
                // No candidate, or already activated. Both are silent by design: saying which
                // would turn this into a way of testing whether an address has applied.
                return;
            }

            var link = CandidateLinks.Activation(mail.Value.PublicBaseUrl, tenantKey, token);

            var sent = await mailer.SendAsync(
                CandidateMail.Activation(email, candidateName, tenantKey, link), cancellationToken);

            if (sent.Sent)
            {
                return;
            }

            // Logged with the link in Development only, so a developer with no mail service
            // running can still finish the flow. Never anywhere else: an activation link in a
            // log file is a way in.
            if (environment.IsDevelopment())
            {
                logger.LogWarning(
                    "Mail did not send ({Reason}). Activation link for {Email}: {Link}",
                    sent.Failure, email, link);
            }
            else
            {
                logger.LogError(
                    "Could not mail the activation link to {Email}: {Reason}", email, sent.Failure);
            }
        }
        catch (Exception exception)
        {
            logger.LogError(exception,
                "Could not invite {Email}. Their application was still accepted.", email);
        }
    }

    public async Task<InterviewInviteDispatchResult> SendInterviewInviteAsync(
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
        CancellationToken cancellationToken = default)
    {
        var template = await LoadEmailTemplateAsync(tenantKey, cancellationToken);
        EmailSendResult sent;
        try
        {
            sent = await mailer.SendAsync(
                CandidateMail.InterviewInvite(
                    email, candidateName, tenantKey, jobTitle, roundLabel,
                    formattedDate, formattedTime, durationMinutes, mode,
                    locationOrLink, instructions, template),
                cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not mail interview invite to {Email}.", email);
            sent = EmailSendResult.Failed(ex.Message);
        }

        SmsSendResult smsSent = SmsSendResult.Failed("No phone number on application.");
        var normalizedPhone = ManagedSmsSender.NormalizePhone(phone);
        if (!string.IsNullOrWhiteSpace(normalizedPhone))
        {
            var smsSender = serviceProvider.GetService<ISmsSender>();
            if (smsSender is not null)
            {
                try
                {
                    var brand = string.IsNullOrWhiteSpace(template.BrandName) ? "KAPSONS" : template.BrandName.Trim();
                    var smsBody = $"Interview Invite ({brand} - {jobTitle}): {roundLabel} on {formattedDate} at {formattedTime} ({mode})." +
                                  (string.IsNullOrWhiteSpace(locationOrLink) ? "" : $" Link/Venue: {locationOrLink.Trim()}");
                    smsSent = await smsSender.SendAsync(new SmsMessage(normalizedPhone, smsBody), cancellationToken);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Could not send interview invite SMS to {Phone}.", normalizedPhone);
                    smsSent = SmsSendResult.Failed(ex.Message);
                }
            }
        }

        return new InterviewInviteDispatchResult(
            email.Trim().ToLowerInvariant(),
            sent.Sent,
            sent.Failure,
            normalizedPhone ?? phone?.Trim(),
            smsSent.Sent,
            smsSent.Failure);
    }

    public async Task<CandidateOnboardingCredentials> IssueTemporaryOnboardingAccessAsync(
        string tenantKey,
        long candidateId,
        string email,
        string candidateName,
        string jobTitle,
        CancellationToken cancellationToken = default,
        string? phone = null)
    {
        var (loginId, tempPassword) = await activation.ProvisionTemporaryLoginAsync(
            tenantKey, candidateId, email, candidateName, cancellationToken);

        var template = await LoadEmailTemplateAsync(tenantKey, cancellationToken);
        var configuredUrl = configuration["MobileApi:AndroidApkUrl"]?.Trim();
        var downloadUrl = !string.IsNullOrWhiteSpace(template.AndroidApkUrl)
            ? template.AndroidApkUrl.Trim()
            : (!string.IsNullOrWhiteSpace(configuredUrl) ? configuredUrl : DefaultDownloadUrl);

        EmailSendResult sent;
        try
        {
            sent = await mailer.SendAsync(
                CandidateMail.ShortlistedOnboarding(
                    email, candidateName, tenantKey, jobTitle, downloadUrl, loginId, tempPassword, template),
                cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not mail onboarding credentials to {Email}.", email);
            sent = EmailSendResult.Failed(ex.Message);
        }

        if (!sent.Sent)
        {
            logger.LogWarning(
                "Shortlisted onboarding email did not send to {Email} ({Reason}); credentials returned to HR for direct sharing.",
                email, sent.Failure);
        }

        SmsSendResult smsSent = SmsSendResult.Failed("No phone number on application.");
        var normalizedPhone = ManagedSmsSender.NormalizePhone(phone);
        if (!string.IsNullOrWhiteSpace(normalizedPhone))
        {
            var smsSender = serviceProvider.GetService<ISmsSender>();
            if (smsSender is not null)
            {
                try
                {
                    var smsBody = CandidateMail.ShortlistedSmsBody(
                        candidateName, tenantKey, jobTitle, downloadUrl, loginId, tempPassword, template);
                    smsSent = await smsSender.SendAsync(new SmsMessage(normalizedPhone, smsBody), cancellationToken);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Could not send onboarding SMS to {Phone}.", normalizedPhone);
                    smsSent = SmsSendResult.Failed(ex.Message);
                }
            }
            else
            {
                smsSent = SmsSendResult.Failed("SMS service is not registered.");
            }
        }

        return new CandidateOnboardingCredentials(
            loginId,
            email.Trim().ToLowerInvariant(),
            tempPassword,
            downloadUrl,
            sent.Sent,
            sent.Failure,
            normalizedPhone ?? phone?.Trim(),
            smsSent.Sent,
            smsSent.Failure);
    }

    private async Task<OnboardingEmailTemplateConfig> LoadEmailTemplateAsync(
        string tenantKey, CancellationToken cancellationToken)
    {
        try
        {
            var masters = serviceProvider.GetService<IMasterDataService>();
            if (masters is null)
            {
                return OnboardingEmailTemplateConfig.Default();
            }

            var items = await masters.GetActiveAsync(
                tenantKey, OnboardingEmailTemplateConfig.MasterCategory, cancellationToken);
            var match = items.FirstOrDefault(x =>
                string.Equals(x.Code, OnboardingEmailTemplateConfig.MasterCode, StringComparison.OrdinalIgnoreCase));
            return OnboardingEmailTemplateConfig.ParseOrDefault(match?.MetadataJson);
        }
        catch
        {
            return OnboardingEmailTemplateConfig.Default();
        }
    }
}
