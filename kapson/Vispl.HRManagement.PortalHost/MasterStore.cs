using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Vispl.HRManagement.Contracts.Admin;
using Vispl.HRManagement.DL.ITF.Admin;
using Vispl.HRManagement.PortalApi;
using Vispl.HRManagement.VO.Admin;
using C = Vispl.HRManagement.Contracts.Admin.MasterCategories;

namespace Vispl.HRManagement.PortalHost;

/// <summary>
/// Reads and writes the portal's master values in the script's own lookup tables. A value the tables cannot
/// hold is refused with a message; it is never dropped silently.
/// </summary>
public sealed class MasterStore(Db db) : IMasterOptionRepository
{
    private const long KeySpan = 10_000_000_000;

    /// <summary>A screen field kept in MetadataJson, with the SQL that shows it and the code that stores it.</summary>
    private sealed record Field(string Key, string Select, Func<Writer, string?, Task> Store);

    // Every table, column and SELECT fragment below is a constant; request values only ever travel as parameters.
    private sealed record Map(string Category, string Table, string Key, string Name, int NameLength, string? Code, int CodeLength)
    {
        public bool Identity { get; init; }
        public bool HasDescription { get; init; } = true;
        public int DescriptionLength { get; init; } = 200;
        public bool HasOrder { get; init; }
        public string From { get; init; } = "";
        public string Parent { get; init; } = "NULL";
        public string? Where { get; init; }
        public Func<string, string>? DeriveCode { get; init; }
        public Func<Writer, MasterOptionRecord, Task>? StoreParent { get; init; }
        public Func<Writer, long, MasterOptionRecord, Task>? AfterSave { get; init; }
        public string? OwnedRows { get; init; }
        public Field[] Fields { get; init; } = [];
    }

    private sealed class Writer(SqlConnection connection, SqlTransaction transaction)
    {
        public Dictionary<string, object?> Values { get; } = [];

        public Task<object?> ScalarAsync(string sql, params (string, object?)[] args) => Db.ScalarAsync(connection, transaction, sql, args);

        public Task<int> ExecuteAsync(string sql, params (string, object?)[] args) => Db.ExecuteAsync(connection, transaction, sql, args);

        public Task<List<Dictionary<string, object?>>> QueryAsync(string sql) => Db.QueryAsync(connection, transaction, sql);
    }

