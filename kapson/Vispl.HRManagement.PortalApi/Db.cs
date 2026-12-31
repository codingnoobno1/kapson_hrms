using System.Data;
using Microsoft.Data.SqlClient;

namespace Vispl.HRManagement.PortalApi;

/// <summary>A request the caller can fix; the message is shown to the user.</summary>
public sealed class ApiException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}

/// <summary>Thin parameterised SQL access. Contains no DDL: the schema belongs to the SQL script.</summary>
public sealed class Db(IConfiguration configuration)
{
    private readonly string _connectionString = configuration.GetConnectionString("HrManagement")
        ?? throw new InvalidOperationException("ConnectionStrings:HrManagement is not configured.");

    public async Task<SqlConnection> OpenAsync()
    {
        var connection = new SqlConnection(_connectionString);
        try
        {
            await connection.OpenAsync();
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    public async Task<List<Dictionary<string, object?>>> QueryAsync(string sql, params (string Name, object? Value)[] args)
    {
        await using var connection = await OpenAsync();
        return await QueryAsync(connection, null, sql, args);
    }

    public async Task<int> ExecuteAsync(string sql, params (string Name, object? Value)[] args)
    {
        await using var connection = await OpenAsync();
        return await ExecuteAsync(connection, null, sql, args);
    }

    public async Task<T> InTransactionAsync<T>(Func<SqlConnection, SqlTransaction, Task<T>> work)
    {
        await using var connection = await OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable);
        var result = await work(connection, transaction);
        await transaction.CommitAsync();
        return result;
    }

    public static async Task<List<Dictionary<string, object?>>> QueryAsync(
        SqlConnection connection, SqlTransaction? transaction, string sql, params (string Name, object? Value)[] args)
    {
        await using var command = Create(connection, transaction, sql, args);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<Dictionary<string, object?>>();
        while (await reader.ReadAsync())
        {
            var row = new Dictionary<string, object?>(reader.FieldCount);
            for (var i = 0; i < reader.FieldCount; i++)
            {
                row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            }
            rows.Add(row);
        }
        return rows;
    }

    public static async Task<int> ExecuteAsync(
        SqlConnection connection, SqlTransaction? transaction, string sql, params (string Name, object? Value)[] args)
    {
        await using var command = Create(connection, transaction, sql, args);
        return await command.ExecuteNonQueryAsync();
    }

    public static async Task<object?> ScalarAsync(
        SqlConnection connection, SqlTransaction? transaction, string sql, params (string Name, object? Value)[] args)
    {
        await using var command = Create(connection, transaction, sql, args);
        var value = await command.ExecuteScalarAsync();
        return value is DBNull ? null : value;
    }

    private static SqlCommand Create(
        SqlConnection connection, SqlTransaction? transaction, string sql, (string Name, object? Value)[] args)
    {
        var command = new SqlCommand(sql, connection, transaction);
        foreach (var (name, value) in args)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }
        return command;
    }
}
