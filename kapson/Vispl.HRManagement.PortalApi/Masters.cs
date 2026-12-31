using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace Vispl.HRManagement.PortalApi;

public sealed record SaveMasterRequest(
    JsonElement Id, string? Category, string? Name, string? Code, string? Description, string? MetadataJson, bool IsActive = true);

public sealed record SaveDesignationRequest(
    string? Id, string? Name, string? Code, string? GradeCode, string? DepartmentCode, string? Description, bool IsActive = true);

/// <summary>Maps the portal's master screens onto the script's own lookup tables.</summary>
public sealed class Masters(Db db)
{
    private enum Kind { Text, Integer, Number }

    private sealed record Extra(string Key, string Column, string Label, Kind Kind, int MaxLength = 0, bool Required = true);

    // Table and column names below are constants and never come from the request, so composing SQL with them is safe.
    private sealed record Map(
        string Category, string Table, string Key, string NameColumn, int NameLength, string CodeColumn, int CodeLength,
        bool Identity, int DescriptionLength, string Order, params Extra[] Extras);

    private static readonly Map[] Maps =
    [
        new("Department", "dbo.Department", "DepartmentNo", "DepartmentName", 100, "DepartmentShortName", 10, true, 0, "DisplayOrder",
            new("subDeptName", "SubDepartmentName", "Sub department name", Kind.Text, 100, false),
            new("subDeptShort", "SubDepartmentShortName", "Sub department short name", Kind.Text, 10, false),
            new("hodCode", "HODCode", "HOD code", Kind.Text, 20, false)),
        new("Gender", "dbo.Gender", "GenderNo", "GenderName", 30, "GenderCode", 3, false, 200, "DisplayOrder"),
        new("Qualification", "dbo.Qualification", "QualificationNo", "QualificationName", 80, "Code", 20, false, 200, "DisplayOrder",
            new Extra("educationLevelNo", "EducationLevelNo", "Education level", Kind.Integer)),
        new("Skill", "dbo.Skills", "SkillNo", "SkillName", 80, "Code", 20, false, 200, "SkillName",
            new Extra("skillCategory", "Category", "Skill category", Kind.Text, 40)),
        new("Location", "dbo.City", "CityNo", "CityName", 80, "CityCode", 4, false, 200, "CityName",
            new Extra("stateNo", "StateNo", "State", Kind.Integer)),
        new("Grade", "dbo.Grade", "GradeNo", "GradeName", 40, "GradeShortName", 10, true, 0, "GradeName",
            new("minBasicSalary", "MinBasicSalary", "Minimum basic salary", Kind.Number),
            new("maxBasicSalary", "MaxBasicSalary", "Maximum basic salary", Kind.Number)),
        new("LeaveType", "dbo.LeaveType", "LeaveTypeNo", "LeaveName", 60, "LeaveCode", 5, true, 300, "LeaveName",
            new Extra("daysAllowedPerYear", "DaysAllowedPerYear", "Days allowed per year", Kind.Number))
    ];

    public async Task<List<object>> ListAsync(string? category, bool includeInactive)
    {
        var result = new List<object>();
        await using var connection = await db.OpenAsync();
        foreach (var map in Maps.Where(m => string.IsNullOrWhiteSpace(category) || Same(m.Category, category)))
        {
            var isDepartment = map.Category == "Department";
            var extras = string.Concat(map.Extras.Select(e => $", t.{e.Column} AS [{e.Key}]"));
            var rows = await Db.QueryAsync(connection, null, $"""
                SELECT t.{map.Key} AS id, t.{map.NameColumn} AS name, RTRIM(t.{map.CodeColumn}) AS code,
                       {(map.DescriptionLength > 0 ? "t.Description" : "CAST(NULL AS nvarchar(1))")} AS description, t.Status AS status{extras}
                       {(isDepartment ? ", h.EmployeeCode AS deptHead" : "")}
                FROM {map.Table} t {(isDepartment ? "LEFT JOIN dbo.Employee h ON h.EmployeeNo = t.DepartmentHeadNo" : "")}
                {(includeInactive ? "" : "WHERE t.Status = 1")}
                ORDER BY t.{map.Order}, t.{map.Key}
                """);

            result.AddRange(rows.Select((row, index) => (object)new
            {
                id = $"{map.Category}-{row["id"]}",
                category = map.Category,
                name = row["name"],
                code = row["code"],
                description = row["description"],
                isActive = System.Convert.ToInt32(row["status"]) == 1,
                sortOrder = index + 1,
                metadataJson = JsonSerializer.Serialize(row.Skip(5).Where(x => x.Value is not null).ToDictionary(x => x.Key, x => x.Value))
            }));
        }
        return result;
    }

