namespace Vispl.HRManagement.PortalApi;

/// <summary>
/// Restricts the API to the schema in Database/HrManagemtDb_CreateNew29062026NEW.sql: any missing, extra or
/// altered table or column stops startup. schema-manifest.txt was exported from a database built by that script.
/// </summary>
public sealed class SchemaGuard(Db db)
{
    private const string LiveSchemaSql = """
        SELECT CONCAT(s.name, '.', t.name, '|', c.name, '|', ty.name, '|', c.max_length, '|', c.precision, '|', c.scale, '|', c.is_nullable) AS line
        FROM sys.tables t
        JOIN sys.schemas s ON s.schema_id = t.schema_id
        JOIN sys.columns c ON c.object_id = t.object_id
        JOIN sys.types ty ON ty.user_type_id = c.user_type_id
        WHERE t.is_ms_shipped = 0
        """;

    public async Task<SchemaReport> CheckAsync()
    {
        await using var stream = typeof(SchemaGuard).Assembly.GetManifestResourceStream("schema-manifest.txt")!;
        using var reader = new StreamReader(stream);
        var expected = (await reader.ReadToEndAsync())
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.Ordinal);

        await using var connection = await db.OpenAsync();
        var actual = (await Db.QueryAsync(connection, null, LiveSchemaSql))
            .Select(row => (string)row["line"]!)
            .ToHashSet(StringComparer.Ordinal);

        return new SchemaReport(
            connection.Database,
            expected.Select(line => line.Split('|')[0]).Distinct().Count(),
            expected.Count,
            expected.Except(actual).Order().ToList(),
            actual.Except(expected).Order().ToList());
    }
}

public sealed record SchemaReport(
    string Database, int ExpectedTables, int ExpectedColumns, IReadOnlyList<string> Missing, IReadOnlyList<string> Unexpected)
{
    public bool Matches => Missing.Count == 0 && Unexpected.Count == 0;
}
