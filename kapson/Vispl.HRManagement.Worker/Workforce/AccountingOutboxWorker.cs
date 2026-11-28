using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Vispl.HRManagement.BM.ITF.Admin;
using Vispl.HRManagement.Contracts.Shared;

namespace Vispl.HRManagement.Worker.Workforce;

/// <summary>
/// Drains pending double-entry payroll and loan journals from [integration].[AccountingOutbox]
/// to VISPL FinSys in chronological order with exponential backoff retry and SQL sp_getapplock coordination.
/// Silent no-op when running in Standalone VISPL HRMS mode (transport disabled).
/// </summary>
public sealed class AccountingOutboxWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<AccountingOutboxWorker> logger,
    IDistributedWorkerLock? distributedLock = null,
    IConfiguration? configuration = null) : BackgroundService
{
    public const string LockName = "vispl.hr.worker.accounting-outbox";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (configuration?.GetValue("Workers:Enabled", true) == false)
        {
            logger.LogInformation("AccountingOutboxWorker disabled via Workers:Enabled=false.");
            return;
        }

        // Brief startup grace period so DB initializers complete first
        try { await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken); }
        catch (OperationCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                IAsyncDisposable? lease = null;
                if (distributedLock is not null)
                {
                    lease = await distributedLock.TryAcquireAsync(LockName, stoppingToken);
                    if (lease is null)
                    {
                        logger.LogDebug("AccountingOutboxWorker skipped cycle; lock '{LockName}' held by another node.", LockName);
                        await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
                        continue;
                    }
                }

                await using var _ = lease;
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
