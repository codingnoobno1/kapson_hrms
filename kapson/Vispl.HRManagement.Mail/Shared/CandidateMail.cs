using System.Net;
using Vispl.HRManagement.BM.ITF.Shared;

namespace Vispl.HRManagement.Mail.Shared;

/// <summary>
/// The messages a candidate receives.
///
/// Written here rather than in a template file because there are two of them and both are
/// mostly one link. Every value that reaches the HTML is escaped: a candidate supplies their
/// own name, and a name is not a safe thing to concatenate into markup.
/// </summary>
public static class CandidateMail
{
    /// <summary>
    /// Sent when somebody applies. The link is what makes the rest of the pipeline reachable —
    /// an offer can only be accepted while signed in — so the mail leads with it rather than
    /// burying it under a paragraph of welcome.
    /// </summary>
    public static EmailMessage Activation(
        string toAddress, string candidateName, string companyName, string activationUrl)
    {
        var subject = $"Set up your {companyName} application account";

        var text =
            $"""
             Hello {candidateName},

             Thanks for applying to {companyName}. Set a password to track your application
             and complete your joining formalities:

             {activationUrl}

             The link is valid for 24 hours. If it expires you can request another from the
             onboarding page.

             You will not be asked for a payment at any stage. If anyone asks you for one,
             it is not us.

             {companyName}
             """;

        var html =
            $"""
             <p>Hello {Escape(candidateName)},</p>
             <p>Thanks for applying to {Escape(companyName)}. Set a password to track your
             application and complete your joining formalities.</p>
             <p><a href="{Escape(activationUrl)}"
                   style="display:inline-block;padding:11px 20px;border-radius:8px;
                          background:#2563eb;color:#ffffff;font-weight:600;
                          text-decoration:none">Set my password</a></p>
             <p style="color:#64748b;font-size:13px">
               Or paste this into your browser:<br />
               <span style="word-break:break-all">{Escape(activationUrl)}</span>
             </p>
             <p style="color:#64748b;font-size:13px">
               The link is valid for 24 hours. If it expires you can request another from the
               onboarding page.
             </p>
             <p style="color:#64748b;font-size:13px">
               You will not be asked for a payment at any stage. If anyone asks you for one,
               it is not us.
             </p>
             <p>{Escape(companyName)}</p>
             """;

        return new EmailMessage(toAddress, candidateName, subject, text, html);
    }

    /// <summary>
    /// Sent when an offer is accepted and the checklist appears. Onboarding is the step where
    /// candidates go quiet, so this says what is outstanding rather than only that it exists.
    /// </summary>
    public static EmailMessage OnboardingReady(
        string toAddress, string candidateName, string companyName, string onboardingUrl, int outstanding)
    {
        var subject = $"Your {companyName} joining checklist is ready";

        var work = outstanding == 1
            ? "There is 1 item left for you to complete."
            : $"There are {outstanding} items left for you to complete.";

        var text =
            $"""
             Hello {candidateName},

             Welcome aboard. Your joining checklist is ready. {work}

             {onboardingUrl}

             {companyName}
             """;

        var html =
            $"""
             <p>Hello {Escape(candidateName)},</p>
             <p>Welcome aboard. Your joining checklist is ready. {Escape(work)}</p>
             <p><a href="{Escape(onboardingUrl)}"
                   style="display:inline-block;padding:11px 20px;border-radius:8px;
                          background:#2563eb;color:#ffffff;font-weight:600;
                          text-decoration:none">Open my checklist</a></p>
             <p>{Escape(companyName)}</p>
             """;

        return new EmailMessage(toAddress, candidateName, subject, text, html);
    }

    /// <summary>
    /// Sent when HR shortlists/approves a candidate for onboarding: includes the app download
    /// link along with their temporary login ID and temporary password.
    /// </summary>
    public static EmailMessage ShortlistedOnboarding(
        string toAddress,
        string candidateName,
        string companyName,
        string jobTitle,
        string downloadUrl,
        string loginId,
        string temporaryPassword)
    {
        var brand = string.IsNullOrWhiteSpace(companyName) ? "KAPSONS" : companyName.ToUpperInvariant();
        var subject = $"You're shortlisted at {brand} — Download Android App & Complete Onboarding";
        var portalUrl = "https://app-kapson-dev-um4u7q.azurewebsites.net/download";

        var text =
            $"""
             Hello {candidateName},

             Congratulations! Your application for {jobTitle} at {brand} has been shortlisted.

             Download the {brand} Android App and sign in with your temporary credentials to complete your 9-step Employee Onboarding:

             Direct Android APK Download: {downloadUrl}
             All Apps Download Page: {portalUrl}

             Temporary Login ID: {loginId} (or your email: {toAddress})
             Temporary Password: {temporaryPassword}

             Once you sign in, the app will open directly on your 9-step Employee Onboarding form.

             {brand} HR Team
             """;

        var html =
            $"""
             <div style="font-family:Segoe UI,Arial,sans-serif;max-width:560px;margin:0 auto;color:#1e293b;">
               <h2 style="color:#0f172a;margin-bottom:6px;">Congratulations, {Escape(candidateName)}!</h2>
               <p>Your application for <strong>{Escape(jobTitle)}</strong> at <strong>{Escape(brand)}</strong> has been <strong>shortlisted</strong>.</p>
               <p>Download the <strong>{Escape(brand)} Android App</strong> and sign in with your temporary credentials below to complete your 9-step Employee Onboarding:</p>
               <p style="margin:20px 0;">
                 <a href="{Escape(downloadUrl)}"
                    style="display:inline-block;padding:13px 24px;border-radius:8px;
                           background:#FF6153;color:#ffffff;font-weight:700;
                           text-decoration:none">Download Android App (.apk)</a>
               </p>
               <div style="background:#f8fafc;border:1px solid #e2e8f0;border-radius:10px;padding:16px 18px;margin:16px 0;font-family:Consolas,monospace;line-height:1.7;">
                 <div><strong>Login ID:</strong> {Escape(loginId)}</div>
                 <div><strong>Or Email:</strong> {Escape(toAddress)}</div>
                 <div><strong>Temporary Password:</strong> {Escape(temporaryPassword)}</div>
                 <div><strong>Android APK Link:</strong> <a href="{Escape(downloadUrl)}">{Escape(downloadUrl)}</a></div>
                 <div><strong>Download Portal:</strong> <a href="{Escape(portalUrl)}">{Escape(portalUrl)}</a></div>
               </div>
               <p style="color:#64748b;font-size:13px;">Once signed in, the app opens directly on your 9-step Employee Onboarding wizard.</p>
               <p style="margin-top:20px;"><strong>{Escape(brand)} HR Team</strong></p>
             </div>
             """;

        return new EmailMessage(toAddress, candidateName, subject, text, html);
    }

    private static string Escape(string value) => WebUtility.HtmlEncode(value);
}