    private static readonly Map[] Maps =
    [
        new(C.Department, "dbo.Department", "DepartmentNo", "DepartmentName", 100, "DepartmentShortName", 10)
        {
            Identity = true, HasDescription = false, HasOrder = true,
            From = "LEFT JOIN dbo.Employee h ON h.EmployeeNo = t.DepartmentHeadNo",
            Fields =
            [
                Text("subDeptName", "SubDepartmentName", 100), Text("subDeptShort", "SubDepartmentShortName", 10),
                Employee("deptHead", "DepartmentHeadNo", "Department Head"), Text("hodCode", "HODCode", 20)
            ]
        },
        new(C.Department, "dbo.SubDepartment", "SubDepartmentNo", "SubDepartmentName", 100, "SubDepartmentCode", 10)
        {
            Identity = true, HasOrder = true, DescriptionLength = 300,
            From = "JOIN dbo.Department p ON p.DepartmentNo = t.DepartmentNo", Parent = "p.DepartmentShortName",
            StoreParent = (w, r) => LookupAsync(w, "DepartmentNo", "dbo.Department", "DepartmentShortName", r.ParentCode, "department")
        },
        new(C.Gender, "dbo.Gender", "GenderNo", "GenderName", 30, "GenderCode", 3) { HasOrder = true },
        new(C.EducationLevel, "dbo.EducationLevel", "EducationLevelNo", "LevelName", 60, "Code", 5),
        new(C.Qualification, "dbo.Qualification", "QualificationNo", "QualificationName", 80, "Code", 20)
        {
            HasOrder = true, From = "JOIN dbo.EducationLevel l ON l.EducationLevelNo = t.EducationLevelNo",
            Fields =
            [
                new("level", "CASE RTRIM(l.Code) WHEN 'HS' THEN 'School / Secondary' WHEN 'DIP' THEN 'Diploma' WHEN 'BACH' THEN 'Undergraduate' WHEN 'MAST' THEN 'Postgraduate' WHEN 'PHD' THEN 'Doctorate' ELSE l.LevelName END", StoreLevelAsync),
                Text("duration", "Duration", 20), Text("field", "Field", 40)
            ]
        },
        new(C.Religion, "dbo.Religion", "ReligionNo", "ReligionName", 50, "ReligionCode", 3),
        new(C.Nationality, "dbo.Nationality", "NationalityNo", "NationalityName", 60, "Code", 2),
        new(C.BloodGroup, "dbo.BloodGroup", "BloodGroupNo", "BloodGroup", 5, null, 0) { DeriveCode = BloodGroupCode },
        new(C.Occupation, "dbo.Occupation", "OccupationNo", "OccupationName", 60, "OccupationShortName", 3)
        {
            Fields =
            [
                // The script's starting rows use shorter labels than the screen's list.
                new("occCategory", "CASE t.Category WHEN 'Primary' THEN 'Primary (Agriculture, etc)' WHEN 'Business' THEN 'Business (Shopkeeper)' WHEN 'Public Sector' THEN 'Public Sector (Government)' WHEN 'Professional' THEN 'Professional (Doctor, Engineer, etc)' ELSE t.Category END",
                    (w, v) => { w.Values["Category"] = Limit(v, "Category", 40) ?? throw new ArgumentException("Category is required."); return Task.CompletedTask; })
            ]
        },
        new(C.Skill, "dbo.Skills", "SkillNo", "SkillName", 80, "Code", 20)
        {
            Parent = "t.Category",
            StoreParent = StoreSkillCategoryAsync
        },
        new(C.MaritalStatus, "dbo.MaritalStatus", "MaritalStatusNo", "MaritalStatus", 30, "StatusCode", 3)
        {
            Fields = [Number("defaultDependents", "DefaultDependents", "Default Dependents", 255, whole: true), YesNo("allowFamilyBenefits", "AllowFamilyBenefits")]
        },
        new(C.Relation, "dbo.Relation", "RelationNo", "RelationName", 40, "RelationCode", 3),
        new(C.LeavingReason, "dbo.LeavingReason", "LeavingReasonNo", "ReasonName", 100, "Code", 4) { Identity = true, HasOrder = true, DescriptionLength = 300 },
        new(C.Grade, "dbo.Grade", "GradeNo", "GradeName", 40, "GradeShortName", 10)
        {
            Identity = true, HasDescription = false, From = "LEFT JOIN dbo.State s ON s.StateNo = t.StateNo",
            Fields =
            [
                new("shortName", "t.GradeShortName", (w, v) => { w.Values["GradeShortName"] = Limit(v, "Grade Short Name", 10); return Task.CompletedTask; }),
                Number("minBasic", "MinBasicSalary", "Minimum Basic Salary", 9_999_999_999), Number("maxBasic", "MaxBasicSalary", "Maximum Basic Salary", 9_999_999_999),
                Number("fixedBasic", "FixedBasicSalary", "Fixed Basic Salary", 9_999_999_999, zeroIsNull: true),
                new("holidayBenefit", "CASE WHEN t.HolidayBenefit = 'No Benefit' THEN t.HolidayBenefit ELSE t.HolidayBenefit + ' Benefit' END",
                    (w, v) => { w.Values["HolidayBenefit"] = v is null or "No Benefit" ? "No Benefit" : v.Replace(" Benefit", ""); return Task.CompletedTask; }),
                Number("cancelBenefitLeaves", "LeavesToCancelBenefitOfAllowedLeaves", "No. Of Leaves To Cancel Benefit", int.MaxValue, whole: true),
                new("leaveAllowedMonth", "'0'", (_, v) => decimal.TryParse(v, NumberStyles.Number, CultureInfo.InvariantCulture, out var days) && days != 0
                    ? throw new ArgumentException("The database has no column for Leave Allowed (Per Month), so only 0 can be saved.") : Task.CompletedTask),
                new("allStates", "CASE WHEN t.StateNo IS NULL THEN 'true' ELSE 'false' END", (w, v) => { if (v == "true") w.Values["StateNo"] = null; return Task.CompletedTask; }),
                new("stateCodes", "s.StateCodeSystem", StoreGradeStateAsync)
            ]
        },
        Allowance(C.AllowanceType, "A"),
        Allowance(C.DeductionType, "D"),
        new(C.Division, "dbo.Division", "DivisionNo", "DivisionName", 100, "DivisionShortName", 5)
        {
            Identity = true, HasDescription = false,
            From = "LEFT JOIN dbo.City c ON c.CityNo = t.CityNo LEFT JOIN dbo.State s ON s.StateNo = t.StateNo LEFT JOIN dbo.Country o ON o.CountryNo = t.CountryNo LEFT JOIN dbo.Employee h ON h.EmployeeNo = t.InChargeHeadNo",
            Fields =
            [
                Text("officeLocation", "OfficeLocation", 200), Text("officeAddress", "OfficeAddress", 500),
                // State and country come first: a city name alone can be ambiguous.
                new("country", "o.CountryName", (w, v) => NamedAsync(w, "CountryNo", "dbo.Country", "CountryName", v, "Country")),
                new("state", "s.StateName", (w, v) => NamedAsync(w, "StateNo", "dbo.State", "StateName", v, "State", ("CountryNo", w.Values.GetValueOrDefault("CountryNo")))),
                new("city", "c.CityName", (w, v) => NamedAsync(w, "CityNo", "dbo.City", "CityName", v, "City", ("StateNo", w.Values.GetValueOrDefault("StateNo")))),
                Employee("inChargeHead", "InChargeHeadNo", "In Charge Head"), Text("inChargeCode", "InChargeCode", 20)
            ]
        },
        new(C.Country, "dbo.Country", "CountryNo", "CountryName", 100, "CountryCode", 5) { Identity = true, HasOrder = true, DescriptionLength = 500 },
        new(C.State, "dbo.State", "StateNo", "StateName", 80, "StateCodeSystem", 10)
        {
            From = "LEFT JOIN dbo.Country p ON p.CountryNo = t.CountryNo", Parent = "p.CountryCode",
            StoreParent = async (w, r) =>
            {
                w.Values["StateCodeDisplay"] = r.Code;
                if (r.ParentCode is null) w.Values["CountryNo"] = null;
                else await LookupAsync(w, "CountryNo", "dbo.Country", "CountryCode", r.ParentCode, "country");
            }
        },
        new(C.City, "dbo.City", "CityNo", "CityName", 80, "CityCode", 4)
        {
            From = "JOIN dbo.State p ON p.StateNo = t.StateNo", Parent = "p.StateCodeSystem", OwnedRows = "dbo.StateCityLink",
            StoreParent = (w, r) => r.ParentCode is null
                ? throw new ArgumentException("The database requires every city to belong to a state. Link it to another state instead.")
                : LookupAsync(w, "StateNo", "dbo.State", "StateCodeSystem", r.ParentCode, "state"),
            // The script keeps the same link twice: City.StateNo and StateCityLink.
            AfterSave = (w, id, _) => w.ExecuteAsync("""
                DELETE FROM dbo.StateCityLink WHERE CityNo = @id AND StateNo <> @state;
                IF NOT EXISTS (SELECT 1 FROM dbo.StateCityLink WHERE CityNo = @id) INSERT INTO dbo.StateCityLink (StateNo, CityNo) VALUES (@state, @id);
                """, ("@id", id), ("@state", w.Values["StateNo"]))
        },
        new(C.DocumentCategory, "dbo.Categories", "CategoryNo", "CategoryName", 100, "CategoryCode", 20)
        {
            Identity = true, DescriptionLength = 300,
            Fields = [new("subCategory", "NULL", (_, v) => v is null ? Task.CompletedTask : throw new ArgumentException("The database has no column for Sub Category, so document categories cannot be saved yet."))]
        }
    ];

