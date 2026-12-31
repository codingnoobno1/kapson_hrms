using System.Globalization;
using Vispl.HRManagement.PortalApi;
using Vispl.HRManagement.VO.Employee;
using Vispl.HRManagement.VO.Workforce;

namespace Vispl.HRManagement.PortalHost;

/// <summary>The parts of IShiftRepository the shift screens use, on dbo.WorkingShift and dbo.EmployeeShiftLink.</summary>
public sealed class ShiftStore(Db db)
{
    // The table has no working days, so every shift reports Monday to Friday; the shift screen does not show them.
    private const string WorkingDays = "NYYYYYN";

    public async Task<IReadOnlyList<ShiftDefinitionRecord>> GetDefinitionsAsync(string tenantKey, bool activeOnly, CancellationToken cancellationToken) =>
        (await db.QueryAsync("""
            SELECT ShiftNo, ShiftName, ShiftType, FullDayMinutes, HalfDayMinutes, DayInTime, GraceTimeMinutes, Break1From, Break1To, MealFrom, MealTo,
                   MealGraceMinutes, DayOutTime, DayOutGraceMinutes, ExtraTimeAllowanceMinutes, Status
            FROM dbo.WorkingShift WHERE @active = 0 OR Status = 1 ORDER BY ShiftNo
            """, ("@active", activeOnly))).Select(row =>
        {
            var name = (string)row["ShiftName"]!;
            var start = Time(row["DayInTime"])!.Value;
            var end = Time(row["DayOutTime"])!.Value;
            var timing = new ShiftTimingRecord(
                (string)row["ShiftType"]! switch { "Rotational" => "Rotational", "Night" => "Night-Morning", _ => "Morning-Night" },
                (short)row["FullDayMinutes"]!, (short)row["HalfDayMinutes"]!,
                Time(row["Break1From"]), Time(row["Break1To"]), Time(row["MealFrom"]), Time(row["MealTo"]),
                (short?)row["MealGraceMinutes"] ?? 0, (short)row["DayOutGraceMinutes"]!, (short?)row["ExtraTimeAllowanceMinutes"] ?? 0);
            return new ShiftDefinitionRecord(
                (int)row["ShiftNo"]!, tenantKey, MasterStore.CodeOf(name), name, start, end, BreakMinutes(start, end, timing),
                (short)row["GraceTimeMinutes"]!, WorkingDays, end <= start, false, (byte)row["Status"]! == 1, timing);
        }).ToList();

    public async Task<ShiftDefinitionRecord?> GetDefinitionAsync(string tenantKey, long definitionId, CancellationToken cancellationToken) =>
        (await GetDefinitionsAsync(tenantKey, false, cancellationToken)).FirstOrDefault(item => item.Id == definitionId);

