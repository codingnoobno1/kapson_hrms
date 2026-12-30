using Xunit;

namespace Vispl.HRManagement.Tests;

/// <summary>
/// Regression guards verifying exact client-locked Figma field, filter, and column parity
/// across Salary Generation (S06-S08), Link Allowances/Deductions with Grade, Employees
/// Salary Register (ref_18-ref_20), Loan &amp; Advance Report (ref_13-ref_15), and Employees
/// Explorer (92-new-employee-explorer.png).
/// </summary>
public sealed class SalaryAndReportsFigmaParityTests
{
    private static string PagesDir() =>
        Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..",
            "Vispl.HRManagement.UI", "Components", "Hr", "Pages"));

    private static string ReadPage(string fileName) =>
        File.ReadAllText(Path.Combine(PagesDir(), fileName));

    [Fact]
    public void PayrollGenerate_MatchesLockedFigmaHeadersAndButtons()
    {
        var razor = ReadPage("HrPayrollGenerate.razor");

        Assert.Contains("<th>Net Payable</th><th>Status</th><th>Actions</th>", razor);
        Assert.Contains("Generate Pending", razor);
        Assert.Contains("Transfer to Bank", razor);
        Assert.Contains("Mark as Paid", razor);
        Assert.Contains("href=\"@Href(\"reports/salary-register\")\">🕐 Salary History</a>", razor);
    }

    [Fact]
    public void SalaryRegister_HasLockedFigmaFiltersAndAllStatutoryColumns()
    {
        var razor = ReadPage("HrReportSalaryRegister.razor");

        Assert.Contains("DOJ DATE RANGE", razor);
        Assert.Contains("BANK NAME", razor);
        Assert.Contains("All Banks", razor);

        foreach (var header in new[]
                 {
                     "<th>UID</th>",
                     "<th>Father/Husband</th>",
                     "<th>Gender</th>",
                     "<th>IFSC Code</th>",
                     "<th>Account No.</th>",
                     "<th>Payable Salary</th>",
                     "<th>EPF Emp Share</th>",
                     "<th>EPF Emp Share 2</th>",
                     "<th>Emp Pension</th>",
                     "<th>Family Pension</th>",
                     "<th>LWF Emp Share</th>",
                     "<th>Admin Exp</th>",
                     "<th>TDS</th>",
                     "<th>Total Net Pay</th>"
                 })
        {
            Assert.Contains(header, razor);
        }
    }

    [Fact]
    public void LoanReport_UsesDesignationDropdownAndTenFigmaColumns()
    {
        var razor = ReadPage("HrReportLoans.razor");

        Assert.Contains("<option value=\"\">All Designations</option>", razor);
        Assert.DoesNotContain("<input type=\"text\" placeholder=\"All Designations\"", razor);
        Assert.Contains("<th>Total Advance</th><th>Advance Pending</th><th>Total Deduction</th><th>Loan Status</th><th>Advance Status</th>", razor);
        Assert.Contains("@inject ITenantService Tenants", razor);
    }

    [Fact]
    public void EmployeesExplorer_HasLockedFigmaSearchAndAdvancedFilters()
    {
        var razor = ReadPage("HrPeople.razor");

        Assert.Contains("Search by name, ID, or department...", razor);
        Assert.Contains("Advanced Filters", razor);
        Assert.Contains(">Department<", razor);
        Assert.Contains(">Designation<", razor);
        Assert.Contains(">Employee ID<", razor);
        Assert.Contains(">Gender<", razor);
        Assert.Contains(">Status<", razor);
        Assert.Contains("Reset", razor);
        Assert.Contains("Apply Filters", razor);
    }

    [Fact]
    public void GradeSalaryLink_HasConsistentModalIconsAndDeletePopup()
    {
        var razor = ReadPage("HrGradeSalary.razor");

        Assert.Contains("<HrDeletePopup", razor);
        Assert.Contains("<HrIcon Name=\"save\"", razor);
        Assert.Contains("Cancel", razor);
    }
}