    public async Task<IReadOnlyList<MasterOptionRecord>> GetAllAsync(string tenantKey, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.OpenAsync();
        var result = new List<MasterOptionRecord>();
        for (var index = 0; index < Maps.Length; index++)
        {
            result.AddRange(await ReadAsync(connection, null, index, tenantKey));
        }

        // Skills hold their category as text, so the category list is whatever the skills use.
        result.AddRange(result.Where(item => item.Category == C.Skill).Select(item => item.ParentCode!).Distinct(StringComparer.OrdinalIgnoreCase).Order()
            .Select((name, index) => new MasterOptionRecord
            {
                Id = Maps.Length * KeySpan + index + 1, TenantKey = tenantKey, Category = C.SkillCategory, Code = CodeOf(name), Name = name,
                SortOrder = index + 1, IsActive = true
            }).ToList());
        foreach (var skill in result.Where(item => item.Category == C.Skill))
        {
            skill.ParentCode = CodeOf(skill.ParentCode!);
        }
        return result;
    }

    public async Task<IReadOnlyList<MasterOptionRecord>> GetActiveAsync(string tenantKey, string category, CancellationToken cancellationToken = default) =>
        (await GetAllAsync(tenantKey, cancellationToken)).Where(item => item.IsActive && item.Category == category).ToList();