    public async Task<object> LookupsAsync() => new
    {
        educationLevels = await db.QueryAsync("SELECT EducationLevelNo AS value, LevelName AS label FROM dbo.EducationLevel WHERE Status = 1 ORDER BY EducationLevelNo"),
        states = await db.QueryAsync("SELECT StateNo AS value, StateName AS label FROM dbo.State WHERE Status = 1 ORDER BY StateName")
    };

    public async Task<object> SaveAsync(SaveMasterRequest request)
    {
        var map = Maps.FirstOrDefault(m => Same(m.Category, request.Category ?? ""))
            ?? throw new ApiException(400, "Unknown master category.");
        var id = request.Id.ValueKind == JsonValueKind.String ? ParseId(request.Id.GetString()!, map) : (long?)null;
        var name = Text(request.Name, "Name", map.NameLength, true);
        var code = Text(request.Code, "Code", map.CodeLength, true)!.ToUpperInvariant();

        var values = new List<(string Column, object? Value)> { (map.NameColumn, name), ("Status", request.IsActive ? 1 : 0) };
        if (map.DescriptionLength > 0)
        {
            values.Add(("Description", Text(request.Description, "Description", map.DescriptionLength, false)));
        }

        var metadata = ParseMetadata(request.MetadataJson);
        values.AddRange(map.Extras.Select(e => (e.Column, Convert(e, metadata.GetValueOrDefault(e.Key)))));
        if (map.Category == "Grade" &&
            (decimal)values.Single(v => v.Column == "MaxBasicSalary").Value! < (decimal)values.Single(v => v.Column == "MinBasicSalary").Value!)
        {
            throw new ApiException(400, "Maximum basic salary cannot be less than the minimum.");
        }

        return await db.InTransactionAsync<object>(async (connection, transaction) =>
        {
            if (map.Category == "Department")
            {
                values.Add(("DepartmentHeadNo", await HeadAsync(connection, transaction, metadata.GetValueOrDefault("deptHead"))));
            }

            if (id is not null)
            {
                // Codes are fixed once created, matching the portal's read-only code box.
                var set = string.Join(", ", values.Select((v, i) => $"{v.Column} = @p{i}"));
                var updated = await Db.ExecuteAsync(connection, transaction,
                    $"UPDATE {map.Table} SET {set} WHERE {map.Key} = @id", [.. Parameters(values), ("@id", id)]);
                return updated == 0 ? throw new ApiException(404, "Record not found.") : new { id = $"{map.Category}-{id}" };
            }

            if (await Db.ScalarAsync(connection, transaction, $"SELECT TOP 1 1 FROM {map.Table} WHERE {map.CodeColumn} = @code", ("@code", code)) is not null)
            {
                throw new ApiException(409, $"Code {code} is already in use.");
            }

            values.Add((map.CodeColumn, code));
            if (!map.Identity)
            {
                values.Add((map.Key, await Db.ScalarAsync(connection, transaction,
                    $"SELECT CAST(ISNULL(MAX({map.Key}), 0) + 1 AS int) FROM {map.Table} WITH (UPDLOCK, HOLDLOCK)")));
            }

            var newId = await Db.ScalarAsync(connection, transaction, $"""
                INSERT INTO {map.Table} ({string.Join(", ", values.Select(v => v.Column))})
                VALUES ({string.Join(", ", values.Select((_, i) => $"@p{i}"))});
                SELECT CAST(SCOPE_IDENTITY() AS int);
                """, Parameters(values));
            return new { id = $"{map.Category}-{(map.Identity ? newId : values[^1].Value)}" };
        });
    }

    public async Task DeleteAsync(string id)
    {
        var map = Maps.FirstOrDefault(m => id.StartsWith(m.Category + "-", StringComparison.Ordinal))
            ?? throw new ApiException(404, "Record not found.");
        var key = ParseId(id, map);
        await db.InTransactionAsync(async (connection, transaction) =>
        {
            // The script cascades department deletes into dbo.SubDepartment, so refuse instead of losing rows silently.
            if (map.Category == "Department" && await Db.ScalarAsync(connection, transaction,
                    "SELECT TOP 1 1 FROM dbo.SubDepartment WHERE DepartmentNo = @id", ("@id", key)) is not null)
            {
                throw new ApiException(409, "This department has sub departments and cannot be deleted.");
            }
            var deleted = await Db.ExecuteAsync(connection, transaction, $"DELETE FROM {map.Table} WHERE {map.Key} = @id", ("@id", key));
            return deleted == 0 ? throw new ApiException(404, "Record not found.") : deleted;
        });
    }

