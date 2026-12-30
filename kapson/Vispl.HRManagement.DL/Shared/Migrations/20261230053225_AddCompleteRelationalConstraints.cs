using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vispl.HRManagement.DL.Shared.Migrations
{
    /// <inheritdoc />
    public partial class AddCompleteRelationalConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<long>(
                name: "EmployeeId",
                schema: "platform",
                table: "SupportTickets",
                type: "bigint",
                nullable: true,
                oldClrType: typeof(long),
                oldType: "bigint");

            // Defensive idempotent data hygiene before enforcing the 23 new Foreign Keys
            // and 18 new CHECK constraints on live SQL Server databases.
            if (ActiveProvider == "Microsoft.EntityFrameworkCore.SqlServer")
            {
                migrationBuilder.Sql("""
                    -- 1. Nullify dangling nullable foreign keys (never drop valid rows)
                    UPDATE [platform].[SupportTickets]
                    SET [EmployeeId] = NULL
                    WHERE [EmployeeId] IS NOT NULL
                      AND ([EmployeeId] <= 0 OR [EmployeeId] NOT IN (SELECT [Id] FROM [employee].[Employees]));

                    UPDATE [employee].[Employees]
                    SET [CandidateId] = NULL
                    WHERE [CandidateId] IS NOT NULL
                      AND [CandidateId] NOT IN (SELECT [Id] FROM [recruitment].[Candidates]);

                    UPDATE [recruitment].[OnboardingOffers]
                    SET [LinkedEmployeeId] = NULL
                    WHERE [LinkedEmployeeId] IS NOT NULL
                      AND [LinkedEmployeeId] NOT IN (SELECT [Id] FROM [employee].[Employees]);

                    UPDATE [recruitment].[OnboardingOffers]
                    SET [ReportingManagerEmployeeId] = NULL
                    WHERE [ReportingManagerEmployeeId] IS NOT NULL
                      AND [ReportingManagerEmployeeId] NOT IN (SELECT [Id] FROM [employee].[Employees]);

                    UPDATE [recruitment].[OnboardingWizardDrafts]
                    SET [ApplicationId] = NULL
                    WHERE [ApplicationId] IS NOT NULL
                      AND [ApplicationId] NOT IN (SELECT [Id] FROM [recruitment].[Applications]);

                    UPDATE [recruitment].[OnboardingWizardDrafts]
                    SET [CandidateId] = NULL
                    WHERE [CandidateId] IS NOT NULL
                      AND [CandidateId] NOT IN (SELECT [Id] FROM [recruitment].[Candidates]);

                    UPDATE [recruitment].[OnboardingWizardDrafts]
                    SET [EmployeeId] = NULL
                    WHERE [EmployeeId] IS NOT NULL
                      AND [EmployeeId] NOT IN (SELECT [Id] FROM [employee].[Employees]);

                    UPDATE [recruitment].[ApplicationFeedbackRecords]
                    SET [AssignedHrEmployeeId] = NULL
                    WHERE [AssignedHrEmployeeId] IS NOT NULL
                      AND [AssignedHrEmployeeId] NOT IN (SELECT [Id] FROM [employee].[Employees]);

                    -- 2. Remove genuinely orphaned child rows whose required parent does not exist
                    DELETE FROM [employee].[EmployeeSkills]
                    WHERE [EmployeeId] NOT IN (SELECT [Id] FROM [employee].[Employees]);

                    DELETE FROM [payroll].[LoanSureties]
                    WHERE [LoanId] NOT IN (SELECT [Id] FROM [payroll].[Loans]);

                    DELETE FROM [payroll].[LoanApprovalActions]
                    WHERE [LoanId] NOT IN (SELECT [Id] FROM [payroll].[Loans]);

                    DELETE FROM [payroll].[LoanClearanceRecords]
                    WHERE [LoanId] NOT IN (SELECT [Id] FROM [payroll].[Loans]);

                    UPDATE [recruitment].[OnboardingTasks]
                    SET [DocumentId] = NULL
                    WHERE [DocumentId] IS NOT NULL
                      AND [DocumentId] IN (
                          SELECT [Id] FROM [recruitment].[ApplicationDocuments]
                          WHERE [ApplicationId] NOT IN (SELECT [Id] FROM [recruitment].[Applications])
                      );

                    DELETE FROM [recruitment].[ApplicationDocuments]
                    WHERE [ApplicationId] NOT IN (SELECT [Id] FROM [recruitment].[Applications]);

                    DELETE FROM [recruitment].[ApplicationFeedbackRecords]
                    WHERE [ApplicationId] NOT IN (SELECT [Id] FROM [recruitment].[Applications]);

                    DELETE FROM [recruitment].[OnboardingOffers]
                    WHERE [ApplicationId] NOT IN (SELECT [Id] FROM [recruitment].[Applications])
                       OR [CandidateId] NOT IN (SELECT [Id] FROM [recruitment].[Candidates]);

                    DELETE FROM [platform].[PolicyAcknowledgements]
                    WHERE [PolicyId] NOT IN (SELECT [Id] FROM [platform].[Policies]);

                    DELETE FROM [workforce].[LeaveRequestDays]
                    WHERE [EmployeeId] NOT IN (SELECT [Id] FROM [employee].[Employees]);

                    DELETE FROM [workforce].[LeaveRequestComments]
                    WHERE [RequestId] NOT IN (SELECT [Id] FROM [workforce].[LeaveRequests]);

                    -- Clean LeaveAdjustments before nullifying LeaveCredits.ConsumedByAdjustmentId
                    DELETE FROM [workforce].[LeaveAdjustments]
                    WHERE [EmployeeId] NOT IN (SELECT [Id] FROM [employee].[Employees]);

                    UPDATE [workforce].[LeaveCredits]
                    SET [ConsumedByAdjustmentId] = NULL
                    WHERE [ConsumedByAdjustmentId] IS NOT NULL
                      AND [ConsumedByAdjustmentId] NOT IN (SELECT [Id] FROM [workforce].[LeaveAdjustments]);

                    DELETE FROM [workforce].[LeaveCredits]
                    WHERE [EmployeeId] NOT IN (SELECT [Id] FROM [employee].[Employees])
                       OR [PolicyId] NOT IN (SELECT [Id] FROM [workforce].[LeavePolicies]);

                    -- 3. Normalize out-of-range legacy values before adding CHECK constraints
                    UPDATE [employee].[EmployeeSkills]
                    SET [YearsExperience] = 0
                    WHERE [YearsExperience] < 0;

                    UPDATE [platform].[SupportTickets]
                    SET [Status] = N'Open'
                    WHERE [Status] NOT IN (N'Open', N'In Progress', N'InProgress', N'Resolved', N'Closed');

                    UPDATE [workforce].[LeavePolicies]
                    SET [AnnualEntitlement] = 0
                    WHERE [AnnualEntitlement] < 0;

                    UPDATE [workforce].[LeavePolicies]
                    SET [CarryForwardCap] = 0
                    WHERE [CarryForwardCap] < 0;

                    UPDATE [workforce].[LeaveBalances]
                    SET [Entitled] = 0
                    WHERE [Entitled] < 0;

                    UPDATE [workforce].[LeaveRequestDays]
                    SET [Portion] = 1
                    WHERE [Portion] <= 0 OR [Portion] > 1;

                    UPDATE [workforce].[LeaveCredits]
                    SET [Days] = 0.5
                    WHERE [Days] <= 0;

                    UPDATE [workforce].[LeaveCredits]
                    SET [ExpiresOn] = [EarnedOn]
                    WHERE [ExpiresOn] < [EarnedOn];

                    UPDATE [workforce].[LeaveAdjustments]
                    SET [Days] = 0.5
                    WHERE [Days] <= 0;

                    UPDATE [workforce].[GatePasses]
                    SET [ToDate] = [FromDate]
                    WHERE [ToDate] < [FromDate];

                    UPDATE [workforce].[OnDutyRequests]
                    SET [ToDate] = [FromDate]
                    WHERE [ToDate] < [FromDate];

                    UPDATE [workforce].[ShiftDefinitions]
                    SET [BreakMinutes] = 0
                    WHERE [BreakMinutes] < 0;

                    UPDATE [workforce].[ShiftDefinitions]
                    SET [GraceMinutes] = 0
                    WHERE [GraceMinutes] < 0;

                    UPDATE [payroll].[LoanApprovalActions]
                    SET [StepOrder] = 1
                    WHERE [StepOrder] < 1;

                    DELETE FROM [payroll].[LoanClearanceRecords]
                    WHERE [AmountPaid] <= 0;

                    UPDATE [recruitment].[ApplicationDocuments]
                    SET [SizeBytes] = 0
                    WHERE [SizeBytes] < 0;

                    UPDATE [recruitment].[ApplicationFeedbackRecords]
                    SET [Rating] = NULL
                    WHERE [Rating] < 0 OR [Rating] > 5;

                    UPDATE [recruitment].[OnboardingOffers]
                    SET [AnnualCtc] = 0
                    WHERE [AnnualCtc] < 0;

                    UPDATE [recruitment].[OnboardingWizardDrafts]
                    SET [CurrentStep] = CASE WHEN [CurrentStep] < 1 THEN 1 ELSE 9 END
                    WHERE [CurrentStep] < 1 OR [CurrentStep] > 9;
                    """);
            }

            migrationBuilder.CreateIndex(
                name: "IX_SupportTickets_EmployeeId",
                schema: "platform",
                table: "SupportTickets",
                column: "EmployeeId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SupportTickets_Status",
                schema: "platform",
                table: "SupportTickets",
                sql: "[Status] IN ('Open', 'In Progress', 'InProgress', 'Resolved', 'Closed')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ShiftDefinitions_Minutes",
                schema: "workforce",
                table: "ShiftDefinitions",
                sql: "[BreakMinutes] >= 0 AND [GraceMinutes] >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_PolicyAcknowledgements_PolicyId",
                schema: "platform",
                table: "PolicyAcknowledgements",
                column: "PolicyId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_OnDutyRequests_Dates",
                schema: "workforce",
                table: "OnDutyRequests",
                sql: "[ToDate] >= [FromDate]");

            migrationBuilder.CreateIndex(
                name: "IX_OnboardingWizardDrafts_ApplicationId",
                schema: "recruitment",
                table: "OnboardingWizardDrafts",
                column: "ApplicationId");

            migrationBuilder.CreateIndex(
                name: "IX_OnboardingWizardDrafts_CandidateId",
                schema: "recruitment",
                table: "OnboardingWizardDrafts",
                column: "CandidateId");

            migrationBuilder.CreateIndex(
                name: "IX_OnboardingWizardDrafts_EmployeeId",
                schema: "recruitment",
                table: "OnboardingWizardDrafts",
                column: "EmployeeId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_OnboardingWizardDrafts_Step",
                schema: "recruitment",
                table: "OnboardingWizardDrafts",
                sql: "[CurrentStep] BETWEEN 1 AND 9");

            migrationBuilder.CreateIndex(
                name: "IX_OnboardingOffers_ApplicationId",
                schema: "recruitment",
                table: "OnboardingOffers",
                column: "ApplicationId");

            migrationBuilder.CreateIndex(
                name: "IX_OnboardingOffers_CandidateId",
                schema: "recruitment",
                table: "OnboardingOffers",
                column: "CandidateId");

            migrationBuilder.CreateIndex(
                name: "IX_OnboardingOffers_LinkedEmployeeId",
                schema: "recruitment",
                table: "OnboardingOffers",
                column: "LinkedEmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_OnboardingOffers_ReportingManagerEmployeeId",
                schema: "recruitment",
                table: "OnboardingOffers",
                column: "ReportingManagerEmployeeId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_OnboardingOffers_AnnualCtc",
                schema: "recruitment",
                table: "OnboardingOffers",
                sql: "[AnnualCtc] >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_LoanSureties_LoanId",
                schema: "payroll",
                table: "LoanSureties",
                column: "LoanId");

            migrationBuilder.CreateIndex(
                name: "IX_LoanClearanceRecords_LoanId",
                schema: "payroll",
                table: "LoanClearanceRecords",
                column: "LoanId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_LoanClearanceRecords_Amount",
                schema: "payroll",
                table: "LoanClearanceRecords",
                sql: "[AmountPaid] > 0");

            migrationBuilder.CreateIndex(
                name: "IX_LoanApprovalActions_LoanId",
                schema: "payroll",
                table: "LoanApprovalActions",
                column: "LoanId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_LoanApprovalActions_StepOrder",
                schema: "payroll",
                table: "LoanApprovalActions",
                sql: "[StepOrder] >= 1");

            migrationBuilder.CreateIndex(
                name: "IX_LeaveRequestDays_EmployeeId",
                schema: "workforce",
                table: "LeaveRequestDays",
                column: "EmployeeId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_LeaveRequestDays_Portion",
                schema: "workforce",
                table: "LeaveRequestDays",
                sql: "[Portion] > 0 AND [Portion] <= 1");

            migrationBuilder.CreateIndex(
                name: "IX_LeaveRequestComments_RequestId",
                schema: "workforce",
                table: "LeaveRequestComments",
                column: "RequestId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_LeavePolicies_CarryForward",
                schema: "workforce",
                table: "LeavePolicies",
                sql: "[CarryForwardCap] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_LeavePolicies_Entitlement",
                schema: "workforce",
                table: "LeavePolicies",
                sql: "[AnnualEntitlement] >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_LeaveCredits_ConsumedByAdjustmentId",
                schema: "workforce",
                table: "LeaveCredits",
                column: "ConsumedByAdjustmentId");

            migrationBuilder.CreateIndex(
                name: "IX_LeaveCredits_EmployeeId",
                schema: "workforce",
                table: "LeaveCredits",
                column: "EmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_LeaveCredits_PolicyId",
                schema: "workforce",
                table: "LeaveCredits",
                column: "PolicyId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_LeaveCredits_Dates",
                schema: "workforce",
                table: "LeaveCredits",
                sql: "[ExpiresOn] >= [EarnedOn]");

            migrationBuilder.AddCheckConstraint(
                name: "CK_LeaveCredits_Days",
                schema: "workforce",
                table: "LeaveCredits",
                sql: "[Days] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_LeaveBalances_Entitled",
                schema: "workforce",
                table: "LeaveBalances",
                sql: "[Entitled] >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_LeaveAdjustments_EmployeeId",
                schema: "workforce",
                table: "LeaveAdjustments",
                column: "EmployeeId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_LeaveAdjustments_Days",
                schema: "workforce",
                table: "LeaveAdjustments",
                sql: "[Days] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_GatePasses_Dates",
                schema: "workforce",
                table: "GatePasses",
                sql: "[ToDate] >= [FromDate]");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeSkills_EmployeeId",
                schema: "employee",
                table: "EmployeeSkills",
                column: "EmployeeId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EmployeeSkills_YearsExperience",
                schema: "employee",
                table: "EmployeeSkills",
                sql: "[YearsExperience] IS NULL OR [YearsExperience] >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_ApplicationFeedbackRecords_ApplicationId",
                schema: "recruitment",
                table: "ApplicationFeedbackRecords",
                column: "ApplicationId");

            migrationBuilder.CreateIndex(
                name: "IX_ApplicationFeedbackRecords_AssignedHrEmployeeId",
                schema: "recruitment",
                table: "ApplicationFeedbackRecords",
                column: "AssignedHrEmployeeId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ApplicationFeedbackRecords_Rating",
                schema: "recruitment",
                table: "ApplicationFeedbackRecords",
                sql: "[Rating] IS NULL OR [Rating] BETWEEN 0 AND 5");

            migrationBuilder.CreateIndex(
                name: "IX_ApplicationDocuments_ApplicationId",
                schema: "recruitment",
                table: "ApplicationDocuments",
                column: "ApplicationId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ApplicationDocuments_Size",
                schema: "recruitment",
                table: "ApplicationDocuments",
                sql: "[SizeBytes] >= 0");

            migrationBuilder.AddForeignKey(
                name: "FK_ApplicationDocuments_Applications_ApplicationId",
                schema: "recruitment",
                table: "ApplicationDocuments",
                column: "ApplicationId",
                principalSchema: "recruitment",
                principalTable: "Applications",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ApplicationFeedbackRecords_Applications_ApplicationId",
                schema: "recruitment",
                table: "ApplicationFeedbackRecords",
                column: "ApplicationId",
                principalSchema: "recruitment",
                principalTable: "Applications",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ApplicationFeedbackRecords_Employees_AssignedHrEmployeeId",
                schema: "recruitment",
                table: "ApplicationFeedbackRecords",
                column: "AssignedHrEmployeeId",
                principalSchema: "employee",
                principalTable: "Employees",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Employees_Candidates_CandidateId",
                schema: "employee",
                table: "Employees",
                column: "CandidateId",
                principalSchema: "recruitment",
                principalTable: "Candidates",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeSkills_Employees_EmployeeId",
                schema: "employee",
                table: "EmployeeSkills",
                column: "EmployeeId",
                principalSchema: "employee",
                principalTable: "Employees",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LeaveAdjustments_Employees_EmployeeId",
                schema: "workforce",
                table: "LeaveAdjustments",
                column: "EmployeeId",
                principalSchema: "employee",
                principalTable: "Employees",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LeaveCredits_Employees_EmployeeId",
                schema: "workforce",
                table: "LeaveCredits",
                column: "EmployeeId",
                principalSchema: "employee",
                principalTable: "Employees",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LeaveCredits_LeaveAdjustments_ConsumedByAdjustmentId",
                schema: "workforce",
                table: "LeaveCredits",
                column: "ConsumedByAdjustmentId",
                principalSchema: "workforce",
                principalTable: "LeaveAdjustments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LeaveCredits_LeavePolicies_PolicyId",
                schema: "workforce",
                table: "LeaveCredits",
                column: "PolicyId",
                principalSchema: "workforce",
                principalTable: "LeavePolicies",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LeaveRequestComments_LeaveRequests_RequestId",
                schema: "workforce",
                table: "LeaveRequestComments",
                column: "RequestId",
                principalSchema: "workforce",
                principalTable: "LeaveRequests",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LeaveRequestDays_Employees_EmployeeId",
                schema: "workforce",
                table: "LeaveRequestDays",
                column: "EmployeeId",
                principalSchema: "employee",
                principalTable: "Employees",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LoanApprovalActions_Loans_LoanId",
                schema: "payroll",
                table: "LoanApprovalActions",
                column: "LoanId",
                principalSchema: "payroll",
                principalTable: "Loans",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LoanClearanceRecords_Loans_LoanId",
                schema: "payroll",
                table: "LoanClearanceRecords",
                column: "LoanId",
                principalSchema: "payroll",
                principalTable: "Loans",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LoanSureties_Loans_LoanId",
                schema: "payroll",
                table: "LoanSureties",
                column: "LoanId",
                principalSchema: "payroll",
                principalTable: "Loans",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_OnboardingOffers_Applications_ApplicationId",
                schema: "recruitment",
                table: "OnboardingOffers",
                column: "ApplicationId",
                principalSchema: "recruitment",
                principalTable: "Applications",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_OnboardingOffers_Candidates_CandidateId",
                schema: "recruitment",
                table: "OnboardingOffers",
                column: "CandidateId",
                principalSchema: "recruitment",
                principalTable: "Candidates",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_OnboardingOffers_Employees_LinkedEmployeeId",
                schema: "recruitment",
                table: "OnboardingOffers",
                column: "LinkedEmployeeId",
                principalSchema: "employee",
                principalTable: "Employees",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_OnboardingOffers_Employees_ReportingManagerEmployeeId",
                schema: "recruitment",
                table: "OnboardingOffers",
                column: "ReportingManagerEmployeeId",
                principalSchema: "employee",
                principalTable: "Employees",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_OnboardingWizardDrafts_Applications_ApplicationId",
                schema: "recruitment",
                table: "OnboardingWizardDrafts",
                column: "ApplicationId",
                principalSchema: "recruitment",
                principalTable: "Applications",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_OnboardingWizardDrafts_Candidates_CandidateId",
                schema: "recruitment",
                table: "OnboardingWizardDrafts",
                column: "CandidateId",
                principalSchema: "recruitment",
                principalTable: "Candidates",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_OnboardingWizardDrafts_Employees_EmployeeId",
                schema: "recruitment",
                table: "OnboardingWizardDrafts",
                column: "EmployeeId",
                principalSchema: "employee",
                principalTable: "Employees",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_PolicyAcknowledgements_Policies_PolicyId",
                schema: "platform",
                table: "PolicyAcknowledgements",
                column: "PolicyId",
                principalSchema: "platform",
                principalTable: "Policies",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_SupportTickets_Employees_EmployeeId",
                schema: "platform",
                table: "SupportTickets",
                column: "EmployeeId",
                principalSchema: "employee",
                principalTable: "Employees",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ApplicationDocuments_Applications_ApplicationId",
                schema: "recruitment",
                table: "ApplicationDocuments");

            migrationBuilder.DropForeignKey(
                name: "FK_ApplicationFeedbackRecords_Applications_ApplicationId",
                schema: "recruitment",
                table: "ApplicationFeedbackRecords");

            migrationBuilder.DropForeignKey(
                name: "FK_ApplicationFeedbackRecords_Employees_AssignedHrEmployeeId",
                schema: "recruitment",
                table: "ApplicationFeedbackRecords");

            migrationBuilder.DropForeignKey(
                name: "FK_Employees_Candidates_CandidateId",
                schema: "employee",
                table: "Employees");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeSkills_Employees_EmployeeId",
                schema: "employee",
                table: "EmployeeSkills");

            migrationBuilder.DropForeignKey(
                name: "FK_LeaveAdjustments_Employees_EmployeeId",
                schema: "workforce",
                table: "LeaveAdjustments");

            migrationBuilder.DropForeignKey(
                name: "FK_LeaveCredits_Employees_EmployeeId",
                schema: "workforce",
                table: "LeaveCredits");

            migrationBuilder.DropForeignKey(
                name: "FK_LeaveCredits_LeaveAdjustments_ConsumedByAdjustmentId",
                schema: "workforce",
                table: "LeaveCredits");

            migrationBuilder.DropForeignKey(
                name: "FK_LeaveCredits_LeavePolicies_PolicyId",
                schema: "workforce",
                table: "LeaveCredits");

            migrationBuilder.DropForeignKey(
                name: "FK_LeaveRequestComments_LeaveRequests_RequestId",
                schema: "workforce",
                table: "LeaveRequestComments");

            migrationBuilder.DropForeignKey(
                name: "FK_LeaveRequestDays_Employees_EmployeeId",
                schema: "workforce",
                table: "LeaveRequestDays");

            migrationBuilder.DropForeignKey(
                name: "FK_LoanApprovalActions_Loans_LoanId",
                schema: "payroll",
                table: "LoanApprovalActions");

            migrationBuilder.DropForeignKey(
                name: "FK_LoanClearanceRecords_Loans_LoanId",
                schema: "payroll",
                table: "LoanClearanceRecords");

            migrationBuilder.DropForeignKey(
                name: "FK_LoanSureties_Loans_LoanId",
                schema: "payroll",
                table: "LoanSureties");

            migrationBuilder.DropForeignKey(
                name: "FK_OnboardingOffers_Applications_ApplicationId",
                schema: "recruitment",
                table: "OnboardingOffers");

            migrationBuilder.DropForeignKey(
                name: "FK_OnboardingOffers_Candidates_CandidateId",
                schema: "recruitment",
                table: "OnboardingOffers");

            migrationBuilder.DropForeignKey(
                name: "FK_OnboardingOffers_Employees_LinkedEmployeeId",
                schema: "recruitment",
                table: "OnboardingOffers");

            migrationBuilder.DropForeignKey(
                name: "FK_OnboardingOffers_Employees_ReportingManagerEmployeeId",
                schema: "recruitment",
                table: "OnboardingOffers");

            migrationBuilder.DropForeignKey(
                name: "FK_OnboardingWizardDrafts_Applications_ApplicationId",
                schema: "recruitment",
                table: "OnboardingWizardDrafts");

            migrationBuilder.DropForeignKey(
                name: "FK_OnboardingWizardDrafts_Candidates_CandidateId",
                schema: "recruitment",
                table: "OnboardingWizardDrafts");

            migrationBuilder.DropForeignKey(
                name: "FK_OnboardingWizardDrafts_Employees_EmployeeId",
                schema: "recruitment",
                table: "OnboardingWizardDrafts");

            migrationBuilder.DropForeignKey(
                name: "FK_PolicyAcknowledgements_Policies_PolicyId",
                schema: "platform",
                table: "PolicyAcknowledgements");

            migrationBuilder.DropForeignKey(
                name: "FK_SupportTickets_Employees_EmployeeId",
                schema: "platform",
                table: "SupportTickets");

            migrationBuilder.DropIndex(
                name: "IX_SupportTickets_EmployeeId",
                schema: "platform",
                table: "SupportTickets");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SupportTickets_Status",
                schema: "platform",
                table: "SupportTickets");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ShiftDefinitions_Minutes",
                schema: "workforce",
                table: "ShiftDefinitions");

            migrationBuilder.DropIndex(
                name: "IX_PolicyAcknowledgements_PolicyId",
                schema: "platform",
                table: "PolicyAcknowledgements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OnDutyRequests_Dates",
                schema: "workforce",
                table: "OnDutyRequests");

            migrationBuilder.DropIndex(
                name: "IX_OnboardingWizardDrafts_ApplicationId",
                schema: "recruitment",
                table: "OnboardingWizardDrafts");

            migrationBuilder.DropIndex(
                name: "IX_OnboardingWizardDrafts_CandidateId",
                schema: "recruitment",
                table: "OnboardingWizardDrafts");

            migrationBuilder.DropIndex(
                name: "IX_OnboardingWizardDrafts_EmployeeId",
                schema: "recruitment",
                table: "OnboardingWizardDrafts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OnboardingWizardDrafts_Step",
                schema: "recruitment",
                table: "OnboardingWizardDrafts");

            migrationBuilder.DropIndex(
                name: "IX_OnboardingOffers_ApplicationId",
                schema: "recruitment",
                table: "OnboardingOffers");

            migrationBuilder.DropIndex(
                name: "IX_OnboardingOffers_CandidateId",
                schema: "recruitment",
                table: "OnboardingOffers");

            migrationBuilder.DropIndex(
                name: "IX_OnboardingOffers_LinkedEmployeeId",
                schema: "recruitment",
                table: "OnboardingOffers");

            migrationBuilder.DropIndex(
                name: "IX_OnboardingOffers_ReportingManagerEmployeeId",
                schema: "recruitment",
                table: "OnboardingOffers");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OnboardingOffers_AnnualCtc",
                schema: "recruitment",
                table: "OnboardingOffers");

            migrationBuilder.DropIndex(
                name: "IX_LoanSureties_LoanId",
                schema: "payroll",
                table: "LoanSureties");

            migrationBuilder.DropIndex(
                name: "IX_LoanClearanceRecords_LoanId",
                schema: "payroll",
                table: "LoanClearanceRecords");

            migrationBuilder.DropCheckConstraint(
                name: "CK_LoanClearanceRecords_Amount",
                schema: "payroll",
                table: "LoanClearanceRecords");

            migrationBuilder.DropIndex(
                name: "IX_LoanApprovalActions_LoanId",
                schema: "payroll",
                table: "LoanApprovalActions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_LoanApprovalActions_StepOrder",
                schema: "payroll",
                table: "LoanApprovalActions");

            migrationBuilder.DropIndex(
                name: "IX_LeaveRequestDays_EmployeeId",
                schema: "workforce",
                table: "LeaveRequestDays");

            migrationBuilder.DropCheckConstraint(
                name: "CK_LeaveRequestDays_Portion",
                schema: "workforce",
                table: "LeaveRequestDays");

            migrationBuilder.DropIndex(
                name: "IX_LeaveRequestComments_RequestId",
                schema: "workforce",
                table: "LeaveRequestComments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_LeavePolicies_CarryForward",
                schema: "workforce",
                table: "LeavePolicies");

            migrationBuilder.DropCheckConstraint(
                name: "CK_LeavePolicies_Entitlement",
                schema: "workforce",
                table: "LeavePolicies");

            migrationBuilder.DropIndex(
                name: "IX_LeaveCredits_ConsumedByAdjustmentId",
                schema: "workforce",
                table: "LeaveCredits");

            migrationBuilder.DropIndex(
                name: "IX_LeaveCredits_EmployeeId",
                schema: "workforce",
                table: "LeaveCredits");

            migrationBuilder.DropIndex(
                name: "IX_LeaveCredits_PolicyId",
                schema: "workforce",
                table: "LeaveCredits");

            migrationBuilder.DropCheckConstraint(
                name: "CK_LeaveCredits_Dates",
                schema: "workforce",
                table: "LeaveCredits");

            migrationBuilder.DropCheckConstraint(
                name: "CK_LeaveCredits_Days",
                schema: "workforce",
                table: "LeaveCredits");

            migrationBuilder.DropCheckConstraint(
                name: "CK_LeaveBalances_Entitled",
                schema: "workforce",
                table: "LeaveBalances");

            migrationBuilder.DropIndex(
                name: "IX_LeaveAdjustments_EmployeeId",
                schema: "workforce",
                table: "LeaveAdjustments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_LeaveAdjustments_Days",
                schema: "workforce",
                table: "LeaveAdjustments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_GatePasses_Dates",
                schema: "workforce",
                table: "GatePasses");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeSkills_EmployeeId",
                schema: "employee",
                table: "EmployeeSkills");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EmployeeSkills_YearsExperience",
                schema: "employee",
                table: "EmployeeSkills");

            migrationBuilder.DropIndex(
                name: "IX_ApplicationFeedbackRecords_ApplicationId",
                schema: "recruitment",
                table: "ApplicationFeedbackRecords");

            migrationBuilder.DropIndex(
                name: "IX_ApplicationFeedbackRecords_AssignedHrEmployeeId",
                schema: "recruitment",
                table: "ApplicationFeedbackRecords");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ApplicationFeedbackRecords_Rating",
                schema: "recruitment",
                table: "ApplicationFeedbackRecords");

            migrationBuilder.DropIndex(
                name: "IX_ApplicationDocuments_ApplicationId",
                schema: "recruitment",
                table: "ApplicationDocuments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ApplicationDocuments_Size",
                schema: "recruitment",
                table: "ApplicationDocuments");

            migrationBuilder.AlterColumn<long>(
                name: "EmployeeId",
                schema: "platform",
                table: "SupportTickets",
                type: "bigint",
                nullable: false,
                defaultValue: 0L,
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true);
        }
    }
}
