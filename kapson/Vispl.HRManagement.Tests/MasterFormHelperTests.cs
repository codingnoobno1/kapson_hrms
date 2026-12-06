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
}