    public Task<List<Dictionary<string, object?>>> DesignationsAsync() => db.QueryAsync("""
        SELECT CAST(d.DesignationNo AS varchar(12)) AS id, d.DesignationName AS name, d.Code AS code, d.Description AS description,
               g.GradeShortName AS gradeCode, g.GradeName AS gradeName,
               p.DepartmentShortName AS departmentCode, p.DepartmentName AS departmentName,
               CAST(d.Status AS bit) AS isActive
        FROM dbo.Designation d
        LEFT JOIN dbo.Grade g ON g.GradeNo = d.GradeNo
        LEFT JOIN dbo.Department p ON p.DepartmentNo = d.DepartmentNo
        ORDER BY d.DisplayOrder, d.DesignationName
        """);

    public Task<object> SaveDesignationAsync(SaveDesignationRequest request)
    {
        var name = Text(request.Name, "Name", 100, true);
        var code = Text(request.Code, "Code", 10, true)!.ToUpperInvariant();
        var description = Text(request.Description, "Description", 300, false);
        int? id = string.IsNullOrEmpty(request.Id) ? null
            : int.TryParse(request.Id, out var parsed) ? parsed : throw new ApiException(404, "Record not found.");

        return db.InTransactionAsync<object>(async (connection, transaction) =>
        {
            var grade = await Db.ScalarAsync(connection, transaction,
                "SELECT TOP 1 GradeNo FROM dbo.Grade WHERE GradeShortName = @code ORDER BY GradeNo", ("@code", request.GradeCode ?? ""))
                ?? throw new ApiException(400, "Select a valid grade.");
            var department = await Db.ScalarAsync(connection, transaction,
                "SELECT DepartmentNo FROM dbo.Department WHERE DepartmentShortName = @code", ("@code", request.DepartmentCode ?? ""))
                ?? throw new ApiException(400, "Select a valid department.");
            (string, object?)[] args =
            [
                ("@name", name), ("@code", code), ("@grade", grade), ("@department", department),
                ("@description", description), ("@status", request.IsActive ? 1 : 0), ("@id", id)
            ];

            if (id is null)
            {
                return new
                {
                    id = await Db.ScalarAsync(connection, transaction, """
                        INSERT INTO dbo.Designation (DesignationName, Code, GradeNo, DepartmentNo, Description, Status)
                        VALUES (@name, @code, @grade, @department, @description, @status);
                        SELECT CAST(SCOPE_IDENTITY() AS varchar(12));
                        """, args)
                };
            }

            var updated = await Db.ExecuteAsync(connection, transaction, """
                UPDATE dbo.Designation
                SET DesignationName = @name, Code = @code, GradeNo = @grade, DepartmentNo = @department,
                    Description = @description, Status = @status, UpdatedAt = GETDATE()
                WHERE DesignationNo = @id
                """, args);
            return updated == 0 ? throw new ApiException(404, "Record not found.") : new { id = request.Id };
        });
    }

    public async Task DeleteDesignationAsync(int id)
    {
        if (await db.ExecuteAsync("DELETE FROM dbo.Designation WHERE DesignationNo = @id", ("@id", id)) == 0)
        {
            throw new ApiException(404, "Record not found.");
        }
    }

    private static async Task<object?> HeadAsync(SqlConnection connection, SqlTransaction transaction, string? employeeCode) =>
        string.IsNullOrWhiteSpace(employeeCode)
            ? null
            : await Db.ScalarAsync(connection, transaction, "SELECT EmployeeNo FROM dbo.Employee WHERE EmployeeCode = @code", ("@code", employeeCode))
              ?? throw new ApiException(400, "Department head not found.");

    private static (string, object?)[] Parameters(IEnumerable<(string Column, object? Value)> values) =>
        values.Select((v, i) => ($"@p{i}", v.Value)).ToArray();

    private static long ParseId(string id, Map map) =>
        id.StartsWith(map.Category + "-", StringComparison.Ordinal) && long.TryParse(id[(map.Category.Length + 1)..], out var value)
            ? value
            : throw new ApiException(404, "Record not found.");

    private static Dictionary<string, string> ParseMetadata(string? json)
    {
        try
        {
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
            return document.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ToString());
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException)
        {
            throw new ApiException(400, "Invalid details.");
        }
    }

    private static object? Convert(Extra extra, string? raw)
    {
        var text = Text(raw, extra.Label, extra.MaxLength, extra.Required);
        return extra.Kind switch
        {
            Kind.Text => text,
            Kind.Integer when int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var whole) => whole,
            Kind.Number when decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) => number,
            _ => throw new ApiException(400, $"{extra.Label} is not valid.")
        };
    }

    private static string? Text(string? value, string label, int maxLength, bool required)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return required ? throw new ApiException(400, $"{label} is required.") : null;
        }
        return maxLength > 0 && text.Length > maxLength
            ? throw new ApiException(400, $"{label} can be at most {maxLength} characters.")
            : text;
    }

    private static bool Same(string a, string b) => string.Equals(a, b.Trim(), StringComparison.OrdinalIgnoreCase);
}