    public async Task<long> UpsertAsync(MasterOptionRecord option, CancellationToken cancellationToken = default)
    {
        var index = option.Id == 0 ? MapFor(option) : (int)(option.Id / KeySpan);
        var map = index >= 0 && index < Maps.Length ? Maps[index]
            : throw new InvalidOperationException($"The database has no table for {C.DisplayName(option.Category)}.");
        if (map.Category != option.Category && !(IsAllowance(map.Category) && IsAllowance(option.Category)))
        {
            throw new ArgumentException("A value cannot move to another master.");
        }

        return await Translate(() => db.InTransactionAsync(async (connection, transaction) =>
        {
            var writer = new Writer(connection, transaction);
            var key = option.Id % KeySpan;
            var current = option.Id == 0 ? null : (await ReadAsync(connection, transaction, index, option.TenantKey)).FirstOrDefault(item => item.Id == option.Id)
                ?? throw new InvalidOperationException("That record no longer exists.");

            writer.Values[map.Name] = Limit(option.Name, "Name", map.NameLength);
            writer.Values["Status"] = option.IsActive ? 1 : 0;
            if (map.HasDescription)
            {
                writer.Values["Description"] = Limit(option.Description, "Description", map.DescriptionLength);
            }

            if (map.HasOrder)
            {
                writer.Values["DisplayOrder"] = Math.Clamp(option.SortOrder, 1, map.Category == C.Gender || map.Category == C.LeavingReason ? 255 : short.MaxValue);
            }
            else if (current is not null && current.SortOrder != option.SortOrder)
            {
                throw new InvalidOperationException($"The database has no display order for {C.DisplayName(map.Category)}, so the order cannot be changed.");
            }

            if (map.Code is null)
            {
                var code = map.DeriveCode!(option.Name);
                if (current is null && option.Code != code && !IsAllowance(map.Category))
                {
                    throw new ArgumentException($"The database stores no separate code here. Use {code}.");
                }
            }
            else if (current is null)
            {
                writer.Values[map.Code] = map.Table == "dbo.SubDepartment"
                    ? Limit(option.Code[(option.ParentCode!.Length + 1)..], "Sub Department Short Name", map.CodeLength)
                    : Limit(option.Code, "Code", map.CodeLength);
            }

            if (map.StoreParent is not null)
            {
                await map.StoreParent(writer, option);
            }

            var metadata = Metadata(option.MetadataJson);
            foreach (var field in map.Fields)
            {
                await field.Store(writer, metadata.GetValueOrDefault(field.Key));
            }
            if (map.Category == C.Grade && (decimal)writer.Values["MaxBasicSalary"]! < (decimal)writer.Values["MinBasicSalary"]!)
            {
                throw new ArgumentException("Maximum Basic Salary cannot be less than Minimum Basic Salary.");
            }
            if (IsAllowance(map.Category))
            {
                writer.Values["AccountType"] = option.Category == C.DeductionType ? "D" : "A";
            }

            if (current is null)
            {
                await EnsureNewAsync(writer, map, option);
                if (!map.Identity)
                {
                    writer.Values[map.Key] = await writer.ScalarAsync($"SELECT CAST(ISNULL(MAX({map.Key}), 0) + 1 AS int) FROM {map.Table} WITH (UPDLOCK, HOLDLOCK)");
                }
                var inserted = await writer.ScalarAsync($"""
                    INSERT INTO {map.Table} ({string.Join(", ", writer.Values.Keys)}) VALUES ({string.Join(", ", writer.Values.Keys.Select(name => "@" + name))});
                    SELECT CAST(SCOPE_IDENTITY() AS bigint);
                    """, Arguments(writer));
                key = Convert.ToInt64(map.Identity ? inserted : writer.Values[map.Key], CultureInfo.InvariantCulture);
            }
            else
            {
                await writer.ExecuteAsync(
                    $"UPDATE {map.Table} SET {string.Join(", ", writer.Values.Keys.Select(name => $"{name} = @{name}"))} WHERE {map.Key} = @rowKey",
                    [.. Arguments(writer), ("@rowKey", key)]);
            }

            if (map.AfterSave is not null)
            {
                await map.AfterSave(writer, key, option);
            }
            return index * KeySpan + key;
        }));
    }

