using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Vispl.HRManagement.BM.ITF.Admin;

namespace Vispl.HRManagement.Worker.Workforce;

/// <summary>
/// Drains pending double-entry payroll and loan journals from [integration].[AccountingOutbox]
/// to VISPL FinSys in chronological order with exponential backoff retry.
/// Silent no-op when running in Standalone VISPL HRMS mode (transport disabled).
/// </summary>
public sealed class AccountingOutboxWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<AccountingOutboxWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Brief startup grace period so DB initializers complete first
        try { await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken); }
        catch (OperationCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var outbox = scope.ServiceProvider.GetRequiredService<IAccountingOutboxService>();
                var result = await outbox.DispatchPendingAsync(tenantKey: null, stoppingToken);
                if (result.Attempted > 0)
                {
                    logger.LogInformation(
                        "AccountingOutboxWorker dispatched {Attempted} batch(es): {Posted} posted, {Failed} failed.",
                        result.Attempted, result.Posted, result.Failed);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "AccountingOutboxWorker encountered a transient error; retrying next cycle.");
            }

            try { await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }
}
