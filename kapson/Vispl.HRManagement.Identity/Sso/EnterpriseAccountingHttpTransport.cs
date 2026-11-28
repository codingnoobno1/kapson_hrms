using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vispl.HRManagement.BM.ITF.Admin;
using Vispl.HRManagement.Contracts.Admin;

namespace Vispl.HRManagement.Identity.Sso;

/// <summary>
/// Server-to-server RS256 M2M transport delivering balanced HRMS accounting journals
/// from integration.AccountingOutbox to VISPL FinSys (/api/finsys/v1/journals).
/// Strictly disabled (no-op) when EnterpriseSso:Enabled = false (Standalone VISPL HRMS).
/// </summary>
public sealed class EnterpriseAccountingHttpTransport(
    HttpClient httpClient,
    IOptions<EnterpriseSsoOptions> ssoOptions,
    ILogger<EnterpriseAccountingHttpTransport> logger) : IAccountingJournalTransport
{
    private readonly EnterpriseSsoOptions _options = ssoOptions.Value;

    public bool IsEnabled =>
        _options.Enabled &&
        !string.IsNullOrWhiteSpace(_options.Authority) &&
        !string.IsNullOrWhiteSpace(_options.ClientId) &&
        !string.IsNullOrWhiteSpace(_options.ClientSecret);

    public async Task<JournalSubmissionReceipt> SubmitAsync(
        JournalBatchEnvelope envelope,
        CancellationToken cancellationToken = default)
    {
        if (!IsEnabled)
        {
            return new JournalSubmissionReceipt(
                envelope.IdempotencyKey,
                "Disabled",
                null,
                0m,
                0m,
                DateTimeOffset.UtcNow,
                ["Enterprise FinSys transport is disabled in Standalone HRMS mode."]);
        }

        var authority = _options.Authority!.Trim().TrimEnd('/');
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(15));

        // 1. Obtain short-lived RS256 M2M access token with scope finsys.journals.write
        using var tokenBody = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = _options.ClientId!,
            ["client_secret"] = _options.ClientSecret!,
            ["scope"] = "finsys.journals.write"
        });

        using var tokenResp = await httpClient.PostAsync($"{authority}/connect/token", tokenBody, timeoutCts.Token);
        if (!tokenResp.IsSuccessStatusCode)
        {
            var err = $"Could not obtain FinSys M2M token: HTTP {(int)tokenResp.StatusCode}.";
            logger.LogWarning("{Error} for journal {Key}.", err, envelope.IdempotencyKey);
            return new JournalSubmissionReceipt(envelope.IdempotencyKey, "TransientError", null, 0m, 0m, DateTimeOffset.UtcNow, [err]);
        }

        using var tokenDoc = await JsonDocument.ParseAsync(
            await tokenResp.Content.ReadAsStreamAsync(timeoutCts.Token), cancellationToken: timeoutCts.Token);
        var accessToken = tokenDoc.RootElement.TryGetProperty("access_token", out var tokEl) ? tokEl.GetString() : null;
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            return new JournalSubmissionReceipt(envelope.IdempotencyKey, "TransientError", null, 0m, 0m, DateTimeOffset.UtcNow, ["Empty access_token from Enterprise IdP."]);
        }

        // 2. Submit balanced journal envelope to FinSys Idempotent Inbox
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{authority}/api/finsys/v1/journals")
        {
            Content = JsonContent.Create(envelope)
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        req.Headers.TryAddWithoutValidation("X-Correlation-ID", $"hrms-acc-{Guid.NewGuid().ToString("N")[..12]}");

        using var postResp = await httpClient.SendAsync(req, timeoutCts.Token);
        if (postResp.IsSuccessStatusCode || postResp.StatusCode == HttpStatusCode.UnprocessableEntity)
        {
            var receipt = await postResp.Content.ReadFromJsonAsync<JournalSubmissionReceipt>(cancellationToken: timeoutCts.Token);
            if (receipt is not null)
            {
                return receipt;
            }
        }

        var statusErr = $"FinSys journal receiver returned HTTP {(int)postResp.StatusCode}.";
        logger.LogWarning("{Error} for journal {Key}.", statusErr, envelope.IdempotencyKey);
        return new JournalSubmissionReceipt(envelope.IdempotencyKey, "TransientError", null, 0m, 0m, DateTimeOffset.UtcNow, [statusErr]);
    }
}
