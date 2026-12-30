using Vispl.HRManagement.BM.Admin;
using Vispl.HRManagement.BM.ITF.Admin;
using Vispl.HRManagement.Contracts.Admin;
using Vispl.HRManagement.DL.Admin;
using Vispl.HRManagement.DL.ITF.Admin;
using Vispl.HRManagement.DL.Shared;
using Vispl.HRManagement.UI.Components.Hr.Shared;
using Vispl.HRManagement.VO.Admin;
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

    [Fact]
    public void ApplyMasterDataIntegrityRepairs_FixesDepartmentHierarchyAndSeparatesStoreFromCityLocations()
    {
        var now = DateTimeOffset.UtcNow;
        var rows = new List<MasterOptionEntity>
        {
            // BUG-1444: HR wrongly parented under MD while owning HR_TALENT
            new() { Id = 1, TenantKey = "kapson", Category = MasterCategories.Department, Code = "MD", Name = "MD", IsActive = true },
            new() { Id = 2, TenantKey = "kapson", Category = MasterCategories.Department, Code = "HR", Name = "Human Resources", ParentCode = "MD", IsActive = true },
            new() { Id = 3, TenantKey = "kapson", Category = MasterCategories.Department, Code = "HR_TALENT", Name = "Talent Acquisition & Onboarding", ParentCode = "HR", IsActive = true },

            // BUG-1454: Combined regions + retail stores mixed into employee city Location master
            new() { Id = 10, TenantKey = "kapson", Category = MasterCategories.Location, Code = "CHD_MOH", Name = "Chandigarh, Mohali", SortOrder = 1, IsActive = true },
            new() { Id = 11, TenantKey = "kapson", Category = MasterCategories.Location, Code = "MOHALI", Name = "Mohali", SortOrder = 2, IsActive = true },
            new() { Id = 12, TenantKey = "kapson", Category = MasterCategories.Location, Code = "CHANDIGARH", Name = "Chandigarh", SortOrder = 3, IsActive = true },
            new() { Id = 13, TenantKey = "kapson", Category = MasterCategories.Location, Code = "DELHI_NCR", Name = "Delhi NCR", SortOrder = 4, IsActive = true },
            new() { Id = 14, TenantKey = "kapson", Category = MasterCategories.Location, Code = "STR-CHD-01", Name = "Kapsons Sector 17 Flagship", ParentCode = "KAPSON-RETAIL", SortOrder = 100, IsActive = true },
            new() { Id = 15, TenantKey = "kapson", Category = MasterCategories.Location, Code = "STR-CHD-02", Name = "Kapsons Elante Mall", ParentCode = "KAPSON-RETAIL", SortOrder = 101, IsActive = true }
        };

        var added = new List<MasterOptionEntity>();
        var firstRun = HrManagementDatabaseInitializer.ApplyMasterDataIntegrityRepairs(rows, added.Add, now);
        Assert.True(firstRun > 0);
        rows.AddRange(added);

        // BUG-1444 assertions
        var hr = rows.Single(r => r.Category == MasterCategories.Department && r.Code == "HR");
        var md = rows.Single(r => r.Category == MasterCategories.Department && r.Code == "MD");
        var talent = rows.Single(r => r.Category == MasterCategories.Department && r.Code == "HR_TALENT");
        Assert.Null(hr.ParentCode);
        Assert.Null(md.ParentCode);
        Assert.Equal("HR", talent.ParentCode);
        Assert.DoesNotContain(rows, r => r.Category == MasterCategories.Department && r.ParentCode == "MD");

        // BUG-1454 assertions
        Assert.False(rows.Single(r => r.Category == MasterCategories.Location && r.Code == "CHD_MOH").IsActive);
        Assert.False(rows.Single(r => r.Category == MasterCategories.Location && r.Code == "DELHI_NCR").IsActive);

        var activeCities = rows
            .Where(r => r.Category == MasterCategories.Location && r.IsActive)
            .Select(r => r.Code)
            .OrderBy(c => c)
            .ToArray();
        Assert.Equal(["AMRITSAR", "CHANDIGARH", "DELHI", "GURUGRAM", "JALANDHAR", "LUDHIANA", "MOHALI"], activeCities);

        var stores = rows
            .Where(r => r.Category == MasterCategories.StoreLocation && r.IsActive)
            .Select(r => r.Code)
            .OrderBy(c => c)
            .ToArray();
        Assert.Equal(["STR-CHD-01", "STR-CHD-02"], stores);

        // Strictly idempotent on second run
        var secondRun = HrManagementDatabaseInitializer.ApplyMasterDataIntegrityRepairs(rows, _ => Assert.Fail("Should not add on second run"), now);
        Assert.Equal(0, secondRun);
    }

    [Fact]
    public async Task MasterDataService_GuardsDepartmentTwoLevelHierarchy()
    {
        var repo = new InMemoryMasterOptionRepo(
        [
            new() { Id = 1, TenantKey = "kapson", Category = MasterCategories.Department, Code = "MD", Name = "MD", IsActive = true },
            new() { Id = 2, TenantKey = "kapson", Category = MasterCategories.Department, Code = "HR", Name = "Human Resources", IsActive = true },
            new() { Id = 3, TenantKey = "kapson", Category = MasterCategories.Department, Code = "HR_TALENT", Name = "Talent Acquisition", ParentCode = "HR", IsActive = true }
        ]);
        var svc = new MasterDataService(repo);

        // Self-parent rejected
        await Assert.ThrowsAsync<ArgumentException>(() => svc.SaveAsync(new MasterOptionDto
        {
            TenantKey = "kapson", Category = MasterCategories.Department, Code = "MD", Name = "MD", ParentCode = "MD"
        }));

        // Parent that already owns sub-departments cannot be demoted under MD
        await Assert.ThrowsAsync<ArgumentException>(() => svc.SaveAsync(new MasterOptionDto
        {
            TenantKey = "kapson", Category = MasterCategories.Department, Code = "HR", Name = "Human Resources", ParentCode = "MD"
        }));

        // Sub-department cannot become a parent (no 3-level nesting)
        await Assert.ThrowsAsync<ArgumentException>(() => svc.SaveAsync(new MasterOptionDto
        {
            TenantKey = "kapson", Category = MasterCategories.Department, Code = "HR_SOURCING", Name = "Sourcing", ParentCode = "HR_TALENT"
        }));

        // Valid sub-department under top-level MD succeeds
        var savedId = await svc.SaveAsync(new MasterOptionDto
        {
            TenantKey = "kapson", Category = MasterCategories.Department, Code = "MD_EXEC", Name = "Executive Office", ParentCode = "MD"
        });
        Assert.True(savedId > 0);
    }

    private static MasterOptionDto Dept(string code, string name, string subName, string subShort, long id = 0) => new()
    {
        Id = id, TenantKey = "kapson", Category = MasterCategories.Department, Code = code, Name = name, IsActive = true,
        MetadataJson = $$"""{"subDeptName":"{{subName}}","subDeptShort":"{{subShort}}"}"""
    };

    [Fact]
    public async Task MasterDataService_CreatesLinkedSubDepartmentFromDepartmentPopup()
    {
        var svc = new MasterDataService(new InMemoryMasterOptionRepo([]));

        var id = await svc.SaveAsync(Dept("IT", "Information Technology", "Development", "dev"));

        var child = Assert.Single(await svc.GetAllAsync("kapson"), o => o.ParentCode == "IT");
        Assert.Equal("IT_DEV", child.Code);
        Assert.Equal("Development", child.Name);
        Assert.True(child.IsActive);

        // Saving again changes nothing; renaming follows through; a new short name adds a second one.
        await svc.SaveAsync(Dept("IT", "Information Technology", "Development", "dev", id));
        Assert.Single(await svc.GetAllAsync("kapson"), o => o.ParentCode == "IT");

        await svc.SaveAsync(Dept("IT", "Information Technology", "Engineering", "dev", id));
        Assert.Equal("Engineering", Assert.Single(await svc.GetAllAsync("kapson"), o => o.ParentCode == "IT").Name);

        await svc.SaveAsync(Dept("IT", "Information Technology", "Testing", "QA", id));
        Assert.Equal(["IT_DEV", "IT_QA"], (await svc.GetAllAsync("kapson")).Where(o => o.ParentCode == "IT").Select(o => o.Code).Order());
    }

    [Fact]
    public async Task MasterDataService_ResavingDepartmentKeepsRemovedSubDepartmentRemoved()
    {
        var svc = new MasterDataService(new InMemoryMasterOptionRepo([]));
        var id = await svc.SaveAsync(Dept("IT", "Information Technology", "Development", "DEV"));

        var child = (await svc.GetAllAsync("kapson")).Single(o => o.Code == "IT_DEV");
        child.IsActive = false;
        await svc.SaveAsync(child);
        await svc.SaveAsync(Dept("IT", "Information Technology", "Development", "DEV", id));

        Assert.False((await svc.GetAllAsync("kapson")).Single(o => o.Code == "IT_DEV").IsActive);
    }

    [Fact]
    public async Task MasterDataService_RejectsSubDepartmentCodeOwnedByAnotherDepartmentBeforeSaving()
    {
        var svc = new MasterDataService(new InMemoryMasterOptionRepo(
        [
            new() { Id = 1, TenantKey = "kapson", Category = MasterCategories.Department, Code = "IT_DEV", Name = "Devices", IsActive = true }
        ]));

        await Assert.ThrowsAsync<ArgumentException>(() => svc.SaveAsync(Dept("IT", "Information Technology", "Development", "DEV")));
        Assert.Single(await svc.GetAllAsync("kapson"));
    }

    [Fact]
    public async Task MasterDataService_DeleteErasesDepartmentAndItsPopupSubDepartment()
    {
        var svc = new MasterDataService(new InMemoryMasterOptionRepo([]));
        var id = await svc.SaveAsync(Dept("IT", "Information Technology", "Development", "DEV"));

        await svc.DeleteAsync("kapson", id);

        Assert.Empty(await svc.GetAllAsync("kapson"));
    }

    [Fact]
    public async Task MasterDataService_DeleteRefusesValuesInUseAndChangesNothing()
    {
        var repo = new InMemoryMasterOptionRepo([]);
        var svc = new MasterDataService(repo);
        var id = await svc.SaveAsync(Dept("IT", "Information Technology", "Development", "DEV"));

        // Used only through the sub-department that would be erased with it.
        repo.EmployeesByCode["IT_DEV"] = 2;
        var inUse = await Assert.ThrowsAsync<MasterInUseException>(() => svc.DeleteAsync("kapson", id));
        Assert.Equal("In use by 2 employees.", inUse.Message);

        // A separate sub-department blocks too.
        repo.EmployeesByCode.Clear();
        await svc.SaveAsync(new MasterOptionDto { TenantKey = "kapson", Category = MasterCategories.Department, Code = "IT_NET", Name = "Networks", ParentCode = "IT" });
        inUse = await Assert.ThrowsAsync<MasterInUseException>(() => svc.DeleteAsync("kapson", id));
        Assert.Equal("In use by 1 sub-department.", inUse.Message);
        Assert.Equal(3, (await svc.GetAllAsync("kapson")).Count);
    }

    [Fact]
    public void BuildCsv_FormatsUtf8BomAndRfc4180Escaping()
    {
        var csv = MasterFormHelper.BuildCsv(
            ["S.No.", "Department Name", "Sub Department Name", "Department Head"],
            [
                ["1", "Retail Operations", "Store, Floor & \"VIP\"", "EMP-1001"],
                ["2", "Human Resources", null, "—"]
            ]);

        Assert.StartsWith("\uFEFF", csv);
        var lines = csv.TrimStart('\uFEFF').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length);
        Assert.Equal("S.No.,Department Name,Sub Department Name,Department Head", lines[0]);
        Assert.Equal("1,Retail Operations,\"Store, Floor & \"\"VIP\"\"\",EMP-1001", lines[1]);
        Assert.Equal("2,Human Resources,,—", lines[2]);
    }

    [Fact]
    public void BuildExportFileName_ProducesCleanKebabCaseCsvName()
    {
        var name = MasterFormHelper.BuildExportFileName("Department & Sub Department", new DateOnly(2026, 12, 29));
        Assert.Equal("department-sub-department-2026-12-29.csv", name);
    }

    [Theory]
    [InlineData("HR & Payroll Manager", "HP")]
    [InlineData("Simran Kaur", "SK")]
    [InlineData("Admin", "AD")]
    [InlineData("A", "A")]
    [InlineData("", "HR")]
    [InlineData("  & - ! ", "HR")]
    public void ComputeInitials_SkipsSymbolsAndProducesCleanAlphanumericInitials(string? displayName, string expected)
    {
        Assert.Equal(expected, MasterFormHelper.ComputeInitials(displayName));
    }

    [Theory]
    [InlineData("Tenant::Kapson::Hr::Hr Administrator", "HR Administrator")]
    [InlineData("HR_MANAGER", "HR Manager")]
    [InlineData("hr-executive", "HR Executive")]
    [InlineData("Team Manager (IT)", "Team Manager (IT)")]
    [InlineData("", "HR Portal")]
    public void FormatRoleLabel_StripsNamespacePrefixesAndFormatsAcronyms(string? rawRole, string expected)
    {
        Assert.Equal(expected, MasterFormHelper.FormatRoleLabel(rawRole));
    }

    [Fact]
    public void HrMasterRegistry_EducationLevelEnablesDescriptionPerFigma()
    {
        var edu = HrMasterRegistry.Find("education-level");
        Assert.NotNull(edu);
        Assert.True(edu!.ShowDescription);
    }

    private sealed class InMemoryMasterOptionRepo(List<MasterOptionRecord> seed) : IMasterOptionRepository
    {
        private long _nextId = seed.Count + 1;

        public Dictionary<string, int> EmployeesByCode { get; } = [];

        public Task<IReadOnlyList<(string Kind, int Count)>> GetUsageAsync(MasterOptionRecord option, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<(string Kind, int Count)>>(
                EmployeesByCode.TryGetValue(option.Code, out var count) ? [("employee", count)] : []);

        public Task DeleteAsync(string tenantKey, IReadOnlyCollection<long> ids, CancellationToken cancellationToken = default)
        {
            seed.RemoveAll(x => x.TenantKey == tenantKey && ids.Contains(x.Id));
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<MasterOptionRecord>> GetAllAsync(string tenantKey, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MasterOptionRecord>>(seed.Where(x => x.TenantKey == tenantKey).ToList());

        public Task<IReadOnlyList<MasterOptionRecord>> GetActiveAsync(string tenantKey, string category, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MasterOptionRecord>>(seed.Where(x => x.TenantKey == tenantKey && x.Category == category && x.IsActive).ToList());

        public Task<long> UpsertAsync(MasterOptionRecord record, CancellationToken cancellationToken = default)
        {
            var id = record.Id > 0 ? record.Id : _nextId++;
            seed.RemoveAll(x => x.TenantKey == record.TenantKey && x.Category == record.Category && x.Code == record.Code);
            record.Id = id;
            seed.Add(record);
            return Task.FromResult(id);
        }
    }
}
