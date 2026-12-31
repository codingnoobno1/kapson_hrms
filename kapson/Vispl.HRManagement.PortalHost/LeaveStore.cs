using System.Globalization;
using System.Reflection;
using Vispl.HRManagement.DL.ITF.Workforce;
using Vispl.HRManagement.PortalApi;
using Vispl.HRManagement.VO.Workforce;

namespace Vispl.HRManagement.PortalHost;

/// <summary>Serves the interface methods a store has so far; the rest report that they are not connected.</summary>
public class PartialProxy : DispatchProxy
{
    private object _store = null!;

    public static T Create<T>(object store) where T : class
    {
        var proxy = Create<T, PartialProxy>();
        ((PartialProxy)(object)proxy)._store = store;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        var method = _store.GetType().GetMethod(targetMethod!.Name, targetMethod.GetParameters().Select(p => p.ParameterType).ToArray())
            ?? throw new NotConnectedException();
        return method.Invoke(_store, BindingFlags.DoNotWrapExceptions, null, args, null);
    }
}

/// <summary>The leave type and holiday parts of <see cref="ILeaveRepository"/>, on dbo.LeaveType and dbo.Holiday.</summary>
public sealed class LeaveStore(Db db)
{
    public async Task<IReadOnlyList<LeavePolicyRecord>> GetPoliciesAsync(string tenantKey, bool activeOnly, CancellationToken cancellationToken) =>
        (await db.QueryAsync("""
            SELECT LeaveTypeNo, LeaveName, LeaveCode, Description, DaysAllowedPerYear, CarryForwardDays, ApplicableGender, RequiresApproval, Status
            FROM dbo.LeaveType WHERE @active = 0 OR Status = 1 ORDER BY LeaveTypeNo
            """, ("@active", activeOnly))).Select(row => new LeavePolicyRecord(
                (int)row["LeaveTypeNo"]!, tenantKey, (string)row["LeaveCode"]!, (string)row["LeaveName"]!, "Days", "1",
                (decimal)row["DaysAllowedPerYear"]!, "Annual", (decimal)row["CarryForwardDays"]!, 0, null, true, false, false,
                // The leave type screen keeps gender, description and approval in these three texts.
                (string)row["ApplicableGender"]!, row["Description"] as string ?? "", "", (bool)row["RequiresApproval"]! ? "Yes" : "No",
                "[]", (byte)row["Status"]! == 1)).ToList();

    public async Task<LeavePolicyRecord?> GetPolicyAsync(string tenantKey, long policyId, CancellationToken cancellationToken) =>
        (await GetPoliciesAsync(tenantKey, false, cancellationToken)).FirstOrDefault(item => item.Id == policyId);

    public async Task<LeavePolicyRecord?> GetPolicyByCodeAsync(string tenantKey, string code, CancellationToken cancellationToken) =>
        (await GetPoliciesAsync(tenantKey, false, cancellationToken)).FirstOrDefault(item => item.Code.Equals(code, StringComparison.OrdinalIgnoreCase));

    public Task<long> UpsertPolicyAsync(LeavePolicyRecord policy, CancellationToken cancellationToken) =>
        MasterStore.Translate(() => db.InTransactionAsync(async (connection, transaction) =>
        {
            if (policy.CarryForwardCap > policy.AnnualEntitlement)
            {
                throw new InvalidOperationException("Carry forward days cannot be more than the days allowed per year.");
            }
            (string, object?)[] args =
            [
                ("@id", policy.Id), ("@name", MasterStore.Limit(policy.Name, "Leave Name", 60)), ("@code", MasterStore.Limit(policy.Code, "Code", 5)),
                ("@description", MasterStore.Limit(policy.AccrualRuleText, "Description", 300)),
                ("@days", policy.AnnualEntitlement), ("@carry", policy.CarryForwardCap),
                ("@gender", policy.EligibilityText is "Male" or "Female" ? policy.EligibilityText : "Both"),
                ("@approval", policy.NoticeRuleText != "No"), ("@status", policy.IsActive ? 1 : 0)
            ];
            if (policy.Id == 0)
            {
                return Convert.ToInt64(await Db.ScalarAsync(connection, transaction, """
                    INSERT INTO dbo.LeaveType (LeaveName, LeaveCode, Description, DaysAllowedPerYear, CarryForwardDays, ApplicableGender, RequiresApproval, Status)
                    VALUES (@name, @code, @description, @days, @carry, @gender, @approval, @status);
                    SELECT CAST(SCOPE_IDENTITY() AS bigint);
                    """, args), CultureInfo.InvariantCulture);
            }
            await Db.ExecuteAsync(connection, transaction, """
                UPDATE dbo.LeaveType
                SET LeaveName = @name, Description = @description, DaysAllowedPerYear = @days, CarryForwardDays = @carry,
                    ApplicableGender = @gender, RequiresApproval = @approval, Status = @status
                WHERE LeaveTypeNo = @id
                """, args);
            return policy.Id;
        }));

