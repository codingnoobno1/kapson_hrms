using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vispl.HRManagement.DL.Shared.Migrations
{
    /// <inheritdoc />
    public partial class AddMissingFigmaDomainTablesAndViews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "audit");

            migrationBuilder.CreateTable(
                name: "ApplicationFeedbackRecords",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantKey = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    ApplicationId = table.Column<long>(type: "bigint", nullable: false),
                    ActionType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Rating = table.Column<int>(type: "int", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    DetailedFeedback = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    KeyStrengths = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    AreasToAssess = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    SuggestionForImprovement = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    NextRoundType = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    ExpectedInterviewUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    InterviewMode = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    NotificationMethod = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    AssignedHrEmployeeId = table.Column<long>(type: "bigint", nullable: true),
                    PriorityLevel = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    ConsiderForFuture = table.Column<bool>(type: "bit", nullable: false),
                    AddToTalentPool = table.Column<bool>(type: "bit", nullable: false),
                    InternalRemarks = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    CreatedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    CreatedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ApplicationFeedbackRecords", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AuditLogs",
                schema: "audit",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantKey = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    SchemaName = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    EntityName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    EntityId = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Action = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    ActorUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    ActorName = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: true),
                    OldValuesJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    NewValuesJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    IpAddress = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    OccurredUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuditLogs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EmployeeSkills",
                schema: "employee",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantKey = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    EmployeeId = table.Column<long>(type: "bigint", nullable: false),
                    SkillCode = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    SkillName = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    ProficiencyLevel = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    YearsExperience = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: true),
                    CreatedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeSkills", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LoanApprovalActions",
                schema: "payroll",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantKey = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    LoanId = table.Column<long>(type: "bigint", nullable: false),
                    StepOrder = table.Column<int>(type: "int", nullable: false),
                    ApproverUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    ApproverName = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: true),
                    Action = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Remarks = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ActedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoanApprovalActions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LoanClearanceRecords",
                schema: "payroll",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantKey = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    LoanId = table.Column<long>(type: "bigint", nullable: false),
                    AmountPaid = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PaymentDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PaymentMethod = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    ReferenceChequeNo = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Remarks = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    RecordedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    RecordedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoanClearanceRecords", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LoanSureties",
                schema: "payroll",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantKey = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    LoanId = table.Column<long>(type: "bigint", nullable: false),
                    SuretyName = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    Relation = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    PhoneNumber = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    Address = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    IsPrimary = table.Column<bool>(type: "bit", nullable: false),
                    CreatedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoanSureties", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OnboardingOffers",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantKey = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    ApplicationId = table.Column<long>(type: "bigint", nullable: false),
                    CandidateId = table.Column<long>(type: "bigint", nullable: false),
                    JoiningDate = table.Column<DateOnly>(type: "date", nullable: true),
                    DepartmentCode = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    ReportingManagerEmployeeId = table.Column<long>(type: "bigint", nullable: true),
                    LocationCode = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    AnnualCtc = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    OfferStatus = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    LinkedEmployeeId = table.Column<long>(type: "bigint", nullable: true),
                    CreatedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    CreatedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OnboardingOffers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OnboardingWizardDrafts",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantKey = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    ApplicationId = table.Column<long>(type: "bigint", nullable: true),
                    CandidateId = table.Column<long>(type: "bigint", nullable: true),
                    EmployeeId = table.Column<long>(type: "bigint", nullable: true),
                    CurrentStep = table.Column<int>(type: "int", nullable: false),
                    StepDataJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    LastSavedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    IsSubmitted = table.Column<bool>(type: "bit", nullable: false),
                    SubmittedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OnboardingWizardDrafts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SupportTickets",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantKey = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    TicketNumber = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    EmployeeId = table.Column<long>(type: "bigint", nullable: false),
                    Category = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Subject = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    Priority = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    AssignedToUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    ResolutionNotes = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    CreatedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ResolvedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportTickets", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ApplicationFeedbackRecords_TenantKey_ApplicationId_ActionType",
                schema: "recruitment",
                table: "ApplicationFeedbackRecords",
                columns: new[] { "TenantKey", "ApplicationId", "ActionType" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_TenantKey_EntityName_EntityId",
                schema: "audit",
                table: "AuditLogs",
                columns: new[] { "TenantKey", "EntityName", "EntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_TenantKey_OccurredUtc",
                schema: "audit",
                table: "AuditLogs",
                columns: new[] { "TenantKey", "OccurredUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeSkills_TenantKey_EmployeeId_SkillCode",
                schema: "employee",
                table: "EmployeeSkills",
                columns: new[] { "TenantKey", "EmployeeId", "SkillCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LoanApprovalActions_TenantKey_LoanId_StepOrder",
                schema: "payroll",
                table: "LoanApprovalActions",
                columns: new[] { "TenantKey", "LoanId", "StepOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_LoanClearanceRecords_TenantKey_LoanId",
                schema: "payroll",
                table: "LoanClearanceRecords",
                columns: new[] { "TenantKey", "LoanId" });

            migrationBuilder.CreateIndex(
                name: "IX_LoanSureties_TenantKey_LoanId",
                schema: "payroll",
                table: "LoanSureties",
                columns: new[] { "TenantKey", "LoanId" });

            migrationBuilder.CreateIndex(
                name: "IX_OnboardingOffers_TenantKey_ApplicationId",
                schema: "recruitment",
                table: "OnboardingOffers",
                columns: new[] { "TenantKey", "ApplicationId" });

            migrationBuilder.CreateIndex(
                name: "IX_OnboardingOffers_TenantKey_OfferStatus",
                schema: "recruitment",
                table: "OnboardingOffers",
                columns: new[] { "TenantKey", "OfferStatus" });

            migrationBuilder.CreateIndex(
                name: "IX_OnboardingWizardDrafts_TenantKey_CandidateId",
                schema: "recruitment",
                table: "OnboardingWizardDrafts",
                columns: new[] { "TenantKey", "CandidateId" });

            migrationBuilder.CreateIndex(
                name: "IX_OnboardingWizardDrafts_TenantKey_EmployeeId",
                schema: "recruitment",
                table: "OnboardingWizardDrafts",
                columns: new[] { "TenantKey", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_SupportTickets_TenantKey_EmployeeId_Status",
                schema: "platform",
                table: "SupportTickets",
                columns: new[] { "TenantKey", "EmployeeId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_SupportTickets_TenantKey_TicketNumber",
                schema: "platform",
                table: "SupportTickets",
                columns: new[] { "TenantKey", "TicketNumber" },
                unique: true);

            migrationBuilder.Sql("""
                IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = 'rpt')
                    EXEC('CREATE SCHEMA rpt AUTHORIZATION dbo;');
                """);

            migrationBuilder.Sql("""
                CREATE OR ALTER VIEW rpt.vw_EmployeeMaster AS
                SELECT
                    e.Id AS EmployeeId,
                    e.TenantKey,
                    e.EmployeeNumber,
                    LTRIM(RTRIM(CONCAT(e.LegalFirstName, ' ', ISNULL(e.LegalMiddleName + ' ', ''), e.LegalLastName))) AS FullName,
                    e.Email,
                    e.Phone,
                    e.DivisionCode,
                    e.DepartmentCode,
                    e.LocationCode,
                    e.JobTitle,
                    e.GradeCode,
                    e.EmploymentTypeCode,
                    e.EmploymentStatusCode,
                    e.JoinedOn,
                    e.LeavingOn,
                    e.IsActive
                FROM employee.Employees e;
                """);

            migrationBuilder.Sql("""
                CREATE OR ALTER VIEW rpt.vw_AttendanceSummary AS
                SELECT
                    a.TenantKey,
                    a.EmployeeId,
                    e.EmployeeNumber,
                    LTRIM(RTRIM(CONCAT(e.LegalFirstName, ' ', e.LegalLastName))) AS EmployeeName,
                    YEAR(a.WorkDate) AS AttYear,
                    MONTH(a.WorkDate) AS AttMonth,
                    COUNT(*) AS TotalDays,
                    SUM(CASE WHEN a.Status IN ('Present', 'Late', 'HalfDay') THEN 1 ELSE 0 END) AS PresentDays,
                    SUM(CASE WHEN a.Status = 'Absent' THEN 1 ELSE 0 END) AS AbsentDays,
                    SUM(ISNULL(a.WorkedMinutes, 0)) AS TotalWorkedMinutes,
                    SUM(ISNULL(a.ExpectedMinutes, 0)) AS TotalExpectedMinutes
                FROM workforce.AttendanceDays a
                INNER JOIN employee.Employees e ON e.Id = a.EmployeeId AND e.TenantKey = a.TenantKey
                GROUP BY a.TenantKey, a.EmployeeId, e.EmployeeNumber, e.LegalFirstName, e.LegalLastName, YEAR(a.WorkDate), MONTH(a.WorkDate);
                """);

            migrationBuilder.Sql("""
                CREATE OR ALTER VIEW rpt.vw_LeaveBalance AS
                SELECT
                    b.TenantKey,
                    b.EmployeeId,
                    e.EmployeeNumber,
                    LTRIM(RTRIM(CONCAT(e.LegalFirstName, ' ', e.LegalLastName))) AS EmployeeName,
                    b.[Year],
                    b.PolicyId,
                    b.Entitled,
                    b.CarriedForward,
                    b.Accrued,
                    b.AdjustmentDays,
                    (b.Entitled + b.CarriedForward + b.Accrued + b.AdjustmentDays) AS TotalAvailable
                FROM workforce.LeaveBalances b
                INNER JOIN employee.Employees e ON e.Id = b.EmployeeId AND e.TenantKey = b.TenantKey;
                """);

            migrationBuilder.Sql("""
                CREATE OR ALTER VIEW rpt.vw_LoanAdvanceSummary AS
                SELECT
                    l.Id AS LoanId,
                    l.TenantKey,
                    l.VoucherNo,
                    l.EmployeeId,
                    e.EmployeeNumber,
                    LTRIM(RTRIM(CONCAT(e.LegalFirstName, ' ', e.LegalLastName))) AS EmployeeName,
                    l.[Type],
                    l.AdvanceTypeCode,
                    l.Principal,
                    l.TotalRepayable,
                    l.MonthlyInstallment,
                    l.Installments,
                    l.Status,
                    l.RequestedOn,
                    l.DisbursedOn
                FROM payroll.Loans l
                INNER JOIN employee.Employees e ON e.Id = l.EmployeeId AND e.TenantKey = l.TenantKey;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW IF EXISTS rpt.vw_LoanAdvanceSummary;");
            migrationBuilder.Sql("DROP VIEW IF EXISTS rpt.vw_LeaveBalance;");
            migrationBuilder.Sql("DROP VIEW IF EXISTS rpt.vw_AttendanceSummary;");
            migrationBuilder.Sql("DROP VIEW IF EXISTS rpt.vw_EmployeeMaster;");
            migrationBuilder.DropTable(
                name: "ApplicationFeedbackRecords",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "AuditLogs",
                schema: "audit");

            migrationBuilder.DropTable(
                name: "EmployeeSkills",
                schema: "employee");

            migrationBuilder.DropTable(
                name: "LoanApprovalActions",
                schema: "payroll");

            migrationBuilder.DropTable(
                name: "LoanClearanceRecords",
                schema: "payroll");

            migrationBuilder.DropTable(
                name: "LoanSureties",
                schema: "payroll");

            migrationBuilder.DropTable(
                name: "OnboardingOffers",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "OnboardingWizardDrafts",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "SupportTickets",
                schema: "platform");
        }
    }
}
