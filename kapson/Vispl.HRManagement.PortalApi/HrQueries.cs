namespace Vispl.HRManagement.PortalApi;

/// <summary>Read models and leave decisions for the portal, using only the script's tables.</summary>
public sealed class HrQueries(Db db)
{
    public async Task<object> DashboardAsync()
    {
        var counts = (await db.QueryAsync("""
            DECLARE @today date = GETDATE();
            SELECT
                (SELECT COUNT(*) FROM dbo.Employee WHERE EmployeeStatus <> 'Inactive') AS employees,
                (SELECT COUNT(*) FROM dbo.AttendanceRecord WHERE AttendanceDate = @today
                    AND AttendanceStatus IN ('Present','On Time','Late Coming','Half Day','On Duty')) AS present,
                (SELECT COUNT(DISTINCT EmployeeNo) FROM dbo.LeaveApplication WHERE LeaveStatus = 'Approved'
                    AND @today BETWEEN FromDate AND ToDate) AS onLeave,
                (SELECT COUNT(*) FROM dbo.LeaveApplication WHERE LeaveStatus = 'Pending') AS pendingLeave,
                (SELECT COUNT(*) FROM dbo.Job WHERE JobStatus IN ('Active','Approved')) AS openJobs
            """)).Single();

        var total = (int)counts["employees"]!;
        object Kpi(string title, string key, string caption, bool ofTotal = false) => new
        {
            title,
            count = counts[key],
            percentage = ofTotal && total > 0 ? Math.Round(100m * (int)counts[key]! / total, 1) : (decimal?)null,
            caption
        };

        return new
        {
            headline = new
            {
                kpis = new[]
                {
                    Kpi("Employees", "employees", "Active and on leave"),
                    Kpi("Present Today", "present", "of all employees", true),
                    Kpi("On Leave Today", "onLeave", "of all employees", true),
                    Kpi("Pending Leave", "pendingLeave", "Awaiting approval"),
                    Kpi("Open Jobs", "openJobs", "Active or approved")
                }
            },
            peopleMoments = new
            {
                birthdays = await MomentsAsync("DateOfBirth"),
                anniversaries = await MomentsAsync("DateOfJoining")
            },
            upcomingEvents = await db.QueryAsync("""
                SELECT TOP 8 HolidayName AS name, HolidayType AS type, CONVERT(varchar(10), HolidayDate, 23) AS date
                FROM dbo.Holiday WHERE Status = 1 AND HolidayDate >= CAST(GETDATE() AS date) ORDER BY HolidayDate
                """)
        };
    }

    // column is one of the two constants above, never request input.
    private Task<List<Dictionary<string, object?>>> MomentsAsync(string column) => db.QueryAsync($"""
        DECLARE @today date = GETDATE();
        SELECT TOP 6 CONCAT(e.FirstName, ' ', e.LastName) AS displayName, d.DepartmentShortName AS departmentCode,
               g.DesignationName AS designation, CONVERT(varchar(10), n.NextDate, 23) AS date,
               CONVERT(varchar(10), n.NextDate, 23) AS [window], DATEDIFF(YEAR, e.{column}, n.NextDate) AS years
        FROM dbo.Employee e
        JOIN dbo.Department d ON d.DepartmentNo = e.DepartmentNo
        JOIN dbo.Designation g ON g.DesignationNo = e.DesignationNo
        CROSS APPLY (SELECT DATEDIFF(YEAR, e.{column}, @today) AS Y) y
        CROSS APPLY (SELECT CASE WHEN DATEADD(YEAR, y.Y, e.{column}) >= @today THEN DATEADD(YEAR, y.Y, e.{column})
                                 ELSE DATEADD(YEAR, y.Y + 1, e.{column}) END AS NextDate) n
        WHERE e.EmployeeStatus <> 'Inactive' AND n.NextDate <= DATEADD(DAY, 30, @today) AND DATEDIFF(YEAR, e.{column}, n.NextDate) > 0
        ORDER BY n.NextDate
        """);

    public async Task<object> AttendanceOverviewAsync(int pageSize) => Page(await db.QueryAsync("""
        DECLARE @from date = DATEFROMPARTS(YEAR(GETDATE()), MONTH(GETDATE()), 1);
        SELECT TOP (@size) x.displayName, x.departmentCode, x.designation, x.presentDays, x.absentDays, x.leaveDays, p.attendancePercent,
               CASE WHEN p.attendancePercent >= 85 THEN 'Good' WHEN p.attendancePercent >= 70 THEN 'Average' ELSE 'Low' END AS statusBand
        FROM (
            SELECT CONCAT(e.FirstName, ' ', e.LastName) AS displayName, d.DepartmentShortName AS departmentCode, g.DesignationName AS designation,
                   CAST(SUM(CASE WHEN a.AttendanceStatus IN ('Present','On Time','Late Coming','On Duty') THEN 1 WHEN a.AttendanceStatus = 'Half Day' THEN 0.5 ELSE 0 END) AS decimal(5,1)) AS presentDays,
                   CAST(SUM(CASE WHEN a.AttendanceStatus = 'Absent' THEN 1 WHEN a.AttendanceStatus = 'Half Day' THEN 0.5 ELSE 0 END) AS decimal(5,1)) AS absentDays,
                   SUM(CASE WHEN a.AttendanceStatus LIKE 'Absent%Approved Leave' THEN 1 ELSE 0 END) AS leaveDays
            FROM dbo.AttendanceRecord a
            JOIN dbo.Employee e ON e.EmployeeNo = a.EmployeeNo
            JOIN dbo.Department d ON d.DepartmentNo = e.DepartmentNo
            JOIN dbo.Designation g ON g.DesignationNo = e.DesignationNo
            WHERE a.AttendanceDate >= @from AND e.EmployeeStatus <> 'Inactive'
            GROUP BY e.EmployeeNo, e.FirstName, e.LastName, d.DepartmentShortName, g.DesignationName
        ) x
        CROSS APPLY (SELECT CAST(ISNULL(100.0 * x.presentDays / NULLIF(x.presentDays + x.absentDays + x.leaveDays, 0), 0) AS decimal(5,1)) AS attendancePercent) p
        ORDER BY p.attendancePercent, x.displayName
        """, ("@size", Clamp(pageSize))));

