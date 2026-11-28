using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Vispl.HRManagement.Contracts.Shared;

namespace Vispl.HRManagement.DL.Shared;

/// <summary>
/// Multi-instance distributed lock backed by SQL Server sp_getapplock (Session-scoped, LockTimeout=0).
/// Automatically releases on disposal or connection drop, ensuring zero duplicate worker sweeps
/// across horizontally scaled Azure App Service, VMSS, or Kubernetes replicas.
/// </summary>
public sealed class SqlDistributedWorkerLock(
    IConfiguration configuration,
    ILogger<SqlDistributedWorkerLock> logger) : IDistributedWorkerLock
{
    public async Task<IAsyncDisposable?> TryAcquireAsync(string lockName, CancellationToken cancellationToken = default)
    {
        var connStr = configuration.GetConnectionString("HrManagement");
        if (string.IsNullOrWhiteSpace(connStr))
        {
            return NoOpLease.Instance;
        }

        SqlConnection? connection = null;
        try
        {
            connection = new SqlConnection(connStr);
            await connection.OpenAsync(cancellationToken);

            await using var cmd = connection.CreateCommand();
            cmd.CommandText = "sp_getapplock";
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add(new SqlParameter("@Resource", SqlDbType.NVarChar, 255) { Value = lockName });
            cmd.Parameters.Add(new SqlParameter("@LockMode", SqlDbType.NVarChar, 32) { Value = "Exclusive" });
            cmd.Parameters.Add(new SqlParameter("@LockOwner", SqlDbType.NVarChar, 32) { Value = "Session" });
            cmd.Parameters.Add(new SqlParameter("@LockTimeout", SqlDbType.Int) { Value = 0 });
            var returnParam = cmd.Parameters.Add(new SqlParameter("@ReturnValue", SqlDbType.Int)
            {
                Direction = ParameterDirection.ReturnValue
            });

            await cmd.ExecuteNonQueryAsync(cancellationToken);
            var rc = returnParam.Value is int code ? code : -999;
            if (rc >= 0)
            {
                return new SqlAppLockLease(connection, lockName, logger);
            }

            await connection.DisposeAsync();
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not acquire distributed SQL lock '{LockName}'; skipping cycle.", lockName);
            if (connection is not null)
            {
                await connection.DisposeAsync();
            }
            return null;
        }
    }

    private sealed class NoOpLease : IAsyncDisposable
    {
        public static readonly NoOpLease Instance = new();
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class SqlAppLockLease(
        SqlConnection connection,
        string lockName,
        ILogger logger) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                if (connection.State == ConnectionState.Open)
                {
                    await using var cmd = connection.CreateCommand();
                    cmd.CommandText = "sp_releaseapplock";
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.Add(new SqlParameter("@Resource", SqlDbType.NVarChar, 255) { Value = lockName });
                    cmd.Parameters.Add(new SqlParameter("@LockOwner", SqlDbType.NVarChar, 32) { Value = "Session" });
                    await cmd.ExecuteNonQueryAsync();
                }
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Error releasing distributed SQL lock '{LockName}' (session close releases automatically).", lockName);
            }
            finally
            {
                await connection.DisposeAsync();
            }
        }
    }
}
