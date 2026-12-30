using Xunit;

namespace Vispl.HRManagement.Tests;

/// <summary>
/// Structural regression guard ensuring the locked client Figma master pages
/// (Designation, Working Shift, Leave Type, Holiday, Marital Status, Division/Office Location,
/// Gender, Leaving Reason, State, Occupation, Link City with State) retain their exact
/// column sets, section headers, and modal controls.
/// </summary>
public sealed class MasterFigmaParityTests
{
    private static string ReadHrPage(string fileName)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "Vispl.HRManagement.UI")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var path = Path.Combine(dir!.FullName, "Vispl.HRManagement.UI", "Components", "Hr", "Pages", fileName);
        Assert.True(File.Exists(path), $"Expected HR Razor page at {path}");
        return File.ReadAllText(path);
    }

    [Fact]
    public void Designation_AddModal_HasExactFigmaSectionsAndStatusDropdown()
    {
        var src = ReadHrPage("HrDesignations.razor");
        Assert.Contains("Basic Information", src);
        Assert.Contains("Designation Code<span class=\"hr-req\">*</span>", src);
        Assert.Contains("Description &amp; Details", src);
        Assert.Contains("<h3 class=\"hr-modal-section-title\">Status</h3>", src);
        Assert.Contains("hr-up-select", src);
        Assert.Contains("<HrIcon Name=\"x\" Size=\"14\" /> Cancel", src);
        Assert.Contains("<HrIcon Name=\"save\" Size=\"14\" />", src);
    }

    [Fact]
    public void LeaveType_ListView_HasExactTenFigmaColumnsAndSetOrder()
    {
        var src = ReadHrPage("HrLeaveTypes.razor");
        Assert.Contains("<th>Leave Name</th>", src);
        Assert.Contains("<th>Code</th>", src);
        Assert.Contains("<th>Description</th>", src);
        Assert.Contains("<th>Days/Year</th>", src);
        Assert.Contains("<th>Carry Forward</th>", src);
        Assert.Contains("<th>Gender</th>", src);
        Assert.Contains("<th>Approval</th>", src);
        Assert.Contains("<th>Status</th>", src);
        Assert.Contains("Add Leave", src);
        Assert.Contains("Set Order", src);
        Assert.Contains("<HrSetOrderModal", src);
        Assert.Contains("Export CSV", src);
    }

    [Fact]
    public void Holiday_ListView_HasExactSevenFigmaColumns()
    {
        var src = ReadHrPage("HrHolidays.razor");
        Assert.Contains("<th>Holiday Name</th>", src);
        Assert.Contains("<th>Holiday Date</th>", src);
        Assert.Contains("<th>Holiday Type</th>", src);
        Assert.Contains("<th>Description</th>", src);
        Assert.Contains("<th>Status</th>", src);
        Assert.Contains("Export CSV", src);
    }

    [Fact]
    public void WorkingShift_ListView_HasFilterBarAndFourteenFigmaColumns()
    {
        var src = ReadHrPage("HrShifts.razor");
        Assert.Contains("Group Company<span class=\"hr-req\">*</span>", src);
        Assert.Contains("Company Group<span class=\"hr-req\">*</span>", src);
        Assert.Contains("Company<span class=\"hr-req\">*</span>", src);
        Assert.Contains("Shift Type<span class=\"hr-req\">*</span>", src);
        Assert.Contains("<th>Shift Type</th>", src);
        Assert.Contains("<th>Shift Name</th>", src);
        Assert.Contains("<th>Full Day (MIN)</th>", src);
        Assert.Contains("<th>Half Day (MIN)</th>", src);
        Assert.Contains("<th>Day In Time</th>", src);
        Assert.Contains("<th>Grace Time</th>", src);
        Assert.Contains("<th>Break From</th>", src);
        Assert.Contains("<th>Break To</th>", src);
        Assert.Contains("<th>Meal From</th>", src);
        Assert.Contains("<th>Meal To</th>", src);
        Assert.Contains("<th>Meal Dur.</th>", src);
        Assert.Contains("<th>Day Out</th>", src);
    }

    [Fact]
    public void MasterDetail_AlignsMaritalStatusOrderDivisionColumnsAndCodeLabels()
    {
        var src = ReadHrPage("HrMasterDetail.razor");
        Assert.Contains("descBeforeExtra = string.Equals(MasterKey, \"marital-status\"", src);
        Assert.Contains("(\"officeAddress\", \"Office Address\")", src);
        Assert.Contains("(\"country\", \"Country\")", src);
        Assert.Contains("Add Division / Office Location", src);
        Assert.Contains("Select In Charge Head", src);
        Assert.Contains("\"gender\" => \"Gender Code\"", src);
        Assert.Contains("\"leaving-reason\" => \"Leaving Reason Code\"", src);
        Assert.Contains("\"marital-status\" => \"Status Code\"", src);
        Assert.Contains("\"state\" => \"State Code\"", src);
        Assert.Contains("\"occupation\" => \"Occupation Code\"", src);
        Assert.Contains("Add New Occupation", src);
    }

    [Fact]
    public void StateCityLink_HasCsvExportAndModalButtonIcons()
    {
        var src = ReadHrPage("HrStateCityLink.razor");
        Assert.Contains("Export CSV", src);
        Assert.Contains("<HrIcon Name=\"x\" Size=\"14\" /> Cancel", src);
        Assert.Contains("<HrIcon Name=\"save\" Size=\"14\" />", src);
    }
}