    /// <summary>Counts the rows of every table whose foreign key points at this value.</summary>
    public async Task<IReadOnlyList<(string Kind, int Count)>> GetUsageAsync(MasterOptionRecord option, CancellationToken cancellationToken = default)
    {
        var map = MapOf(option.Id);
        await using var connection = await db.OpenAsync();
        return await UsageAsync(connection, map.Table, option.Id % KeySpan, map.OwnedRows, "dbo.City", "dbo.State", "dbo.SubDepartment", "dbo.StateCityLink");
    }

    public Task DeleteAsync(string tenantKey, IReadOnlyCollection<long> ids, CancellationToken cancellationToken = default) =>
        Translate(() => db.InTransactionAsync(async (connection, transaction) =>
        {
            // Later maps hold children (sub-departments), so they go first.
            foreach (var id in ids.OrderByDescending(id => id))
            {
                var map = MapOf(id);
                if (map.OwnedRows is not null)
                {
                    await Db.ExecuteAsync(connection, transaction, $"DELETE FROM {map.OwnedRows} WHERE {map.Key} = @id", ("@id", id % KeySpan));
                }
                await Db.ExecuteAsync(connection, transaction, $"DELETE FROM {map.Table} WHERE {map.Key} = @id", ("@id", id % KeySpan));
            }
            return true;
        }));

    public static async Task<List<(string Kind, int Count)>> UsageAsync(SqlConnection connection, string table, long key, params string?[] ignore)
    {
        var references = await Db.QueryAsync(connection, null, """
            SELECT CONCAT(OBJECT_SCHEMA_NAME(k.parent_object_id), '.', OBJECT_NAME(k.parent_object_id)) AS tableName,
                   COL_NAME(k.parent_object_id, k.parent_column_id) AS columnName
            FROM sys.foreign_key_columns k WHERE k.referenced_object_id = OBJECT_ID(@table)
            """, ("@table", table));
        var usage = new List<(string, int)>();
        foreach (var group in references.GroupBy(row => (string)row["tableName"]!).Where(group => !ignore.Contains(group.Key)))
        {
            var filter = string.Join(" OR ", group.Select(row => $"[{row["columnName"]}] = @key"));
            var count = Convert.ToInt32(await Db.ScalarAsync(connection, null, $"SELECT COUNT(*) FROM {group.Key} WHERE {filter}", ("@key", key)), CultureInfo.InvariantCulture);
            if (count > 0)
            {
                usage.Add((Words(group.Key[(group.Key.IndexOf('.') + 1)..]), count));
            }
        }
        return usage;
    }

