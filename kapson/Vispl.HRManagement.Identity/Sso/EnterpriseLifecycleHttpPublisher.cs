using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vispl.HRManagement.BM.ITF.Admin;
using Vispl.HRManagement.Contracts.Admin;

namespace Vispl.HRManagement.Identity.Sso;

/// <summary>
/// Publishes HRMS workforce lifecycle events (Hire, Store Transfer, Termination) back to
/// Kapson Enterprise Identity using OAuth 2.0 client_credentials RS256 M2M tokens.
/// Automatically a no-op when EnterpriseSso:Enabled = false (Standalone VISPL HRMS).
/// </summary>
public sealed class EnterpriseLifecycleHttpPublisher(
    HttpClient httpClient,
    IOptions<EnterpriseSsoOptions> ssoOptions,
    ILogger<EnterpriseLifecycleHttpPublisher> logger) : IEnterpriseLifecyclePublisher
{
    private readonly EnterpriseSsoOptions _options = ssoOptions.Value;

    public async Task PublishAsync(EnterpriseLifecycleEventDto lifecycleEvent, CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled ||
            string.IsNullOrWhiteSpace(_options.Authority) ||
            string.IsNullOrWhiteSpace(_options.ClientId) ||
            string.IsNullOrWhiteSpace(_options.ClientSecret))
        {
            return;
        }

        try
        {
            var authority = _options.Authority.Trim().TrimEnd('/');
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(10));

            // 1. Acquire short-lived RS256 M2M token from Kapson Enterprise IdP
            using var tokenBody = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = _options.ClientId,
                ["client_secret"] = _options.ClientSecret,
                ["scope"] = "hrms.lifecycle.write"
            });

            using var tokenResp = await httpClient.PostAsync($"{authority}/connect/token", tokenBody, timeoutCts.Token);
            if (!tokenResp.IsSuccessStatusCode)
            {
                logger.LogWarning("Could not obtain M2M token for lifecycle event {EventType} ({EmpNo}): HTTP {Status}.",
                    lifecycleEvent.EventType, lifecycleEvent.EmployeeNumber, (int)tokenResp.StatusCode);
                return;
            }

            using var tokenDoc = await JsonDocument.ParseAsync(
                await tokenResp.Content.ReadAsStreamAsync(timeoutCts.Token), cancellationToken: timeoutCts.Token);
            var accessToken = tokenDoc.RootElement.TryGetProperty("access_token", out var tokEl) ? tokEl.GetString() : null;
            if (string.IsNullOrWhiteSpace(accessToken))
            {
                return;
            }

            // 2. Push idempotent lifecycle event to Kapson Enterprise Identity Inbox
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{authority}/api/internal/v1/identity/lifecycle")
            {
                Content = JsonContent.Create(lifecycleEvent)
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            req.Headers.TryAddWithoutValidation("X-Correlation-ID", $"hrms-life-{Guid.NewGuid().ToString("N")[..12]}");

            using var pushResp = await httpClient.SendAsync(req, timeoutCts.Token);
            if (!pushResp.IsSuccessStatusCode)
            {
                logger.LogWarning("Kapson lifecycle inbox returned HTTP {Status} for {EventType} ({EmpNo}).",
                    (int)pushResp.StatusCode, lifecycleEvent.EventType, lifecycleEvent.EmployeeNumber);
            }
            else
            {
                logger.LogInformation("Published HRMS lifecycle event {EventType} for {EmpNo} (key={Key}) to Kapson Enterprise Identity.",
                    lifecycleEvent.EventType, lifecycleEvent.EmployeeNumber, lifecycleEvent.IdempotencyKey);
            }
        }
        catch (Exception ex)
        {
            // Fault isolation: never fail HR employee save/hire/exit when Kapson is temporarily offline
            logger.LogWarning(ex, "Could not publish HRMS lifecycle event {EventType} for {EmpNo} to Enterprise Identity.",
                lifecycleEvent.EventType, lifecycleEvent.EmployeeNumber);
        }
    }
}
