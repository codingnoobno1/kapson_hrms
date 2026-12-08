using System.Net.Http.Json;
using Azure;
using AcsEmail = Azure.Communication.Email;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vispl.HRManagement.BM.ITF.Shared;

namespace Vispl.HRManagement.Mail.Shared;

/// <summary>
/// Dispatches rendered messages via Azure Communication Services Email when configured,
/// falling back to the local HTTP mail relay service.
/// </summary>
public sealed class MailServiceEmailSender(
    HttpClient http,
    IOptions<MailOptions> options,
    ILogger<MailServiceEmailSender> logger) : IEmailSender
{
    private readonly MailOptions settings = options.Value;

    private bool HasAzureEmail =>
        !string.IsNullOrWhiteSpace(settings.AzureCommunicationConnectionString) &&
        !string.IsNullOrWhiteSpace(settings.AzureSenderAddress);

    public bool IsConfigured =>
        settings.Enabled && (HasAzureEmail || !string.IsNullOrWhiteSpace(settings.SenderBaseUrl));

    public async Task<EmailSendResult> SendAsync(
        EmailMessage message, CancellationToken cancellationToken = default)
    {
        if (!IsConfigured)
        {
            return EmailSendResult.Failed("Mail is not configured.");
        }

        if (HasAzureEmail)
        {
            return await SendViaAzureAsync(message, cancellationToken);
        }

        return await SendViaRelayAsync(message, cancellationToken);
    }

    private async Task<EmailSendResult> SendViaAzureAsync(
        EmailMessage message, CancellationToken cancellationToken)
    {
        try
        {
            var client = new AcsEmail.EmailClient(settings.AzureCommunicationConnectionString!);
            var content = new AcsEmail.EmailContent(message.Subject)
            {
                PlainText = message.PlainTextBody,
                Html = message.HtmlBody
            };
            var recipients = new AcsEmail.EmailRecipients([new AcsEmail.EmailAddress(message.ToAddress, message.ToName)]);
            var email = new AcsEmail.EmailMessage(
                settings.AzureSenderAddress!, recipients, content);

            var operation = await client.SendAsync(WaitUntil.Completed, email, cancellationToken);
            var status = operation.HasValue ? operation.Value.Status : AcsEmail.EmailSendStatus.Running;

            if (status == AcsEmail.EmailSendStatus.Failed || status == AcsEmail.EmailSendStatus.Canceled)
            {
                logger.LogError(
                    "Azure Communication Services Email reported {Status} for {Recipient} (OperationId={OperationId}).",
                    status, message.ToAddress, operation.Id);
                return EmailSendResult.Failed($"Azure Email delivery {status}.");
            }

            logger.LogInformation(
                "Sent \"{Subject}\" to {Recipient} via Azure Communication Services Email (Status={Status}, OperationId={OperationId}).",
                message.Subject, message.ToAddress, status, operation.Id);

            return EmailSendResult.Ok();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception,
                "Azure Communication Services Email failed for {Recipient}.", message.ToAddress);
            return EmailSendResult.Failed(exception.Message);
        }
    }

    private async Task<EmailSendResult> SendViaRelayAsync(
        EmailMessage message, CancellationToken cancellationToken)
    {

        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Post, new Uri(new Uri(settings.SenderBaseUrl), "api/mail/v1/send"))
            {
                Content = JsonContent.Create(new
                {
                    to = message.ToAddress,
                    toName = message.ToName,
                    subject = message.Subject,
                    text = message.PlainTextBody,
                    html = message.HtmlBody
                })
            };

            if (!string.IsNullOrWhiteSpace(settings.ApiKey))
            {
                request.Headers.TryAddWithoutValidation("X-Mail-Key", settings.ApiKey);
            }

            using var response = await http.SendAsync(request, cancellationToken);

            if (response.IsSuccessStatusCode)
            {
                logger.LogInformation(
                    "Handed \"{Subject}\" for {Recipient} to the mail sender.",
                    message.Subject, message.ToAddress);

                return EmailSendResult.Ok();
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            logger.LogError(
                "The mail sender refused \"{Subject}\" for {Recipient}: {Status} {Body}",
                message.Subject, message.ToAddress, (int)response.StatusCode, body);

            return EmailSendResult.Failed($"The mail sender answered {(int)response.StatusCode}.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Never rethrown. Every send here is a side effect of something that already
            // succeeded, and losing that because a mail service was down is the wrong trade.
            logger.LogError(exception,
                "Could not reach the mail sender at {BaseUrl}.", settings.SenderBaseUrl);

            return EmailSendResult.Failed(exception.Message);
        }
    }
}
