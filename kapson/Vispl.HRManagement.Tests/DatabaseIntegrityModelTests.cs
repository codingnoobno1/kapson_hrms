using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Vispl.HRManagement.BM.ITF.Mobile;
using Vispl.HRManagement.BM.Mobile;
using Vispl.HRManagement.Contracts.Mobile.Operations;
using Vispl.HRManagement.Contracts.Mobile.Shared;
using Vispl.HRManagement.DL.ITF.Admin;
using Vispl.HRManagement.DL.Shared;
using Vispl.HRManagement.VO.Admin;
using Xunit;

namespace Vispl.HRManagement.Tests;

/// <summary>
/// Verifies SQL Server database-level relational integrity configured on <see cref="HrManagementDbContext"/>:
/// every entity has a primary key, all 63 foreign keys (including the 23 added across Figma/domain tables)
/// enforce NO ACTION / Restrict without cascade cycles, all 56 CHECK constraints are registered,
/// the EF migration snapshot is in sync, and non-employee support tickets persist NULL rather than 0.
/// </summary>
public sealed class DatabaseIntegrityModelTests
{
    private static HrManagementDbContext CreateSqlServerModelContext()
    {
        var options = new DbContextOptionsBuilder<HrManagementDbContext>()
            .UseSqlServer("Server=.;Database=VisplHRManagement_ModelOnly;Trusted_Connection=True;")
            .Options;
        return new HrManagementDbContext(options);
    }

    [Fact]
    public void Every_entity_in_hr_db_context_has_a_primary_key()
    {
        using var db = CreateSqlServerModelContext();
        var entities = db.Model.GetEntityTypes().ToList();

        Assert.True(entities.Count >= 70, $"Expected at least 70 tables, found {entities.Count}.");
        foreach (var entity in entities)
        {
            Assert.NotNull(entity.FindPrimaryKey());
        }
    }

    [Fact]
    public void All_63_foreign_keys_are_configured_with_restrict_delete_behavior()
    {
        using var db = CreateSqlServerModelContext();
        var foreignKeys = db.Model.GetEntityTypes()
            .SelectMany(e => e.GetForeignKeys())
            .ToList();

        Assert.Equal(63, foreignKeys.Count);
        Assert.All(foreignKeys, fk => Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior));

        var fkPairs = foreignKeys
            .Select(fk => $"{fk.DeclaringEntityType.GetSchema()}.{fk.DeclaringEntityType.GetTableName()}({string.Join(",", fk.Properties.Select(p => p.Name))})->{fk.PrincipalEntityType.GetSchema()}.{fk.PrincipalEntityType.GetTableName()}")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        string[] requiredNewFks =
        [
            "employee.Employees(CandidateId)->recruitment.Candidates",
            "employee.EmployeeSkills(EmployeeId)->employee.Employees",
            "payroll.LoanSureties(LoanId)->payroll.Loans",
            "payroll.LoanApprovalActions(LoanId)->payroll.Loans",
            "payroll.LoanClearanceRecords(LoanId)->payroll.Loans",
            "workforce.LeaveRequestDays(EmployeeId)->employee.Employees",
            "workforce.LeaveRequestComments(RequestId)->workforce.LeaveRequests",
            "workforce.LeaveCredits(EmployeeId)->employee.Employees",
            "workforce.LeaveCredits(PolicyId)->workforce.LeavePolicies",
            "workforce.LeaveCredits(ConsumedByAdjustmentId)->workforce.LeaveAdjustments",
            "workforce.LeaveAdjustments(EmployeeId)->employee.Employees",
            "recruitment.ApplicationDocuments(ApplicationId)->recruitment.Applications",
            "recruitment.ApplicationFeedbackRecords(ApplicationId)->recruitment.Applications",
            "recruitment.ApplicationFeedbackRecords(AssignedHrEmployeeId)->employee.Employees",
            "recruitment.OnboardingOffers(ApplicationId)->recruitment.Applications",
            "recruitment.OnboardingOffers(CandidateId)->recruitment.Candidates",
            "recruitment.OnboardingOffers(LinkedEmployeeId)->employee.Employees",
            "recruitment.OnboardingOffers(ReportingManagerEmployeeId)->employee.Employees",
            "recruitment.OnboardingWizardDrafts(ApplicationId)->recruitment.Applications",
            "recruitment.OnboardingWizardDrafts(CandidateId)->recruitment.Candidates",
            "recruitment.OnboardingWizardDrafts(EmployeeId)->employee.Employees",
            "platform.PolicyAcknowledgements(PolicyId)->platform.Policies",
            "platform.SupportTickets(EmployeeId)->employee.Employees"
        ];

