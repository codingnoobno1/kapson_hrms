using System.Net.Http.Json;
using AcsSms = Azure.Communication.Sms;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vispl.HRManagement.BM.ITF.Shared;

namespace Vispl.HRManagement.Mail.Shared;

/// <summary>
/// Dispatches onboarding SMS via Azure Communication Services SMS (default), Fast2SMS, or MSG91.
/// Never throws on transport failure — returns a structured <see cref="SmsSendResult"/> so HR
/// always sees exact delivery status and can fall back to one-tap device SMS if needed.
/// </summary>
public sealed class ManagedSmsSender(
    HttpClient http,
    IOptions<SmsOptions> smsOptions,
    IOptions<MailOptions> mailOptions,
    ILogger<ManagedSmsSender> logger) : ISmsSender
{
    private readonly SmsOptions settings = smsOptions.Value;
    private readonly MailOptions mail = mailOptions.Value;

    private string? EffectiveAzureConnStr =>
        !string.IsNullOrWhiteSpace(settings.AzureCommunicationConnectionString)
            ? settings.AzureCommunicationConnectionString
            : mail.AzureCommunicationConnectionString;

    private bool HasAzureSms =>
        !string.IsNullOrWhiteSpace(EffectiveAzureConnStr) &&
        !string.IsNullOrWhiteSpace(settings.AzureFromPhoneNumber);

    private bool HasFast2Sms =>
        !string.IsNullOrWhiteSpace(settings.Fast2SmsApiKey);

    private bool HasMsg91 =>
        !string.IsNullOrWhiteSpace(settings.Msg91AuthKey) &&
        !string.IsNullOrWhiteSpace(settings.Msg91TemplateId);

    public string ProviderName => settings.Provider?.Trim() switch
    {
        var p when string.Equals(p, "Fast2Sms", StringComparison.OrdinalIgnoreCase) => "Fast2SMS",
        var p when string.Equals(p, "Msg91", StringComparison.OrdinalIgnoreCase) => "MSG91",
        _ => "Azure Communication Services SMS"
    };

    public bool IsConfigured =>
        settings.Enabled && settings.Provider?.Trim() switch
        {
            var p when string.Equals(p, "Fast2Sms", StringComparison.OrdinalIgnoreCase) => HasFast2Sms,
            var p when string.Equals(p, "Msg91", StringComparison.OrdinalIgnoreCase) => HasMsg91,
            _ => HasAzureSms
        };

    public async Task<SmsSendResult> SendAsync(
        SmsMessage message, CancellationToken cancellationToken = default)
    {
        var normalized = NormalizePhone(message.ToPhoneNumber, settings.DefaultCountryCode);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return SmsSendResult.Failed("Candidate phone number is missing or invalid.");
        }

        if (!settings.Enabled)
        {
            return SmsSendResult.Failed("SMS delivery is disabled.");
        }

        if (!IsConfigured)
        {
            return SmsSendResult.Failed(
                $"{ProviderName} is not configured yet (assign an SMS sender number in Azure or configure Fast2SMS/MSG91).");
        }

        try
        {
            if (string.Equals(settings.Provider, "Fast2Sms", StringComparison.OrdinalIgnoreCase))
            {
                return await SendViaFast2SmsAsync(normalized, message.Body, cancellationToken);
            }

            if (string.Equals(settings.Provider, "Msg91", StringComparison.OrdinalIgnoreCase))
            {
                return await SendViaMsg91Async(normalized, message.Body, cancellationToken);
            }

            return await SendViaAzureAsync(normalized, message.Body, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Managed SMS send failed for {Phone} via {Provider}.", normalized, ProviderName);
            return SmsSendResult.Failed(ex.Message);
        }
    }

    private async Task<SmsSendResult> SendViaAzureAsync(
        string toPhone, string body, CancellationToken cancellationToken)
    {
        var client = new AcsSms.SmsClient(EffectiveAzureConnStr!);
        var response = await client.SendAsync(
            from: settings.AzureFromPhoneNumber!.Trim(),
            to: toPhone,
            message: body,
            cancellationToken: cancellationToken);

        var result = response.Value;
        if (result.Successful)
        {
            logger.LogInformation(
                "Sent SMS to {Phone} via Azure Communication Services SMS (MessageId={MessageId}).",
                toPhone, result.MessageId);
            return SmsSendResult.Ok(result.MessageId);
        }

        var err = string.IsNullOrWhiteSpace(result.ErrorMessage)
            ? $"ACS SMS failed (HTTP {result.HttpStatusCode})."
            : result.ErrorMessage;
        logger.LogWarning("ACS SMS rejected for {Phone}: {Error}", toPhone, err);
        return SmsSendResult.Failed(err);
    }

    private async Task<SmsSendResult> SendViaFast2SmsAsync(
        string toPhone, string body, CancellationToken cancellationToken)
    {
        var digits = new string(toPhone.Where(char.IsDigit).ToArray());
        if (digits.Length > 10)
        {
            digits = digits[^10..];
        }

        using var req = new HttpRequestMessage(HttpMethod.Post, "https://www.fast2sms.com/dev/bulkV2")
        {
            Content = JsonContent.Create(new
            {
                route = "q",
                message = body,
                language = "english",
                numbers = digits
            })
        };
        req.Headers.TryAddWithoutValidation("authorization", settings.Fast2SmsApiKey!);

        using var res = await http.SendAsync(req, cancellationToken);
        if (res.IsSuccessStatusCode)
        {
            logger.LogInformation("Sent SMS to {Phone} via Fast2SMS.", toPhone);
            return SmsSendResult.Ok();
        }

        var detail = await res.Content.ReadAsStringAsync(cancellationToken);
        return SmsSendResult.Failed($"Fast2SMS HTTP {(int)res.StatusCode}: {detail}");
    }

    private async Task<SmsSendResult> SendViaMsg91Async(
        string toPhone, string body, CancellationToken cancellationToken)
    {
        var digits = new string(toPhone.Where(char.IsDigit).ToArray());
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://control.msg91.com/api/v5/flow/")
        {
            Content = JsonContent.Create(new
            {
                template_id = settings.Msg91TemplateId,
                sender = settings.Msg91SenderId ?? "KAPSON",
                short_url = "0",
                recipients = new[] { new { mobiles = digits, message = body } }
            })
        };
        req.Headers.TryAddWithoutValidation("authkey", settings.Msg91AuthKey!);

        using var res = await http.SendAsync(req, cancellationToken);
        if (res.IsSuccessStatusCode)
        {
            logger.LogInformation("Sent SMS to {Phone} via MSG91.", toPhone);
            return SmsSendResult.Ok();
        }

        var detail = await res.Content.ReadAsStringAsync(cancellationToken);
        return SmsSendResult.Failed($"MSG91 HTTP {(int)res.StatusCode}: {detail}");
    }

    public static string? NormalizePhone(string? raw, string defaultCountryCode = "+91")
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim();
        var hasPlus = trimmed.StartsWith('+');
        var digits = new string(trimmed.Where(char.IsDigit).ToArray());
        if (digits.Length < 10)
        {
            return null;
        }

        if (hasPlus)
        {
            return "+" + digits;
        }

        if (digits.Length == 10)
        {
            var cc = string.IsNullOrWhiteSpace(defaultCountryCode) ? "+91" : defaultCountryCode.Trim();
            if (!cc.StartsWith('+')) cc = "+" + cc;
            return cc + digits;
        }

        return "+" + digits;
    }
}
