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
    /// Sent when HR shortlists/approves a candidate for onboarding: branded Kapson HTML email
    /// with the official logo, direct Android APK download button, temporary login ID, and password.
    /// </summary>
    public static EmailMessage ShortlistedOnboarding(
        string toAddress,
        string candidateName,
        string companyName,
        string jobTitle,
        string downloadUrl,
        string loginId,
        string temporaryPassword,
        OnboardingEmailTemplateConfig? template = null)
    {
        var cfg = template ?? OnboardingEmailTemplateConfig.Default();
        var brand = !string.IsNullOrWhiteSpace(cfg.BrandName)
            ? cfg.BrandName.Trim()
            : (string.IsNullOrWhiteSpace(companyName) ? "KAPSONS" : companyName.ToUpperInvariant());
        var effectiveApkUrl = !string.IsNullOrWhiteSpace(cfg.AndroidApkUrl) ? cfg.AndroidApkUrl.Trim() : downloadUrl;
        var effectivePortalUrl = !string.IsNullOrWhiteSpace(cfg.DownloadPortalUrl)
            ? cfg.DownloadPortalUrl.Trim()
            : "https://app-kapson-dev-um4u7q.azurewebsites.net/download";
        var headerBg = SafeColor(cfg.HeaderBgColor, "#FFFFFF");
        var accent = SafeColor(cfg.AccentColor, "#FF6153");
        var isLightHeader = headerBg.Equals("#FFFFFF", StringComparison.OrdinalIgnoreCase) ||
                            headerBg.Equals("#FFF", StringComparison.OrdinalIgnoreCase) ||
                            headerBg.Equals("#F8FAFC", StringComparison.OrdinalIgnoreCase);
        var taglineColor = isLightHeader ? "#475569" : "#cbd5e1";

        string Fill(string raw) => (raw ?? string.Empty)
            .Replace("{{CandidateName}}", candidateName, StringComparison.OrdinalIgnoreCase)
            .Replace("{{JobTitle}}", jobTitle, StringComparison.OrdinalIgnoreCase)
            .Replace("{{BrandName}}", brand, StringComparison.OrdinalIgnoreCase)
            .Replace("{{LoginId}}", loginId, StringComparison.OrdinalIgnoreCase)
            .Replace("{{Email}}", toAddress, StringComparison.OrdinalIgnoreCase)
            .Replace("{{TemporaryPassword}}", temporaryPassword, StringComparison.OrdinalIgnoreCase)
            .Replace("{{DownloadUrl}}", effectiveApkUrl, StringComparison.OrdinalIgnoreCase)
            .Replace("{{PortalUrl}}", effectivePortalUrl, StringComparison.OrdinalIgnoreCase);

        var subject = Fill(cfg.SubjectTemplate);
        var headline = Fill(cfg.HeadlineTemplate);
        var intro = Fill(cfg.IntroTemplate);
        var ctaText = Fill(cfg.CtaButtonText);
        var footerNote = Fill(cfg.FooterNote);
        var tagline = cfg.Tagline?.Trim() ?? "DOOR TO GLOBAL FASHION";
        var logoUrl = cfg.LogoUrl?.Trim() ?? string.Empty;

        var text =
            $"""
             {brand} — {tagline}

             {headline}

             {intro}

             Direct Android APK Download: {effectiveApkUrl}
             All Apps Download Portal: {effectivePortalUrl}

             YOUR TEMPORARY APP CREDENTIALS
             - Login ID: {loginId}
             - Email: {toAddress}
             - Temporary Password: {temporaryPassword}

             1. Download and install the {brand} Android App (.apk) from the link above.
             2. Sign in using your Temporary Login ID (or Email) and Temporary Password.
             3. Complete your 9-step Employee Onboarding profile & upload required documents.

             {footerNote}
             {brand} HR Team
             """;

        var logoMarkup = !string.IsNullOrWhiteSpace(logoUrl)
            ? $"""<img src="{Escape(logoUrl)}" alt="{Escape(brand)}" width="185" height="40" style="display:block;width:185px;height:40px;object-fit:contain;margin:0 auto 8px auto;" />"""
            : $"""<div style="font-size:24px;font-weight:800;letter-spacing:0.16em;color:{(isLightHeader ? "#0f172a" : "#ffffff")};line-height:1.2;">{Escape(brand)}</div>""";

        var stepsMarkup = cfg.ShowStepsGuide
            ? $"""
               <div style="margin:22px 0 8px 0;padding:16px 18px;background:#f8fafc;border-radius:10px;border:1px solid #e2e8f0;">
                 <div style="font-size:12px;font-weight:700;letter-spacing:0.06em;text-transform:uppercase;color:#475569;margin-bottom:10px;">Quick Start Guide</div>
                 <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="font-size:13px;color:#334155;line-height:1.55;">
                   <tr><td style="padding:3px 0;"><strong style="color:{accent};">1.</strong> Tap the button above to download &amp; install the <strong>{Escape(brand)} Android App (.apk)</strong>.</td></tr>
                   <tr><td style="padding:3px 0;"><strong style="color:{accent};">2.</strong> Sign in with your <strong>Temporary Login ID</strong> (or email) and <strong>Temporary Password</strong>.</td></tr>
                   <tr><td style="padding:3px 0;"><strong style="color:{accent};">3.</strong> Complete your <strong>9-step Employee Onboarding</strong> profile and upload your documents.</td></tr>
                 </table>
               </div>
               """
            : string.Empty;

        var html =
            $"""
             <!DOCTYPE html>
             <html>
             <body style="margin:0;padding:0;background-color:#f1f5f9;font-family:'Segoe UI',Arial,Helvetica,sans-serif;">
               <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="background-color:#f1f5f9;padding:28px 14px;">
                 <tr>
                   <td align="center">
                     <table role="presentation" width="600" cellpadding="0" cellspacing="0" style="max-width:600px;width:100%;background:#ffffff;border-radius:14px;overflow:hidden;box-shadow:0 6px 24px rgba(15,23,42,0.08);border:1px solid #e2e8f0;">
                       <tr>
                         <td style="background:{headerBg};padding:26px 28px 22px 28px;text-align:center;border-bottom:4px solid {accent};">
                           {logoMarkup}
                           <div style="font-size:11px;font-weight:600;letter-spacing:0.22em;color:{taglineColor};margin-top:4px;text-transform:uppercase;">{Escape(tagline)}</div>
                         </td>
                       </tr>
                       <tr>
                         <td style="padding:28px 30px 24px 30px;color:#1e293b;">
                           <div style="display:inline-block;padding:5px 12px;border-radius:999px;background:#ecfdf5;color:#047857;font-size:12px;font-weight:700;letter-spacing:0.04em;text-transform:uppercase;margin-bottom:14px;">Shortlisted · {Escape(jobTitle)}</div>
                           <h1 style="margin:0 0 12px 0;font-size:22px;line-height:1.3;color:#0f172a;">{Escape(headline)}</h1>
                           <p style="margin:0 0 22px 0;font-size:15px;line-height:1.65;color:#334155;">{Escape(intro)}</p>

                           <div style="text-align:center;margin:24px 0;">
                             <a href="{Escape(effectiveApkUrl)}"
                                style="display:inline-block;padding:14px 28px;border-radius:10px;background:{accent};color:#ffffff;font-size:15px;font-weight:700;text-decoration:none;letter-spacing:0.01em;">
                               {Escape(ctaText)}
                             </a>
                           </div>

                           <div style="background:#0f172a;border-radius:12px;padding:18px 20px;margin:20px 0;color:#f8fafc;">
                             <div style="font-size:11px;font-weight:700;letter-spacing:0.1em;text-transform:uppercase;color:#94a3b8;margin-bottom:10px;">Your Temporary Onboarding Credentials</div>
                             <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="font-size:14px;line-height:1.8;">
                               <tr>
                                 <td style="color:#94a3b8;width:155px;">Login ID:</td>
                                 <td style="font-family:Consolas,monospace;font-weight:700;color:#ffffff;">{Escape(loginId)}</td>
                               </tr>
                               <tr>
                                 <td style="color:#94a3b8;">Registered Email:</td>
                                 <td style="font-family:Consolas,monospace;color:#e2e8f0;">{Escape(toAddress)}</td>
                               </tr>
                               <tr>
                                 <td style="color:#94a3b8;">Temporary Password:</td>
                                 <td style="font-family:Consolas,monospace;font-weight:700;color:{accent};font-size:15px;">{Escape(temporaryPassword)}</td>
                               </tr>
                             </table>
                           </div>

                           {stepsMarkup}

                           <p style="margin:18px 0 0 0;font-size:12px;color:#64748b;line-height:1.6;">
                             Direct APK link: <a href="{Escape(effectiveApkUrl)}" style="color:{accent};word-break:break-all;">{Escape(effectiveApkUrl)}</a><br />
                             Download portal: <a href="{Escape(effectivePortalUrl)}" style="color:{accent};word-break:break-all;">{Escape(effectivePortalUrl)}</a>
                           </p>
                         </td>
                       </tr>
                       <tr>
                         <td style="background:#f8fafc;padding:18px 30px;border-top:1px solid #e2e8f0;font-size:12px;color:#64748b;line-height:1.55;">
                           <p style="margin:0 0 6px 0;">{Escape(footerNote)}</p>
                           <p style="margin:0;font-weight:700;color:#334155;">{Escape(brand)} HR Team</p>
                         </td>
                       </tr>
                     </table>
                   </td>
                 </tr>
               </table>
             </body>
             </html>
             """;

        return new EmailMessage(toAddress, candidateName, subject, text, html);
    }

    public static EmailMessage InterviewInvite(
        string toAddress,
        string candidateName,
        string companyName,
        string jobTitle,
        string roundLabel,
        string formattedDate,
        string formattedTime,
        int durationMinutes,
        string mode,
        string? locationOrLink,
        string? instructions,
        OnboardingEmailTemplateConfig? template = null)
    {
        var cfg = template ?? OnboardingEmailTemplateConfig.Default();
        var brand = !string.IsNullOrWhiteSpace(cfg.BrandName)
            ? cfg.BrandName.Trim()
            : (string.IsNullOrWhiteSpace(companyName) ? "KAPSONS" : companyName.ToUpperInvariant());
        var headerBg = SafeColor(cfg.HeaderBgColor, "#FFFFFF");
        var accent = SafeColor(cfg.AccentColor, "#FF6153");
        var isLightHeader = headerBg.Equals("#FFFFFF", StringComparison.OrdinalIgnoreCase) ||
                            headerBg.Equals("#FFF", StringComparison.OrdinalIgnoreCase) ||
                            headerBg.Equals("#F8FAFC", StringComparison.OrdinalIgnoreCase);
        var taglineColor = isLightHeader ? "#475569" : "#cbd5e1";
        var tagline = cfg.Tagline?.Trim() ?? "DOOR TO GLOBAL FASHION";
        var logoUrl = cfg.LogoUrl?.Trim() ?? "https://kapsons.com/assets/images/logo-black_r.png";
        var footerNote = cfg.FooterNote?.Trim() ?? "Kapsons never requests any payment or fee at any stage of hiring.";

        var isUrl = !string.IsNullOrWhiteSpace(locationOrLink) &&
                    (locationOrLink.Trim().StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                     locationOrLink.Trim().StartsWith("https://", StringComparison.OrdinalIgnoreCase));

        var subject = $"Interview Invitation — {jobTitle} ({roundLabel}) at {brand}";

        var text =
            $"""
             {brand} — {tagline}

             Hello {candidateName},

             You are invited for an interview for the position of {jobTitle} at {brand}.

             INTERVIEW DETAILS
             - Round: {roundLabel}
             - Date: {formattedDate}
             - Time: {formattedTime} ({durationMinutes} mins)
             - Mode: {mode}
             {(string.IsNullOrWhiteSpace(locationOrLink) ? "" : $"- {(isUrl ? "Meeting Link" : "Location")}: {locationOrLink.Trim()}\n")}{(string.IsNullOrWhiteSpace(instructions) ? "" : $"- Notes: {instructions.Trim()}\n")}
             Please join 5 minutes before the scheduled time.

             {footerNote}
             {brand} HR Team
             """;

        var logoMarkup = !string.IsNullOrWhiteSpace(logoUrl)
            ? $"""<img src="{Escape(logoUrl)}" alt="{Escape(brand)}" width="185" height="40" style="display:block;width:185px;height:40px;object-fit:contain;margin:0 auto 8px auto;" />"""
            : $"""<div style="font-size:24px;font-weight:800;letter-spacing:0.16em;color:{(isLightHeader ? "#0f172a" : "#ffffff")};line-height:1.2;">{Escape(brand)}</div>""";

        var ctaMarkup = isUrl
            ? $"""
               <div style="text-align:center;margin:24px 0;">
                 <a href="{Escape(locationOrLink!.Trim())}"
                    style="display:inline-block;padding:14px 28px;border-radius:10px;background:{accent};color:#ffffff;font-size:15px;font-weight:700;text-decoration:none;">
                   Join Interview Meeting
                 </a>
               </div>
               """
            : string.Empty;

        var placeRow = string.IsNullOrWhiteSpace(locationOrLink)
            ? string.Empty
            : $"""
               <tr>
                 <td style="color:#94a3b8;width:140px;">{(isUrl ? "Meeting Link:" : "Venue / Location:")}</td>
                 <td style="color:#ffffff;word-break:break-all;">{(isUrl ? $"""<a href="{Escape(locationOrLink.Trim())}" style="color:{accent};">{Escape(locationOrLink.Trim())}</a>""" : Escape(locationOrLink.Trim()))}</td>
               </tr>
               """;

        var notesBlock = string.IsNullOrWhiteSpace(instructions)
            ? string.Empty
            : $"""
               <div style="margin:16px 0;padding:14px 16px;background:#f8fafc;border-radius:10px;border:1px solid #e2e8f0;font-size:13px;color:#334155;">
                 <strong>Instructions from HR:</strong><br />{Escape(instructions.Trim())}
               </div>
               """;

        var html =
            $"""
             <!DOCTYPE html>
             <html>
             <body style="margin:0;padding:0;background-color:#f1f5f9;font-family:'Segoe UI',Arial,Helvetica,sans-serif;">
               <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="background-color:#f1f5f9;padding:28px 14px;">
                 <tr>
                   <td align="center">
                     <table role="presentation" width="600" cellpadding="0" cellspacing="0" style="max-width:600px;width:100%;background:#ffffff;border-radius:14px;overflow:hidden;box-shadow:0 6px 24px rgba(15,23,42,0.08);border:1px solid #e2e8f0;">
                       <tr>
                         <td style="background:{headerBg};padding:26px 28px 22px 28px;text-align:center;border-bottom:4px solid {accent};">
                           {logoMarkup}
                           <div style="font-size:11px;font-weight:600;letter-spacing:0.22em;color:{taglineColor};margin-top:4px;text-transform:uppercase;">{Escape(tagline)}</div>
                         </td>
                       </tr>
                       <tr>
                         <td style="padding:28px 30px 24px 30px;color:#1e293b;">
                           <div style="display:inline-block;padding:5px 12px;border-radius:999px;background:#eff6ff;color:#1d4ed8;font-size:12px;font-weight:700;letter-spacing:0.04em;text-transform:uppercase;margin-bottom:14px;">Interview Invitation · {Escape(jobTitle)}</div>
                           <h1 style="margin:0 0 12px 0;font-size:22px;line-height:1.3;color:#0f172a;">Hello {Escape(candidateName)},</h1>
                           <p style="margin:0 0 20px 0;font-size:15px;line-height:1.65;color:#334155;">
                             We are pleased to invite you for the <strong>{Escape(roundLabel)}</strong> interview for <strong>{Escape(jobTitle)}</strong> at <strong>{Escape(brand)}</strong>.
                           </p>

                           <div style="background:#0f172a;border-radius:12px;padding:18px 20px;margin:18px 0;color:#f8fafc;">
                             <div style="font-size:11px;font-weight:700;letter-spacing:0.1em;text-transform:uppercase;color:#94a3b8;margin-bottom:10px;">Interview Schedule</div>
                             <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="font-size:14px;line-height:1.8;">
                               <tr><td style="color:#94a3b8;width:140px;">Round:</td><td style="font-weight:700;color:#ffffff;">{Escape(roundLabel)}</td></tr>
                               <tr><td style="color:#94a3b8;">Date &amp; Time:</td><td style="font-weight:700;color:{accent};">{Escape(formattedDate)} · {Escape(formattedTime)} ({durationMinutes} mins)</td></tr>
                               <tr><td style="color:#94a3b8;">Mode:</td><td style="color:#e2e8f0;">{Escape(mode)}</td></tr>
                               {placeRow}
                             </table>
                           </div>

                           {ctaMarkup}
                           {notesBlock}

                           <p style="margin:16px 0 0 0;font-size:13px;color:#64748b;">Please join 5 minutes before the scheduled time. After your interview and final acceptance, you will receive your official {Escape(brand)} Android App onboarding credentials.</p>
                         </td>
                       </tr>
                       <tr>
                         <td style="background:#f8fafc;padding:18px 30px;border-top:1px solid #e2e8f0;font-size:12px;color:#64748b;line-height:1.55;">
                           <p style="margin:0 0 6px 0;">{Escape(footerNote)}</p>
                           <p style="margin:0;font-weight:700;color:#334155;">{Escape(brand)} HR Team</p>
                         </td>
                       </tr>
                     </table>
                   </td>
                 </tr>
               </table>
             </body>
             </html>
             """;

        return new EmailMessage(toAddress, candidateName, subject, text, html);
    }

    public static string ShortlistedSmsBody(
        string candidateName,
        string companyName,
        string jobTitle,
        string downloadUrl,
        string loginId,
        string temporaryPassword,
        OnboardingEmailTemplateConfig? template = null)
    {
        var cfg = template ?? OnboardingEmailTemplateConfig.Default();
        var brand = !string.IsNullOrWhiteSpace(cfg.BrandName)
            ? cfg.BrandName.Trim()
            : (string.IsNullOrWhiteSpace(companyName) ? "KAPSONS" : companyName.ToUpperInvariant());
        var effectiveUrl = !string.IsNullOrWhiteSpace(cfg.AndroidApkUrl) ? cfg.AndroidApkUrl.Trim() : downloadUrl;
        var raw = string.IsNullOrWhiteSpace(cfg.SmsTemplate)
            ? OnboardingEmailTemplateConfig.Default().SmsTemplate
            : cfg.SmsTemplate;

        return raw
            .Replace("{{CandidateName}}", candidateName, StringComparison.OrdinalIgnoreCase)
            .Replace("{{JobTitle}}", jobTitle, StringComparison.OrdinalIgnoreCase)
            .Replace("{{BrandName}}", brand, StringComparison.OrdinalIgnoreCase)
            .Replace("{{LoginId}}", loginId, StringComparison.OrdinalIgnoreCase)
            .Replace("{{TemporaryPassword}}", temporaryPassword, StringComparison.OrdinalIgnoreCase)
            .Replace("{{DownloadUrl}}", effectiveUrl, StringComparison.OrdinalIgnoreCase);
    }

    private static string SafeColor(string? hex, string fallback) =>
        !string.IsNullOrWhiteSpace(hex) && hex.Trim().StartsWith('#') && hex.Trim().Length is 4 or 7
            ? hex.Trim()
            : fallback;

    private static string Escape(string value) => WebUtility.HtmlEncode(value);
}
