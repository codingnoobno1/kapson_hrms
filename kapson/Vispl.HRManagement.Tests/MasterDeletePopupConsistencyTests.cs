using System.Reflection;
using Vispl.HRManagement.BM.Admin;
using Vispl.HRManagement.DL.ITF.Employee;
using Vispl.HRManagement.DL.ITF.Workforce;
using Vispl.HRManagement.VO.Workforce;
using Xunit;

namespace Vispl.HRManagement.Tests;

/// <summary>
/// Guarantees that every HR Portal master/configuration screen with a delete, unlink, or remove
/// action uses the shared <c>HrDeletePopup</c> component (Warning / No / Yes) consistently, and
/// that Shift deletion enforces default-shift and active-assignment safety rules.
/// </summary>
public sealed class MasterDeletePopupConsistencyTests
{
    private static string ResolveUiDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "Vispl.HRManagement.UI");
            if (Directory.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate Vispl.HRManagement.UI project directory.");
    }

    [Theory]
    [InlineData("HrMasterDetail.razor")]
    [InlineData("HrDesignations.razor")]
    [InlineData("HrAllowanceDeduction.razor")]
    [InlineData("HrGrades.razor")]
    [InlineData("HrGradeSalary.razor")]
    [InlineData("HrShifts.razor")]
    [InlineData("HrLinkEmployeeShift.razor")]
    [InlineData("HrHolidays.razor")]
    [InlineData("HrLeaveTypes.razor")]
    [InlineData("HrStateCityLink.razor")]
    [InlineData("HrBankAccounts.razor")]
    public void Every_master_screen_uses_shared_HrDeletePopup(string pageFile)
    {
        var uiDir = ResolveUiDir();
        var path = Path.Combine(uiDir, "Components", "Hr", "Pages", pageFile);
        Assert.True(File.Exists(path), $"Expected master page at {path}.");

        var markup = File.ReadAllText(path);
        Assert.Contains("<HrDeletePopup", markup, StringComparison.Ordinal);
        Assert.DoesNotContain("hr-modal-small", markup, StringComparison.Ordinal);
    }

    [Fact]
    public void HrDeletePopup_renders_consistent_warning_header_and_no_yes_buttons_and_js_handles_alertdialog()
    {
        var uiDir = ResolveUiDir();
        var popup = File.ReadAllText(Path.Combine(uiDir, "Components", "Hr", "Shared", "HrDeletePopup.razor"));
        Assert.Contains("<h2><HrIcon Name=\"alert\" Size=\"18\" /> Warning</h2>", popup, StringComparison.Ordinal);
        Assert.Contains("data-master-cancel=\"true\"", popup, StringComparison.Ordinal);
        Assert.Contains("Are you sure you want to @ActionVerb <strong>@Name</strong>?", popup, StringComparison.Ordinal);

        var formsJs = File.ReadAllText(Path.Combine(uiDir, "wwwroot", "hr-master-forms.js"));
        Assert.Contains("role=\"alertdialog\"", formsJs, StringComparison.Ordinal);
        Assert.Contains("role') === 'alertdialog'", formsJs, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Shift_delete_blocks_default_and_assigned_shifts_and_deletes_unused_shift()
    {
        var repo = new FakeShiftRepository();
        repo.Definitions.Add(new ShiftDefinitionRecord(
            1, "kapson", "GENERAL", "General Shift", new TimeOnly(9, 0), new TimeOnly(18, 0),
            30, 10, "NYYYYYN", false, IsDefault: true, IsActive: true));
        repo.Definitions.Add(new ShiftDefinitionRecord(
            2, "kapson", "NIGHT", "Night Shift", new TimeOnly(22, 0), new TimeOnly(6, 0),
            30, 10, "NYYYYYN", true, IsDefault: false, IsActive: true));
        repo.Definitions.Add(new ShiftDefinitionRecord(
            3, "kapson", "TEMP", "Temp Shift", new TimeOnly(10, 0), new TimeOnly(19, 0),
            30, 10, "NYYYYYN", false, IsDefault: false, IsActive: true));
        repo.AssignmentCounts[2] = 3;

        var service = new ShiftConfigurationService(repo, DispatchProxy.Create<IEmployeeRepository, ThrowingProxy>());

        var defaultEx = await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeleteDefinitionAsync("kapson", 1));
        Assert.Contains("default shift", defaultEx.Message, StringComparison.OrdinalIgnoreCase);

        var assignedEx = await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeleteDefinitionAsync("kapson", 2));
        Assert.Contains("In use by 3 shift assignments", assignedEx.Message, StringComparison.OrdinalIgnoreCase);

        await service.DeleteDefinitionAsync("kapson", 3);
        Assert.Equal(3L, repo.DeletedDefinitionId);
    }

    private sealed class FakeShiftRepository : IShiftRepository
    {
        public List<ShiftDefinitionRecord> Definitions { get; } = [];
        public Dictionary<long, int> AssignmentCounts { get; } = [];
        public long? DeletedDefinitionId { get; private set; }

        public Task<IReadOnlyList<ShiftDefinitionRecord>> GetDefinitionsAsync(
            string tenantKey, bool activeOnly = true, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ShiftDefinitionRecord>>(Definitions);

        public Task<ShiftDefinitionRecord?> GetDefinitionAsync(
            string tenantKey, long definitionId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Definitions.FirstOrDefault(x => x.Id == definitionId));

        public Task<ShiftDefinitionRecord?> GetDefaultDefinitionAsync(
            string tenantKey, CancellationToken cancellationToken = default) =>
            Task.FromResult(Definitions.FirstOrDefault(x => x.IsDefault));

        public Task<long> UpsertDefinitionAsync(
            ShiftDefinitionRecord definition, CancellationToken cancellationToken = default) =>
            Task.FromResult(definition.Id);

        public Task<int> CountAssignmentsForDefinitionAsync(
            string tenantKey, long definitionId, CancellationToken cancellationToken = default) =>
            Task.FromResult(AssignmentCounts.GetValueOrDefault(definitionId));

        public Task<bool> DeleteDefinitionAsync(
            string tenantKey, long definitionId, CancellationToken cancellationToken = default)
        {
            DeletedDefinitionId = definitionId;
            return Task.FromResult(true);
        }

        public Task<IReadOnlyList<ShiftAssignmentRecord>> GetAssignmentsAsync(
            string tenantKey, IReadOnlyList<long> employeeIds, DateOnly from, DateOnly to,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ShiftAssignmentRecord>>([]);

        public Task<long> AddAssignmentAsync(
            ShiftAssignmentRecord assignment, CancellationToken cancellationToken = default) =>
            Task.FromResult(1L);

        public Task RemoveAssignmentAsync(
            string tenantKey, long assignmentId, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    public class ThrowingProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            throw new NotSupportedException($"Unexpected call to {targetMethod?.Name}.");
    }
}
