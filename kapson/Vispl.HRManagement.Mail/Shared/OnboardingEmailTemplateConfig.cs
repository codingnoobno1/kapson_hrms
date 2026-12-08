using System.Text.Json;

namespace Vispl.HRManagement.Mail.Shared;

/// <summary>
/// Customizable branded email configuration stored per tenant in MasterOptions
/// (Category = "EMAIL_TEMPLATE", Code = "SHORTLIST_ONBOARDING").
/// </summary>
public sealed class OnboardingEmailTemplateConfig
{
    public const string MasterCategory = "EMAIL_TEMPLATE";
    public const string MasterCode = "SHORTLIST_ONBOARDING";

    public string BrandName { get; set; } = "KAPSONS";
    public string Tagline { get; set; } = "DOOR TO GLOBAL FASHION";
    public string LogoUrl { get; set; } = "https://kapsons.com/assets/images/logo-black_r.png";
    public string HeaderBgColor { get; set; } = "#FFFFFF";
    public string AccentColor { get; set; } = "#FF6153";
    public string SubjectTemplate { get; set; } = "Congratulations! You're Shortlisted at {{BrandName}} — Download App & Start Onboarding";
    public string HeadlineTemplate { get; set; } = "Welcome to {{BrandName}}, {{CandidateName}}!";
    public string IntroTemplate { get; set; } = "Congratulations! Your application for {{JobTitle}} at {{BrandName}} has been shortlisted. Download the official {{BrandName}} Android App below and sign in with your temporary credentials to complete your 9-step Employee Onboarding.";
    public string CtaButtonText { get; set; } = "Download {{BrandName}} Android App (.apk)";
    public string AndroidApkUrl { get; set; } = "https://app-kapson-dev-um4u7q.azurewebsites.net/downloads/kapson-employee.apk";
    public string DownloadPortalUrl { get; set; } = "https://app-kapson-dev-um4u7q.azurewebsites.net/download";
    public string FooterNote { get; set; } = "Need assistance? Contact Kapsons HR People Operations. Kapsons never requests any payment or fee at any stage of hiring.";
    public bool ShowStepsGuide { get; set; } = true;
    public string SmsTemplate { get; set; } = "Congrats {{CandidateName}}! Shortlisted for {{JobTitle}} at {{BrandName}}. Download Android App: {{DownloadUrl}} | Login ID: {{LoginId}} | Temp Password: {{TemporaryPassword}}";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static OnboardingEmailTemplateConfig Default() => new();

    public static OnboardingEmailTemplateConfig ParseOrDefault(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Default();
        }

        try
        {
            return JsonSerializer.Deserialize<OnboardingEmailTemplateConfig>(json, Json) ?? Default();
        }
        catch
        {
            return Default();
        }
    }

    public string ToJson() => JsonSerializer.Serialize(this, Json);
}