    public Task<long> UpsertDefinitionAsync(ShiftDefinitionRecord shift, CancellationToken cancellationToken) =>
        MasterStore.Translate(() => db.InTransactionAsync(async (connection, transaction) =>
        {
            var timing = shift.Timing ?? throw new ArgumentException("The shift timings are missing.");
            if (shift.Id == 0 && shift.Code != MasterStore.CodeOf(shift.Name))
            {
                throw new ArgumentException($"The database stores no separate shift code. Use {MasterStore.CodeOf(shift.Name)}.");
            }
            if (timing.HasBreak2 || timing.BreakGraceMinutes > 0)
            {
                throw new ArgumentException("The database has no columns for Break 2 or for Break Grace Time, so please leave them empty.");
            }
            if (timing.HalfDayMinutes >= timing.FullDayMinutes)
            {
                throw new ArgumentException("Half Day Working must be less than Full Day Working.");
            }
            if (shift.BreakMinutes != BreakMinutes(shift.StartTime, shift.EndTime, timing))
            {
                throw new ArgumentException("The database keeps break and meal times, not durations. Enter from and to times that match each duration.");
            }
            (string, object?)[] args =
            [
                ("@id", shift.Id), ("@name", MasterStore.Limit(shift.Name, "Shift Name", 60)),
                ("@type", timing.Period switch { "Rotational" => "Rotational", "Night-Morning" => "Night", _ => "General" }),
                ("@full", timing.FullDayMinutes), ("@half", timing.HalfDayMinutes), ("@in", shift.StartTime), ("@grace", shift.GraceMinutes),
                ("@breakFrom", timing.BreakFrom), ("@breakTo", timing.BreakTo), ("@mealFrom", timing.MealFrom), ("@mealTo", timing.MealTo),
                ("@mealGrace", timing.MealGraceMinutes), ("@out", shift.EndTime), ("@outGrace", timing.DayOutGraceMinutes),
                ("@extra", timing.DayOutExtraMinutes), ("@status", shift.IsActive ? 1 : 0)
            ];
            if (await Db.ScalarAsync(connection, transaction, "SELECT TOP 1 1 FROM dbo.WorkingShift WHERE ShiftName = @name AND ShiftNo <> @id", args) is not null)
            {
                throw new InvalidOperationException("A shift with this name already exists.");
            }
            if (shift.Id == 0)
            {
                return Convert.ToInt64(await Db.ScalarAsync(connection, transaction, """
                    INSERT INTO dbo.WorkingShift (ShiftName, ShiftType, FullDayMinutes, HalfDayMinutes, DayInTime, GraceTimeMinutes, Break1From, Break1To,
                        MealFrom, MealTo, MealGraceMinutes, DayOutTime, DayOutGraceMinutes, ExtraTimeAllowanceMinutes, Status)
                    VALUES (@name, @type, @full, @half, @in, @grace, @breakFrom, @breakTo, @mealFrom, @mealTo, @mealGrace, @out, @outGrace, @extra, @status);
                    SELECT CAST(SCOPE_IDENTITY() AS bigint);
                    """, args), CultureInfo.InvariantCulture);
            }
            await Db.ExecuteAsync(connection, transaction, """
                UPDATE dbo.WorkingShift
                SET ShiftName = @name, ShiftType = @type, FullDayMinutes = @full, HalfDayMinutes = @half, DayInTime = @in, GraceTimeMinutes = @grace,
                    Break1From = @breakFrom, Break1To = @breakTo, MealFrom = @mealFrom, MealTo = @mealTo, MealGraceMinutes = @mealGrace,
                    DayOutTime = @out, DayOutGraceMinutes = @outGrace, ExtraTimeAllowanceMinutes = @extra, Status = @status
                WHERE ShiftNo = @id
                """, args);
            return shift.Id;
        }));

    public async Task<int> CountAssignmentsForDefinitionAsync(string tenantKey, long definitionId, CancellationToken cancellationToken) =>
        (int)(await db.QueryAsync("SELECT COUNT(*) AS n FROM dbo.EmployeeShiftLink WHERE ShiftNo = @id", ("@id", definitionId)))[0]["n"]!;

    public Task<bool> DeleteDefinitionAsync(string tenantKey, long definitionId, CancellationToken cancellationToken) =>
        MasterStore.Translate(async () => await db.ExecuteAsync("DELETE FROM dbo.WorkingShift WHERE ShiftNo = @id", ("@id", definitionId)) == 1);

    public async Task<IReadOnlyList<ShiftAssignmentRecord>> GetAssignmentsAsync(
        string tenantKey, IReadOnlyList<long> employeeIds, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var wanted = employeeIds.ToHashSet();
        return (await db.QueryAsync("""
            SELECT LinkNo, EmployeeNo, ShiftNo, EffectiveFrom, EffectiveTo, AssignedByID,
                   DATEADD(MINUTE, DATEDIFF(MINUTE, GETDATE(), GETUTCDATE()), CreatedAt) AS CreatedUtc
            FROM dbo.EmployeeShiftLink WHERE EffectiveFrom <= @to AND (EffectiveTo IS NULL OR EffectiveTo >= @from)
            """, ("@from", from), ("@to", to)))
            .Where(row => wanted.Contains((int)row["EmployeeNo"]!))
            .Select(row => new ShiftAssignmentRecord(
                (int)row["LinkNo"]!, tenantKey, (int)row["EmployeeNo"]!, (int)row["ShiftNo"]!, DateOnly.FromDateTime((DateTime)row["EffectiveFrom"]!),
                row["EffectiveTo"] is DateTime end ? DateOnly.FromDateTime(end) : null,
                new DateTimeOffset((DateTime)row["CreatedUtc"]!, TimeSpan.Zero), row["AssignedByID"]?.ToString(), null)).ToList();
    }

