using Vispl.HRManagement.Contracts.Admin;
using Vispl.HRManagement.UI.Components.Hr.Shared;
using Xunit;

namespace Vispl.HRManagement.Tests;

public sealed class MasterFormHelperTests
{
    [Theory]
    [InlineData("Store Manager", 32, "STORE_MANAGER")]
    [InlineData("  Retail Ops & Stores!!  ", 32, "RETAIL_OPS_STORES")]
    [InlineData("Casual Leave (CL)", 16, "CASUAL_LEAVE_CL")]
    [InlineData("   ", 32, "")]
    [InlineData(null, 32, "")]
    public void GenerateCode_ConvertsNamesCleanly(string? input, int maxLen, string expected)
    {
        var actual = MasterFormHelper.GenerateCode(input, maxLen);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void GenerateCode_TruncatesWithoutTrailingUnderscore()
    {
        var code = MasterFormHelper.GenerateCode("Very Long Department Name Here", maxLength: 10);
        Assert.True(code.Length <= 10);
        Assert.False(code.EndsWith('_'));
        Assert.Equal("VERY_LONG", code);
    }

    [Theory]
    [InlineData("STORE_MGR", true)]
    [InlineData("  str-chd-01 ", true)]
    [InlineData("A", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("HAS SPACE", false)]
    [InlineData("_LEADING_UNDERSCORE", false)]
    [InlineData("BAD@CHAR", false)]
    public void IsValidCode_EnforcesMasterCodeSyntax(string code, bool expected)
    {
        Assert.Equal(expected, MasterFormHelper.IsValidCode(code));
    }

    [Fact]
    public void SafeDate_ClampsFeb29OnNonLeapYear()
    {
        Assert.Equal(new DateOnly(2025, 2, 28), MasterFormHelper.SafeDate(2025, 2, 29));
        Assert.Equal(new DateOnly(2024, 2, 29), MasterFormHelper.SafeDate(2024, 2, 29));
        Assert.Equal(new DateOnly(2026, 4, 30), MasterFormHelper.SafeDate(2026, 4, 31));
    }

    [Fact]
    public void ValidateMasterMeta_FlagsGradeSalaryRangeErrors()
    {
        var meta = new Dictionary<string, string>
        {
            ["minBasic"] = "50000",
            ["maxBasic"] = "30000",
            ["fixedBasic"] = "-10",
            ["leaveAllowedMonth"] = "-1"
        };

        var errors = MasterFormHelper.ValidateMasterMeta("grade", meta);

        Assert.Contains("maxBasic", errors.Keys);
        Assert.Contains("fixedBasic", errors.Keys);
        Assert.Contains("leaveAllowedMonth", errors.Keys);
        Assert.DoesNotContain("minBasic", errors.Keys);
    }

    [Fact]
    public void ValidateMasterMeta_AcceptsValidGradeAndRequiredMetadataScreens()
    {
        var validGrade = new Dictionary<string, string>
        {
            ["minBasic"] = "25000",
            ["maxBasic"] = "60000",
            ["fixedBasic"] = "40000",
            ["leaveAllowedMonth"] = "2",
            ["cancelBenefitLeaves"] = "0"
        };
        Assert.Empty(MasterFormHelper.ValidateMasterMeta("grade", validGrade));

        var missingSubDept = MasterFormHelper.ValidateMasterMeta("department-sub-department", new Dictionary<string, string>());
        Assert.Contains("subDeptName", missingSubDept.Keys);
        Assert.Contains("subDeptShort", missingSubDept.Keys);

        var missingOffice = MasterFormHelper.ValidateMasterMeta("division-office-location", new Dictionary<string, string>
        {
            ["country"] = "India"
        });
        Assert.Contains("officeLocation", missingOffice.Keys);
        Assert.Contains("officeAddress", missingOffice.Keys);
        Assert.Contains("city", missingOffice.Keys);
        Assert.Contains("state", missingOffice.Keys);
        Assert.DoesNotContain("country", missingOffice.Keys);

        var missingQual = MasterFormHelper.ValidateMasterMeta("qualification", new Dictionary<string, string>());
        Assert.Contains("level", missingQual.Keys);
        Assert.Contains("duration", missingQual.Keys);

        var missingAllow = MasterFormHelper.ValidateMasterMeta("allowance-deduction", new Dictionary<string, string>());
        Assert.Equal(4, missingAllow.Count);

        var missingDocCat = MasterFormHelper.ValidateMasterMeta("document-category", new Dictionary<string, string>());
        Assert.Contains("subCategory", missingDocCat.Keys);

        var missingOcc = MasterFormHelper.ValidateMasterMeta("occupation", new Dictionary<string, string>());
        Assert.Contains("occCategory", missingOcc.Keys);
    }

    [Fact]
    public void GradeMetadataHelper_PreservesShortNameWithSpaceAndValidatesFigmaFields()
    {
        var form = GradeMetadataHelper.CreateNew(nextSortOrder: 1, selectedStateCode: "AP");
        form.GradeName = "GRADE 1";
        form.GradeShortName = "GR 1";
        form.MinBasicSalary = "7900";
        form.MaxBasicSalary = "14000";
        form.FixedBasicSalary = "0";
        form.HolidayBenefit = "Full Day Benefit";
        form.LeaveAllowedPerMonth = "2";
        form.CancelBenefitLeaves = "0";

        var errors = GradeMetadataHelper.ValidateForm(form, []);
        Assert.Empty(errors);
        Assert.Equal("GR_1", GradeMetadataHelper.ResolveMasterCode(form));

        var saved = new MasterOptionDto
        {
            Id = 10,
            Category = MasterCategories.Grade,
            Code = GradeMetadataHelper.ResolveMasterCode(form),
            Name = form.GradeName,
            MetadataJson = GradeMetadataHelper.SerializeMetadata(form)
        };

        Assert.Equal("GR 1", GradeMetadataHelper.ShortNameOf(saved));
        Assert.Equal("7900", GradeMetadataHelper.MinBasicOf(saved));
        Assert.Equal("14000", GradeMetadataHelper.MaxBasicOf(saved));
        Assert.Equal("0", GradeMetadataHelper.FixedBasicOf(saved));
        Assert.Equal("Full Day Benefit", GradeMetadataHelper.HolidayBenefitOf(saved));
        Assert.Equal("2", GradeMetadataHelper.LeaveAllowedOf(saved));
        Assert.Equal("0", GradeMetadataHelper.CancelBenefitLeavesOf(saved));
        Assert.True(GradeMetadataHelper.MatchesState(saved, "AP"));
        Assert.False(GradeMetadataHelper.MatchesState(saved, "PB"));

        saved.MetadataJson = GradeMetadataHelper.AllocateMetadataToAllStates(saved.MetadataJson, ["AP", "PB", "CH"]);
        Assert.True(GradeMetadataHelper.IsAllocatedToAllStates(saved));
        Assert.True(GradeMetadataHelper.MatchesState(saved, "PB"));
    }

    [Fact]
    public void GradeMetadataHelper_RejectsMissingBenefitInvertedSalaryAndDuplicates()
    {
        var existing = new[]
        {
            new MasterOptionDto
            {
                Id = 1,
                Category = MasterCategories.Grade,
                Code = "GR_1",
                Name = "GRADE 1",
                MetadataJson = """{"shortName":"GR 1"}"""
            }
        };

        var invalid = GradeMetadataHelper.CreateNew(nextSortOrder: 2, selectedStateCode: "AP");
        invalid.GradeName = "GRADE 1";
        invalid.GradeShortName = "GR 1";
        invalid.MinBasicSalary = "20000";
        invalid.MaxBasicSalary = "10000";
        invalid.HolidayBenefit = "";

        var errors = GradeMetadataHelper.ValidateForm(invalid, existing);
        Assert.Contains("gradeName", errors.Keys);
        Assert.Contains("gradeShortName", errors.Keys);
        Assert.Contains("maxBasic", errors.Keys);
        Assert.Contains("holidayBenefit", errors.Keys);

        // Legacy grade without state metadata still matches any selected state
        Assert.True(GradeMetadataHelper.MatchesState(existing[0], "ANDHRA_PRADESH"));
        Assert.Equal(5, GradeMetadataHelper.HolidayBenefitOptions.Count);
    }

    [Fact]
    public void HrMasterRegistry_MatchesLockedFourColumnFigmaAppConfiguration()
    {
        // BUG-1490: Locked Figma S04 has exactly 4 columns and 7 approved section headings — no 5th "Other Configurations" column.
        Assert.Equal(4, HrMasterRegistry.Columns.Count);

        var headings = HrMasterRegistry.Columns
            .SelectMany(col => col.Select(section => section.Section))
            .ToList();

        Assert.Equal(
            [
                HrMasterRegistry.EmployeeMasters,
                HrMasterRegistry.PayrollAndCompensation,
                HrMasterRegistry.LeaveAndAttendance,
                HrMasterRegistry.PersonalAndDemographics,
                HrMasterRegistry.OrganizationAndLocation,
                HrMasterRegistry.DocumentManagement,
                HrMasterRegistry.Other
            ],
            headings);
        Assert.DoesNotContain(HrMasterRegistry.OtherConfigurations, headings);
        Assert.Equal(26, HrMasterRegistry.Columns.SelectMany(col => col).SelectMany(s => s.Items).Count());
        Assert.NotEmpty(HrMasterRegistry.ExtraEntries);
    }
}