    /// <summary>Turns database rule violations into messages a person can act on.</summary>
    public static async Task<T> Translate<T>(Func<Task<T>> work)
    {
        try
        {
            return await work();
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            throw new InvalidOperationException("A record with this name or code already exists.", ex);
        }
        catch (SqlException ex) when (ex.Number is 547 && ex.Message.Contains("DELETE", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("This record is in use and cannot be deleted.", ex);
        }
        catch (SqlException ex) when (ex.Number is 547)
        {
            throw new InvalidOperationException("The database rules do not allow one of these values.", ex);
        }
        catch (SqlException ex) when (ex.Number is 220 or 8115 or 2628 or 8152)
        {
            throw new InvalidOperationException("One of these values is too large for the database.", ex);
        }
    }

    public static string? Limit(string? value, string label, int length)
    {
        var text = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        return text?.Length > length ? throw new ArgumentException($"{label} can be at most {length} characters in the database.") : text;
    }

    private static async Task<List<MasterOptionRecord>> ReadAsync(SqlConnection connection, SqlTransaction? transaction, int index, string tenantKey)
    {
        var map = Maps[index];
        var fields = string.Concat(map.Fields.Select(field => $", {field.Select} AS [{field.Key}]"));
        var rows = await Db.QueryAsync(connection, transaction, $"""
            SELECT t.{map.Key} AS _key, t.{map.Name} AS _name, {(map.Code is null ? "NULL" : $"RTRIM(t.{map.Code})")} AS _code, {map.Parent} AS _parent,
                   {(map.HasDescription ? "t.Description" : "NULL")} AS _description, t.Status AS _status, {(map.HasOrder ? "t.DisplayOrder" : $"t.{map.Key}")} AS _order{fields}
            FROM {map.Table} t {map.From} {(map.Where is null ? "" : "WHERE " + map.Where)}
            ORDER BY _order, _key
            """);
        return rows.Select(row =>
        {
            var name = (string)row["_name"]!;
            var code = map.Code is null ? map.DeriveCode!(name) : ((string)row["_code"]!).ToUpperInvariant();
            if (map.Category == C.Grade)
            {
                code = CodeOf(code); // The screens address "GR 1" as GR_1 and show the short name itself.
            }
            var parent = row["_parent"] as string;
            return new MasterOptionRecord
            {
                Id = index * KeySpan + Convert.ToInt64(row["_key"], CultureInfo.InvariantCulture),
                TenantKey = tenantKey, Category = map.Category, Name = name, ParentCode = parent,
                Code = map.Table == "dbo.SubDepartment" ? $"{parent}_{code}" : code,
                Description = row["_description"] as string,
                IsActive = Convert.ToInt32(row["_status"], CultureInfo.InvariantCulture) == 1,
                SortOrder = Convert.ToInt32(row["_order"], CultureInfo.InvariantCulture),
                MetadataJson = map.Fields.Length == 0 ? null : JsonSerializer.Serialize(map.Fields
                    .Where(field => row[field.Key] is not null)
                    .ToDictionary(field => field.Key, field => Convert.ToString(row[field.Key], CultureInfo.InvariantCulture)))
            };
        }).ToList();
    }

    private static async Task EnsureNewAsync(Writer writer, Map map, MasterOptionRecord option)
    {
        // dbo.Grade has no unique rule of its own, and several names are only unique by convention.
        if (map.Table is "dbo.Grade" && await writer.ScalarAsync(
                "SELECT TOP 1 1 FROM dbo.Grade WHERE GradeShortName = @code OR GradeName = @name",
                ("@code", writer.Values["GradeShortName"]), ("@name", option.Name)) is not null)
        {
            throw new InvalidOperationException("A grade with this name or short name already exists.");
        }
    }

    private static int MapFor(MasterOptionRecord option) => option is { Category: C.Department, ParentCode: not null }
        ? Array.FindIndex(Maps, map => map.Table == "dbo.SubDepartment")
        : Array.FindIndex(Maps, map => map.Category == option.Category);

    private static Map MapOf(long id) => id / KeySpan < Maps.Length ? Maps[id / KeySpan]
        : throw new InvalidOperationException("Skill categories come from the skills themselves and cannot be changed separately.");

    private static bool IsAllowance(string category) => category is C.AllowanceType or C.DeductionType;

    private static (string, object?)[] Arguments(Writer writer) => writer.Values.Select(pair => ("@" + pair.Key, pair.Value)).ToArray();

    private static Map Allowance(string category, string accountType) => new(category, "dbo.AllowanceDeduction", "AllowanceDeductionNo", "ADName", 80, null, 0)
    {
        Identity = true, HasDescription = false, HasOrder = true, Where = $"t.AccountType = '{accountType}'", DeriveCode = CodeOf,
        Fields =
        [
            new("accountType", "t.AccountType", (_, _) => Task.CompletedTask),
            Text("subType", "SubType", 40),
            new("roundingMode", "CASE t.RoundingMode WHEN 'Round to Next Number' THEN 'Rounding To Next Number' WHEN 'Ceiling' THEN 'Round Up' WHEN 'Floor' THEN 'Round Down' ELSE t.RoundingMode END",
                (w, v) =>
                {
                    w.Values["RoundingMode"] = v switch
                    {
                        null or "Normal Rounding" => "Normal Rounding", "Rounding To Next Number" => "Round to Next Number", "Round Up" => "Ceiling", "Round Down" => "Floor",
                        _ => throw new ArgumentException($"The database does not allow the rounding mode \"{v}\".")
                    };
                    return Task.CompletedTask;
                }),
            YesNo("applyMaxLimit", "ApplyMaxLimit"), YesNo("forPresentDays", "ForPresentDays")
        ]
    };

    private static Field Text(string key, string column, int length) =>
        new(key, "t." + column, (w, v) => { w.Values[column] = Limit(v, Words(column), length); return Task.CompletedTask; });

    private static Field YesNo(string key, string column) =>
        new(key, $"CASE t.{column} WHEN 1 THEN 'Yes' ELSE 'No' END", (w, v) => { w.Values[column] = v == "Yes" ? 1 : 0; return Task.CompletedTask; });

    private static Field Number(string key, string column, string label, decimal max, bool whole = false, bool zeroIsNull = false) =>
        new(key, "t." + column, (w, v) =>
        {
            var number = 0m;
            if (v is not null && (!decimal.TryParse(v, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number) || number > max || whole && number % 1 != 0))
            {
                throw new ArgumentException($"{label} is not valid.");
            }
            w.Values[column] = zeroIsNull && number == 0 ? null : number;
            return Task.CompletedTask;
        });

    private static Field Employee(string key, string column, string label) => new(key, "h.EmployeeCode", async (w, v) =>
        w.Values[column] = v is null ? null
            : await w.ScalarAsync("SELECT EmployeeNo FROM dbo.Employee WHERE EmployeeCode = @code", ("@code", v)) ?? throw new ArgumentException($"{label} was not found."));

    private static async Task LookupAsync(Writer w, string column, string table, string codeColumn, string? code, string label) =>
        w.Values[column] = await w.ScalarAsync($"SELECT {column} FROM {table} WHERE {codeColumn} = @code", ("@code", code)) ?? throw new ArgumentException($"Select a valid {label}.");

    /// <summary>The division screen takes places as typed text; the table wants a row from each master.</summary>
    private static async Task NamedAsync(Writer w, string column, string table, string nameColumn, string? name, string label, (string Column, object? Value) within = default)
    {
        w.Values[column] = null;
        if (name is null)
        {
            return;
        }
        var scope = within.Value is null ? "" : $" AND {within.Column} = @within";
        w.Values[column] = await w.ScalarAsync($"SELECT TOP 1 {column} FROM {table} WHERE {nameColumn} = @name{scope} ORDER BY {column}", ("@name", name), ("@within", within.Value))
            ?? throw new ArgumentException($"{label} \"{name}\" is not in the {label} master{(within.Value is null ? "" : " for the place selected above it")}. Add it there first.");
    }

    private static async Task StoreLevelAsync(Writer w, string? level)
    {
        var code = level switch
        {
            "School / Secondary" => "HS", "Diploma" => "DIP", "Undergraduate" => "BACH", "Postgraduate" => "MAST", "Doctorate" => "PHD", _ => ""
        };
        w.Values["EducationLevelNo"] = await w.ScalarAsync(
            "SELECT TOP 1 EducationLevelNo FROM dbo.EducationLevel WHERE Code = @code OR LevelName = @name", ("@code", code), ("@name", level))
            ?? throw new ArgumentException($"The Education Level master has no level for \"{level}\". Add it there first.");
    }

    private static async Task StoreGradeStateAsync(Writer w, string? codes)
    {
        if (w.Values.ContainsKey("StateNo"))
        {
            return; // Allocated to all states.
        }
        var states = (codes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
        if (states.Length > 1)
        {
            throw new ArgumentException("The database keeps one state per grade, or all states.");
        }
        if (states.Length == 0) w.Values["StateNo"] = null;
        else await LookupAsync(w, "StateNo", "dbo.State", "StateCodeSystem", states[0], "state");
    }

    private static async Task StoreSkillCategoryAsync(Writer w, MasterOptionRecord skill)
    {
        // The parent code is made from the category text, so find the text it came from.
        w.Values["Category"] = (await w.QueryAsync("SELECT DISTINCT Category FROM dbo.Skills"))
            .Select(row => (string)row["Category"]!)
            .FirstOrDefault(name => CodeOf(name) == skill.ParentCode) ?? throw new ArgumentException("Please select a category.");
    }

    private static Dictionary<string, string?> Metadata(string? json) => string.IsNullOrWhiteSpace(json)
        ? []
        : JsonSerializer.Deserialize<Dictionary<string, string?>>(json)!.ToDictionary(pair => pair.Key, pair => string.IsNullOrWhiteSpace(pair.Value) ? null : pair.Value.Trim());

    private static string BloodGroupCode(string name) => CodeOf(name.Replace("+", "_POS").Replace("-", "_NEG"));

    public static string CodeOf(string name) => UI.Components.Hr.Shared.MasterFormHelper.GenerateCode(name, 80);

    private static string Words(string name) => System.Text.RegularExpressions.Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ").ToLowerInvariant();
}

public sealed class DesignationStore(Db db) : IDesignationRepository
{
    public async Task<IReadOnlyList<DesignationRecord>> GetAllAsync(string tenantKey, CancellationToken cancellationToken = default) =>
        (await db.QueryAsync("""
            SELECT d.DesignationNo, d.Code, d.DesignationName, d.Description, d.DisplayOrder, d.Status, g.GradeShortName, p.DepartmentShortName
            FROM dbo.Designation d
            LEFT JOIN dbo.Grade g ON g.GradeNo = d.GradeNo
            LEFT JOIN dbo.Department p ON p.DepartmentNo = d.DepartmentNo
            ORDER BY d.DisplayOrder, d.DesignationNo
            """)).Select(row => new DesignationRecord
            {
                Id = (int)row["DesignationNo"]!, TenantKey = tenantKey, Code = (string)row["Code"]!, Name = (string)row["DesignationName"]!,
                GradeCode = MasterStore.CodeOf(row["GradeShortName"] as string ?? ""), DepartmentCode = row["DepartmentShortName"] as string ?? "",
                Description = row["Description"] as string, SortOrder = (short)row["DisplayOrder"]!, IsActive = (byte)row["Status"]! == 1
            }).ToList();

    public Task<long> UpsertAsync(DesignationRecord designation, CancellationToken cancellationToken = default) =>
        MasterStore.Translate(() => db.InTransactionAsync(async (connection, transaction) =>
        {
            var grades = await Db.QueryAsync(connection, transaction, "SELECT GradeNo, GradeShortName FROM dbo.Grade");
            var grade = grades.FirstOrDefault(row => MasterStore.CodeOf((string)row["GradeShortName"]!) == designation.GradeCode)?["GradeNo"]
                ?? throw new ArgumentException("Please select an active grade.");
            var department = await Db.ScalarAsync(connection, transaction, "SELECT DepartmentNo FROM dbo.Department WHERE DepartmentShortName = @code", ("@code", designation.DepartmentCode))
                ?? throw new ArgumentException("The database links a designation to a main department. Please select one of those.");
            (string, object?)[] args =
            [
                ("@name", MasterStore.Limit(designation.Name, "Designation Name", 100)), ("@code", MasterStore.Limit(designation.Code, "Code", 10)),
                ("@grade", grade), ("@department", department), ("@description", MasterStore.Limit(designation.Description, "Description", 300)),
                ("@order", Math.Clamp(designation.SortOrder, 1, short.MaxValue)), ("@status", designation.IsActive ? 1 : 0), ("@id", designation.Id)
            ];
            if (designation.Id == 0)
            {
                return Convert.ToInt64(await Db.ScalarAsync(connection, transaction, """
                    INSERT INTO dbo.Designation (DesignationName, Code, GradeNo, DepartmentNo, Description, DisplayOrder, Status)
                    VALUES (@name, @code, @grade, @department, @description, @order, @status);
                    SELECT CAST(SCOPE_IDENTITY() AS bigint);
                    """, args), CultureInfo.InvariantCulture);
            }
            await Db.ExecuteAsync(connection, transaction, """
                UPDATE dbo.Designation
                SET DesignationName = @name, Code = @code, GradeNo = @grade, DepartmentNo = @department, Description = @description,
                    DisplayOrder = @order, Status = @status, UpdatedAt = GETDATE()
                WHERE DesignationNo = @id
                """, args);
            return designation.Id;
        }));

    public async Task<int> CountEmployeesAsync(string tenantKey, string name, CancellationToken cancellationToken = default) =>
        (int)(await db.QueryAsync("""
            SELECT COUNT(*) AS n FROM dbo.Employee e JOIN dbo.Designation d ON d.DesignationNo = e.DesignationNo WHERE d.DesignationName = @name
            """, ("@name", name)))[0]["n"]!;

    public Task<bool> DeleteAsync(string tenantKey, long designationId, CancellationToken cancellationToken = default) =>
        MasterStore.Translate(async () => await db.ExecuteAsync("DELETE FROM dbo.Designation WHERE DesignationNo = @id", ("@id", designationId)) == 1);

    public async Task SetOrderAsync(string tenantKey, IReadOnlyList<long> orderedIds, CancellationToken cancellationToken = default)
    {
        var listed = orderedIds.Distinct().ToList();
        var ordered = listed.Concat((await GetAllAsync(tenantKey, cancellationToken)).Select(item => item.Id).Except(listed)).ToList();
        await db.InTransactionAsync(async (connection, transaction) =>
        {
            for (var index = 0; index < ordered.Count; index++)
            {
                await Db.ExecuteAsync(connection, transaction, "UPDATE dbo.Designation SET DisplayOrder = @order WHERE DesignationNo = @id",
                    ("@order", index + 1), ("@id", ordered[index]));
            }
            return true;
        });
    }
}
