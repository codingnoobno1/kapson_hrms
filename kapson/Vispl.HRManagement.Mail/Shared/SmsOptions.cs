namespace Vispl.HRManagement.Mail.Shared;

/// <summary>
/// Configuration for managed SMS dispatch (bound from the <c>Sms</c> section).
/// Supports Azure Communication Services SMS (<c>Provider = "Azure"</c>) and India DLT-ready
/// REST providers (<c>Fast2Sms</c> / <c>Msg91</c>).
/// </summary>
public sealed class SmsOptions
{
    public const string SectionName = "Sms";

    public bool Enabled { get; set; } = true;

    /// <summary>Provider key: "Azure" (default), "Fast2Sms", or "Msg91".</summary>
    public string Provider { get; set; } = "Azure";

    /// <summary>Default E.164 country prefix applied to 10-digit local numbers (e.g. "+91").</summary>
    public string DefaultCountryCode { get; set; } = "+91";

    /// <summary>
    /// Azure Communication Services connection string. Falls back to
    /// <c>Mail:AzureCommunicationConnectionString</c> when left blank.
    /// </summary>
    public string? AzureCommunicationConnectionString { get; set; }

    /// <summary>SMS-enabled phone number purchased in Azure Communication Services (E.164, e.g. "+18005550199").</summary>
    public string? AzureFromPhoneNumber { get; set; }

    /// <summary>Optional Fast2SMS API key for instant India SMS delivery.</summary>
    public string? Fast2SmsApiKey { get; set; }

    /// <summary>Optional MSG91 AuthKey + DLT TemplateId for India transactional SMS.</summary>
    public string? Msg91AuthKey { get; set; }
    public string? Msg91TemplateId { get; set; }
    public string? Msg91SenderId { get; set; }
}