    public Task<List<Dictionary<string, object?>>> EmployeesAsync(string? search, string? departmentCode) => db.QueryAsync("""
        SELECT e.EmployeeCode AS employeeNumber, CONCAT(e.FirstName, ' ', e.LastName) AS displayName,
               d.DepartmentShortName AS departmentCode, d.DepartmentName AS departmentName, s.SubDepartmentName AS subDepartmentName,
               g.DesignationName AS designation, COALESCE(v.OfficeLocation, v.DivisionName) AS locationName,
               r.GradeShortName AS gradeCode, r.GradeName AS gradeName, e.OfficialEmail AS email,
               CONVERT(varchar(10), e.DateOfJoining, 23) AS joinedOn, e.EmployeeStatus AS status
        FROM dbo.Employee e
        JOIN dbo.Department d ON d.DepartmentNo = e.DepartmentNo
        JOIN dbo.Designation g ON g.DesignationNo = e.DesignationNo
        LEFT JOIN dbo.SubDepartment s ON s.SubDepartmentNo = e.SubDepartmentNo
        LEFT JOIN dbo.Division v ON v.DivisionNo = e.DivisionNo
        LEFT JOIN dbo.Grade r ON r.GradeNo = e.GradeNo
        WHERE (@department = '' OR d.DepartmentShortName = @department)
          AND (@search = '' OR CHARINDEX(@search, CONCAT(e.EmployeeCode, ' ', e.FirstName, ' ', e.LastName, ' ', e.OfficialEmail)) > 0)
        ORDER BY e.EmployeeCode
        """, ("@search", search?.Trim() ?? ""), ("@department", departmentCode?.Trim() ?? ""));

    public async Task<object> PendingLeaveAsync(int? currentEmployeeNo) => new
    {
        rows = await db.QueryAsync("""
            SELECT l.LeaveAppNo AS requestId, CONCAT(e.FirstName, ' ', e.LastName) AS displayName,
                   d.DepartmentShortName AS departmentCode, d.DepartmentName AS departmentName,
                   t.LeaveCode AS leaveTypeCode, t.LeaveName AS leaveTypeName,
                   CONVERT(varchar(10), l.FromDate, 23) AS [from], CONVERT(varchar(10), l.ToDate, 23) AS [to],
                   l.Days AS days, l.Reason AS reason, DATEDIFF(DAY, l.CreatedAt, GETDATE()) AS waitingDays,
                   CAST(CASE WHEN l.EmployeeNo = @me THEN 1 ELSE 0 END AS bit) AS isOwn
            FROM dbo.LeaveApplication l
            JOIN dbo.Employee e ON e.EmployeeNo = l.EmployeeNo
            JOIN dbo.Department d ON d.DepartmentNo = e.DepartmentNo
            JOIN dbo.LeaveType t ON t.LeaveTypeNo = l.LeaveTypeNo
            WHERE l.LeaveStatus = 'Pending' ORDER BY l.CreatedAt
            """, ("@me", currentEmployeeNo ?? 0))
    };