        foreach (var expected in requiredNewFks)
        {
            Assert.Contains(expected, fkPairs);
        }
    }

    [Fact]
    public void All_56_check_constraints_are_registered_on_hr_db_context()
    {
        using var db = CreateSqlServerModelContext();
        var designModel = db.GetService<IDesignTimeModel>().Model;
        var checkNames = designModel.GetEntityTypes()
            .SelectMany(e => e.GetCheckConstraints())
            .Select(c => c.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.Equal(56, checkNames.Count);

        string[] requiredNewChecks =
        [
            "CK_EmployeeSkills_YearsExperience",
            "CK_SupportTickets_Status",
            "CK_LeavePolicies_Entitlement",
            "CK_LeavePolicies_CarryForward",
            "CK_LeaveBalances_Entitled",
            "CK_LeaveRequestDays_Portion",
            "CK_LeaveCredits_Days",
            "CK_LeaveCredits_Dates",
            "CK_LeaveAdjustments_Days",
            "CK_GatePasses_Dates",
            "CK_OnDutyRequests_Dates",
            "CK_ShiftDefinitions_Minutes",
            "CK_LoanApprovalActions_StepOrder",
            "CK_LoanClearanceRecords_Amount",
            "CK_ApplicationDocuments_Size",
            "CK_ApplicationFeedbackRecords_Rating",
            "CK_OnboardingOffers_AnnualCtc",
            "CK_OnboardingWizardDrafts_Step"
        ];

        foreach (var expected in requiredNewChecks)
        {
            Assert.Contains(expected, checkNames);
        }
    }

    [Fact]
    public void Support_tickets_employee_id_is_nullable_and_migration_snapshot_has_no_drift()
    {
        using var db = CreateSqlServerModelContext();
        var supportTicketType = db.Model.FindEntityType(typeof(SupportTicketEntity));
        Assert.NotNull(supportTicketType);

        var empIdProp = supportTicketType!.FindProperty(nameof(SupportTicketEntity.EmployeeId));
        Assert.NotNull(empIdProp);
        Assert.True(empIdProp!.IsNullable, "SupportTickets.EmployeeId must be nullable so HR Admin tickets store NULL instead of 0.");

        Assert.False(
            db.Database.HasPendingModelChanges(),
            "HrManagementDbContext has pending model changes without a matching EF Core migration.");
    }

    [Fact]
    public async Task HrSupportTicketService_stores_null_employee_id_for_non_employee_admin_and_preserves_valid_id()
    {
        var repo = new InMemorySupportTicketRepository();
        var audit = new NoopHrAuditService();
        var service = new HrSupportTicketService(repo, audit);

        var adminCaller = new MobileCallerContext("kapson", "hr-admin-1", null, Array.Empty<string>(), "corr-1");
        var adminTicket = await service.CreateAsync(
            adminCaller,
            new CreateHrSupportTicketRequest { EmployeeId = null, Subject = "Printer offline", Description = "Sector 17 desk" },
            CancellationToken.None);

        Assert.Null(adminTicket.EmployeeId);
        Assert.Null(repo.Created[0].EmployeeId);

        var zeroReqTicket = await service.CreateAsync(
            adminCaller,
            new CreateHrSupportTicketRequest { EmployeeId = 0, Subject = "Badge issue", Description = "Needs reset" },
            CancellationToken.None);

        Assert.Null(zeroReqTicket.EmployeeId);
        Assert.Null(repo.Created[1].EmployeeId);

        var employeeCaller = new MobileCallerContext("kapson", "emp-user-42", "42", Array.Empty<string>(), "corr-2");
        var empTicket = await service.CreateAsync(
            employeeCaller,
            new CreateHrSupportTicketRequest { EmployeeId = null, Subject = "Payslip query", Description = "Check HRA" },
            CancellationToken.None);

        Assert.Equal(42L, empTicket.EmployeeId);
        Assert.Equal(42L, repo.Created[2].EmployeeId);
    }

    private sealed class InMemorySupportTicketRepository : ISupportTicketRepository
    {
        public List<SupportTicketRecord> Created { get; } = [];

        public Task<IReadOnlyList<SupportTicketRecord>> ListAsync(
            string tenantKey, long? employeeId, string? status, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SupportTicketRecord>>(Created);

        public Task<long> CreateAsync(SupportTicketRecord record, CancellationToken cancellationToken = default)
        {
            var id = Created.Count + 1;
            Created.Add(record with { Id = id });
            return Task.FromResult<long>(id);
        }

        public Task<SupportTicketRecord?> ResolveAsync(
            string tenantKey, long ticketId, string status, string? resolutionNotes,
            string? assignedToUserId, DateTimeOffset resolvedUtc, CancellationToken cancellationToken = default) =>
            Task.FromResult<SupportTicketRecord?>(null);
    }

    private sealed class NoopHrAuditService : IHrAuditService
    {
        public Task<IReadOnlyList<HrAuditLogDto>> QueryAsync(
            MobileCallerContext caller, string? entityName, string? entityId, int limit, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<HrAuditLogDto>>([]);

        public Task<MutationResultDto> RecordAsync(
            MobileCallerContext caller, CreateHrAuditLogRequest request, string? ipAddress, CancellationToken ct) =>
            Task.FromResult(new MutationResultDto("1", "Recorded", null, DateTimeOffset.UtcNow));

        public Task LogChangeAsync(
            MobileCallerContext caller, string schemaName, string entityName, string entityId,
            string action, object? oldValues, object? newValues, CancellationToken ct) =>
            Task.CompletedTask;
    }
}