    public Task<long> AddAssignmentAsync(ShiftAssignmentRecord assignment, CancellationToken cancellationToken) =>
        MasterStore.Translate(() => db.InTransactionAsync(async (connection, transaction) =>
        {
            if (!string.IsNullOrWhiteSpace(assignment.Note))
            {
                throw new InvalidOperationException("The database has no column for a note on a shift assignment.");
            }
            return Convert.ToInt64(await Db.ScalarAsync(connection, transaction, """
                INSERT INTO dbo.EmployeeShiftLink (EmployeeNo, ShiftNo, EffectiveFrom, EffectiveTo, AssignedByID)
                VALUES (@employee, @shift, @from, @to, (SELECT EmployeeNo FROM dbo.Users WHERE CAST(UserNo AS varchar(12)) = @user));
                SELECT CAST(SCOPE_IDENTITY() AS bigint);
                """, ("@employee", assignment.EmployeeId), ("@shift", assignment.ShiftDefinitionId), ("@from", assignment.EffectiveFrom),
                ("@to", assignment.EffectiveTo), ("@user", assignment.AssignedBy)), CultureInfo.InvariantCulture);
        }));

    public Task RemoveAssignmentAsync(string tenantKey, long assignmentId, CancellationToken cancellationToken) =>
        db.ExecuteAsync("DELETE FROM dbo.EmployeeShiftLink WHERE LinkNo = @id", ("@id", assignmentId));

    /// <summary>The break and meal windows when there are any, otherwise whatever part of the day is not working time.</summary>
    private static int BreakMinutes(TimeOnly start, TimeOnly end, ShiftTimingRecord timing)
    {
        var windows = Length(timing.BreakFrom, timing.BreakTo) + Length(timing.MealFrom, timing.MealTo);
        // TimeOnly subtraction wraps past midnight, so this also holds for night shifts.
        return windows > 0 ? windows : Math.Max(0, (int)(end - start).TotalMinutes - timing.FullDayMinutes);
    }

    private static int Length(TimeOnly? from, TimeOnly? to) => from is { } a && to is { } b ? (int)(b - a).TotalMinutes : 0;

    private static TimeOnly? Time(object? value) => value is TimeSpan span ? TimeOnly.FromTimeSpan(span) : null;
}