    /// <summary>
    /// Follows usp_LeaveApp_Approve/Reject. The script's approve procedure assigns its own parameter instead of
    /// ApprovedByID, which would lose the approver, so the same updates are made here.
    /// </summary>
    public Task DecideLeaveAsync(int id, string? decision, string? comment, int? approver) =>
        db.InTransactionAsync(async (connection, transaction) =>
        {
            var approve = decision switch
            {
                "Approve" => true,
                "Reject" => false,
                _ => throw new ApiException(400, "Decision must be Approve or Reject.")
            };
            if (!approve && string.IsNullOrWhiteSpace(comment))
            {
                throw new ApiException(400, "A comment is required when rejecting.");
            }
            if (comment?.Length > 500)
            {
                throw new ApiException(400, "Comment can be at most 500 characters.");
            }

            var owner = await Db.ScalarAsync(connection, transaction,
                "SELECT EmployeeNo FROM dbo.LeaveApplication WITH (UPDLOCK) WHERE LeaveAppNo = @id AND LeaveStatus = 'Pending'", ("@id", id))
                ?? throw new ApiException(409, "This request is no longer pending.");
            if (approver is not null && (int)owner == approver)
            {
                throw new ApiException(403, "You cannot decide your own leave request.");
            }

            await Db.ExecuteAsync(connection, transaction, """
                UPDATE dbo.LeaveApplication
                SET LeaveStatus = @status, ApprovedByID = @approver, ApprovalDate = GETDATE(), ManagerComment = @comment
                WHERE LeaveAppNo = @id
                """, ("@status", approve ? "Approved" : "Rejected"), ("@approver", approver), ("@comment", comment), ("@id", id));

            if (approve)
            {
                await Db.ExecuteAsync(connection, transaction, """
                    UPDATE b SET Used = b.Used + l.Days
                    FROM dbo.LeaveBalance b
                    JOIN dbo.LeaveApplication l ON l.EmployeeNo = b.EmployeeNo AND l.LeaveTypeNo = b.LeaveTypeNo AND b.FiscalYear = YEAR(l.FromDate)
                    WHERE l.LeaveAppNo = @id
                    """, ("@id", id));
            }
            return true;
        });

    public async Task<object> LateArrivalsAsync(int pageSize) => Page(await db.QueryAsync("""
        SELECT TOP (@size) CONCAT(e.FirstName, ' ', e.LastName) AS displayName, d.DepartmentShortName AS departmentCode,
               CONVERT(varchar(16), a.CheckInTime, 120) AS arrivalTime, a.DelayMinutes AS delayMinutes
        FROM dbo.AttendanceRecord a
        JOIN dbo.Employee e ON e.EmployeeNo = a.EmployeeNo
        JOIN dbo.Department d ON d.DepartmentNo = e.DepartmentNo
        WHERE a.IsLate = 1 ORDER BY a.AttendanceDate DESC, a.DelayMinutes DESC
        """, ("@size", Clamp(pageSize))));

    public async Task<object> MissPunchAsync(int pageSize) => Page(await db.QueryAsync("""
        SELECT TOP (@size) CONCAT(e.FirstName, ' ', e.LastName) AS displayName, d.DepartmentShortName AS departmentCode,
               CONVERT(varchar(10), m.PunchDate, 23) AS date, m.PunchType AS missingSide, m.RequestStatus AS state
        FROM dbo.MissPunchRequest m
        JOIN dbo.Employee e ON e.EmployeeNo = m.EmployeeNo
        JOIN dbo.Department d ON d.DepartmentNo = e.DepartmentNo
        WHERE m.RequestStatus = 'Pending' ORDER BY m.PunchDate DESC
        """, ("@size", Clamp(pageSize))));

    public async Task<object> PipelineAsync() => new
    {
        openings = await db.QueryAsync("""
            SELECT t.TitleName AS title, d.DepartmentName AS department, j.Location AS location,
                   CAST(CASE WHEN j.JobStatus IN ('Active','Approved') THEN 1 ELSE 0 END AS bit) AS isPublished,
                   COUNT(a.ApplicantNo) AS totalApplicants,
                   COUNT(CASE WHEN a.ApplicantStatus = 'New' THEN 1 END) AS newApplicants,
                   COUNT(CASE WHEN a.ApplicantStatus IN ('Pending Review','Shortlisted','Stall','Invited','Past Interview') THEN 1 END) AS inProgress,
                   COUNT(CASE WHEN a.ApplicantStatus = 'Offer Accepted' THEN 1 END) AS hired,
                   COUNT(CASE WHEN a.ApplicantStatus = 'Rejected' THEN 1 END) AS rejected
            FROM dbo.Job j
            JOIN dbo.JobTitle t ON t.JobTitleNo = j.JobTitleNo
            LEFT JOIN dbo.Department d ON d.DepartmentNo = j.DepartmentNo
            LEFT JOIN dbo.Applicant a ON a.JobNo = j.JobNo
            WHERE j.JobStatus IN ('Draft','Active','Approved')
            GROUP BY j.JobNo, t.TitleName, d.DepartmentName, j.Location, j.JobStatus ORDER BY j.JobNo DESC
            """)
    };

    public Task<List<Dictionary<string, object?>>> PublicOpeningsAsync() => db.QueryAsync("""
        SELECT j.JobNo AS id, t.TitleName AS title, d.DepartmentName AS department, j.Location AS location, j.JobType AS jobType,
               j.JobDescription AS description, CONVERT(varchar(10), j.ExpiryDate, 23) AS expiresOn
        FROM dbo.Job j
        JOIN dbo.JobTitle t ON t.JobTitleNo = j.JobTitleNo
        LEFT JOIN dbo.Department d ON d.DepartmentNo = j.DepartmentNo
        WHERE j.JobStatus = 'Active' AND (j.ExpiryDate IS NULL OR j.ExpiryDate >= CAST(GETDATE() AS date))
        ORDER BY j.JobNo DESC
        """);

    private static object Page(List<Dictionary<string, object?>> items) => new { rows = new { items } };

    private static int Clamp(int size) => Math.Clamp(size, 1, 100);
}