    public async Task<int> CountReferencesForPolicyAsync(string tenantKey, long policyId, CancellationToken cancellationToken)
    {
        await using var connection = await db.OpenAsync();
        return (await MasterStore.UsageAsync(connection, "dbo.LeaveType", policyId)).Sum(item => item.Count);
    }

    public Task<bool> DeletePolicyAsync(string tenantKey, long policyId, CancellationToken cancellationToken) =>
        MasterStore.Translate(async () => await db.ExecuteAsync("DELETE FROM dbo.LeaveType WHERE LeaveTypeNo = @id", ("@id", policyId)) == 1);

    public async Task<IReadOnlyDictionary<long, int>> CountOpenRequestsByPolicyAsync(string tenantKey, CancellationToken cancellationToken) =>
        (await db.QueryAsync("SELECT LeaveTypeNo, COUNT(*) AS n FROM dbo.LeaveApplication WHERE LeaveStatus = 'Pending' GROUP BY LeaveTypeNo"))
        .ToDictionary(row => (long)(int)row["LeaveTypeNo"]!, row => (int)row["n"]!);

    public async Task<IReadOnlyList<LeaveHolidayRecord>> GetAllHolidaysAsync(string tenantKey, int year, CancellationToken cancellationToken) =>
        (await db.QueryAsync("""
            SELECT HolidayNo, HolidayDate, HolidayName, HolidayType, Description FROM dbo.Holiday
            WHERE Status = 1 AND YEAR(HolidayDate) = @year ORDER BY HolidayDate
            """, ("@year", year))).Select(row => new LeaveHolidayRecord(
                (int)row["HolidayNo"]!, tenantKey, DateOnly.FromDateTime((DateTime)row["HolidayDate"]!), (string)row["HolidayName"]!, null,
                (string)row["HolidayType"]!, row["Description"] as string ?? "")).ToList();

    public Task<long> UpsertHolidayAsync(LeaveHolidayRecord holiday, CancellationToken cancellationToken) =>
        MasterStore.Translate(() => db.InTransactionAsync(async (connection, transaction) =>
        {
            if (holiday.LocationCode is not null)
            {
                throw new InvalidOperationException("The database keeps holidays for the whole company, not for one location.");
            }
            if (holiday.HolidayType is not ("National" or "Regional" or "Religious" or "Company"))
            {
                throw new InvalidOperationException($"The database does not allow the holiday type \"{holiday.HolidayType}\". Use National, Regional, Religious or Company.");
            }
            if (await Db.ScalarAsync(connection, transaction, "SELECT TOP 1 1 FROM dbo.Holiday WHERE HolidayDate = @date AND HolidayNo <> @id",
                    ("@date", holiday.Date), ("@id", holiday.Id)) is not null)
            {
                throw new InvalidOperationException("There is already a holiday on this date.");
            }
            (string, object?)[] args =
            [
                ("@id", holiday.Id), ("@name", MasterStore.Limit(holiday.Name, "Holiday Name", 100)), ("@date", holiday.Date),
                ("@type", holiday.HolidayType), ("@description", MasterStore.Limit(holiday.Description, "Description", 300))
            ];
            if (holiday.Id == 0)
            {
                return Convert.ToInt64(await Db.ScalarAsync(connection, transaction, """
                    INSERT INTO dbo.Holiday (HolidayName, HolidayDate, HolidayType, Description) VALUES (@name, @date, @type, @description);
                    SELECT CAST(SCOPE_IDENTITY() AS bigint);
                    """, args), CultureInfo.InvariantCulture);
            }
            await Db.ExecuteAsync(connection, transaction,
                "UPDATE dbo.Holiday SET HolidayName = @name, HolidayDate = @date, HolidayType = @type, Description = @description WHERE HolidayNo = @id", args);
            return holiday.Id;
        }));

    public Task DeleteHolidayAsync(string tenantKey, long holidayId, CancellationToken cancellationToken) =>
        db.ExecuteAsync("DELETE FROM dbo.Holiday WHERE HolidayNo = @id", ("@id", holidayId));
}