/// <summary>Reads dbo.Employee for the screens connected so far. Identity numbers are never loaded here.</summary>
public sealed class EmployeeStore(Db db)
{
    public async Task<IReadOnlyList<EmployeeRecord>> QueryAsync(string tenantKey, EmployeeQueryFilter filter, CancellationToken cancellationToken) =>
        (await db.QueryAsync("""
            SELECT e.EmployeeNo, e.EmployeeCode, e.FirstName, e.LastName, e.DateOfBirth, RTRIM(g.GenderCode) AS Gender, RTRIM(m.StatusCode) AS Marital,
                   RTRIM(n.Code) AS Nationality, e.OfficialEmail, e.OfficialMobile, e.ProfilePhoto, e.DateOfJoining, e.EmployeeStatus, r.GradeShortName,
                   s.DesignationName, v.DivisionShortName, d.DepartmentShortName, e.ReportingManagerNo, e.ExcludeFromPayroll
            FROM dbo.Employee e
            JOIN dbo.Gender g ON g.GenderNo = e.GenderNo
            JOIN dbo.MaritalStatus m ON m.MaritalStatusNo = e.MaritalStatusNo
            JOIN dbo.Nationality n ON n.NationalityNo = e.NationalityNo
            JOIN dbo.Department d ON d.DepartmentNo = e.DepartmentNo
            JOIN dbo.Designation s ON s.DesignationNo = e.DesignationNo
            LEFT JOIN dbo.Grade r ON r.GradeNo = e.GradeNo
            LEFT JOIN dbo.Division v ON v.DivisionNo = e.DivisionNo
            WHERE (@activeOnly = 0 OR e.EmployeeStatus <> 'Inactive')
              AND (@search IS NULL OR CHARINDEX(@search, CONCAT(e.EmployeeCode, ' ', e.FirstName, ' ', e.LastName, ' ', e.OfficialEmail)) > 0)
              AND (@department IS NULL OR d.DepartmentShortName = @department)
              AND (@division IS NULL OR v.DivisionShortName = @division)
              AND (@status IS NULL OR REPLACE(e.EmployeeStatus, ' ', '_') = @status)
              AND (@manager IS NULL OR e.ReportingManagerNo = @manager)
              AND (@joined IS NULL OR e.DateOfJoining <= @joined)
            ORDER BY e.EmployeeCode
            """, ("@activeOnly", filter.ActiveOnly), ("@search", Blank(filter.Search)), ("@department", Blank(filter.DepartmentCode)),
            ("@division", Blank(filter.LocationCode) ?? Blank(filter.UnitCode)), ("@status", Blank(filter.StatusCode)), ("@manager", filter.ManagerEmployeeId),
            ("@joined", filter.JoinedOnOrBefore)))
        .Select(row => new EmployeeRecord(
            (int)row["EmployeeNo"]!, tenantKey, (string)row["EmployeeCode"]!, (string)row["FirstName"]!, null, (string)row["LastName"]!, null,
            DateOnly.FromDateTime((DateTime)row["DateOfBirth"]!), row["Gender"] as string, row["Marital"] as string, row["Nationality"] as string,
            row["OfficialEmail"] as string, row["OfficialMobile"] as string, row["ProfilePhoto"] as string, DateOnly.FromDateTime((DateTime)row["DateOfJoining"]!),
            "", ((string)row["EmployeeStatus"]!).ToUpperInvariant().Replace(' ', '_'), row["GradeShortName"] is string grade ? MasterStore.CodeOf(grade) : null,
            (string)row["DesignationName"]!, null, null, row["DivisionShortName"] as string, (string)row["DepartmentShortName"]!, row["DivisionShortName"] as string ?? "",
            row["ReportingManagerNo"] as int?, null, null, null, (string)row["EmployeeStatus"]! != "Inactive", default, default,
            ExcludeFromPayroll: (bool)row["ExcludeFromPayroll"]!)).ToList();

    public async Task<IReadOnlyList<long>> GetIdsAsync(string tenantKey, EmployeeQueryFilter filter, CancellationToken cancellationToken) =>
        (await QueryAsync(tenantKey, filter, cancellationToken)).Select(item => item.Id).ToList();

    public async Task<EmployeeRecord?> GetAsync(string tenantKey, long employeeId, CancellationToken cancellationToken) =>
        (await QueryAsync(tenantKey, new EmployeeQueryFilter(null, null, null, null, null), cancellationToken)).FirstOrDefault(item => item.Id == employeeId);

    /// <summary>Assign Employees to Grade is the only caller so far, so only a changed grade is accepted.</summary>
    public async Task<long> UpsertAsync(EmployeeRecord employee, CancellationToken cancellationToken)
    {
        var current = await GetAsync(employee.TenantKey, employee.Id, cancellationToken) ?? throw new InvalidOperationException("That employee no longer exists.");
        if (current with { GradeCode = employee.GradeCode, UpdatedUtc = employee.UpdatedUtc } != employee)
        {
            throw new NotConnectedException();
        }
        var grade = (await db.QueryAsync("SELECT GradeNo, GradeShortName FROM dbo.Grade"))
            .FirstOrDefault(row => MasterStore.CodeOf((string)row["GradeShortName"]!) == employee.GradeCode)?["GradeNo"] ?? throw new ArgumentException("Grade was not found.");
        await db.ExecuteAsync("UPDATE dbo.Employee SET GradeNo = @grade WHERE EmployeeNo = @id", ("@grade", grade), ("@id", employee.Id));
        return employee.Id;
    }

    /// <summary>The script has no timeline table; its trigger on dbo.Employee records every change in audit.AuditLog.</summary>
    public Task AddTimelineAsync(EmployeeTimelineRecord entry, CancellationToken cancellationToken) => Task.CompletedTask;

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
