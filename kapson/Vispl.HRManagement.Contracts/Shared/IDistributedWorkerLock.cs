namespace Vispl.HRManagement.Contracts.Shared;

/// <summary>
/// Coordinates background workers across multiple application instances (Azure App Service / AKS / VMSS)
/// using SQL Server sp_getapplock so scheduled sweeps and outbox drains never execute concurrently.
/// </summary>
public interface IDistributedWorkerLock
{
    /// <summary>
    /// Attempts to acquire a non-blocking exclusive distributed lock for <paramref name="lockName"/>.
    /// Returns an <see cref="IAsyncDisposable"/> lease if acquired, or <c>null</c> if another node holds it.
    /// </summary>
    Task<IAsyncDisposable?> TryAcquireAsync(string lockName, CancellationToken cancellationToken = default);
}
