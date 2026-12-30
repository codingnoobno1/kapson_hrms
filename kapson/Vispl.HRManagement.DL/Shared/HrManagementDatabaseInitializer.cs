using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Vispl.HRManagement.Contracts.Admin;
using Vispl.HRManagement.Contracts.Recruitment;
using Vispl.HRManagement.DL.Admin;
using Vispl.HRManagement.DL.Recruitment;

namespace Vispl.HRManagement.DL.Shared;

public sealed class HrManagementDatabaseInitializer(
    HrManagementDbContext dbContext,
    ILogger<HrManagementDatabaseInitializer> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false
    };

    public async Task InitializeAsync(
        string seedDataPath,
        bool seedOnEmpty,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Applying HR Management SQL Server migrations.");
        await dbContext.Database.MigrateAsync(cancellationToken);

        if (dbContext.Database.IsSqlServer())
        {
            const string upgradeSql = """
                IF COL_LENGTH('platform.MasterOptions', 'MetadataJson') IS NULL
                    ALTER TABLE [platform].[MasterOptions] ADD [MetadataJson] nvarchar(max) NULL;
                """;
            await dbContext.Database.ExecuteSqlRawAsync(upgradeSql, cancellationToken);
        }

        await NormalizeLegacyApplicationStagesAsync(dbContext, logger, cancellationToken);
        await NormalizeMasterDataIntegrityAsync(dbContext, logger, cancellationToken);

        if (!seedOnEmpty)
        {
            return;
        }

        if (!await dbContext.Tenants.AnyAsync(cancellationToken))
        {
            var now = DateTimeOffset.UtcNow;
            dbContext.Tenants.Add(new TenantEntity
            {
                TenantKey = "kapson", DisplayName = "Kapson", PrimaryDomain = null,
                IsActive = true, CreatedUtc = now, UpdatedUtc = now
            });
        }

        if (!await dbContext.ThemeTemplates.AnyAsync(cancellationToken))
        {
            var templates = await ReadJsonAsync<List<ThemeTemplateDto>>(
                Path.Combine(seedDataPath, "theme-templates.json"), cancellationToken);
            dbContext.ThemeTemplates.AddRange(templates.Select(item => new ThemeTemplateEntity
            {
                TemplateKey = item.TemplateKey, Name = item.Name, Description = item.Description,
                PrimaryColor = item.PrimaryColor, AccentColor = item.AccentColor, SurfaceColor = item.SurfaceColor,
                FontFamily = item.FontFamily, HeadingFontFamily = item.HeadingFontFamily,
                BorderRadius = item.BorderRadius, PreviewGradient = item.PreviewGradient,
                SortOrder = item.SortOrder, IsActive = item.IsActive
            }));
        }

        var seedOptions = await ReadJsonAsync<List<MasterOptionDto>>(
            Path.Combine(seedDataPath, "kapson-masters.json"), cancellationToken);
        var masterNow = DateTimeOffset.UtcNow;

        // Additive seed: insert any (tenantKey, category, code) not yet in the database
        var existingKeys = await dbContext.MasterOptions
            .Select(m => new { m.TenantKey, m.Category, m.Code })
            .ToListAsync(cancellationToken);
        var existingSet = existingKeys
            .Select(x => $"{x.TenantKey}:{x.Category}:{x.Code}")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // ...except the ones HR deleted: those are missing on purpose.
        existingSet.UnionWith((await dbContext.DeletedMasterOptions
                .Select(m => new { m.TenantKey, m.Category, m.Code })
                .ToListAsync(cancellationToken))
            .Select(x => $"{x.TenantKey}:{x.Category}:{x.Code}"));

        var toAdd = seedOptions
            .Where(item => !existingSet.Contains($"{item.TenantKey}:{item.Category}:{item.Code}"))
            .Select(item => new MasterOptionEntity
            {
                TenantKey = item.TenantKey, Category = item.Category, Code = item.Code,
                Name = item.Name, SortOrder = item.SortOrder, ParentCode = item.ParentCode, Description = item.Description,
                IsActive = item.IsActive, UpdatedUtc = masterNow
            })
            .ToList();

        if (toAdd.Count > 0)
        {
            logger.LogInformation("Seeding {Count} new master option(s).", toAdd.Count);
            dbContext.MasterOptions.AddRange(toAdd);
        }

        // Fill in, never overwrite: a value seeded before it had a parent or description gets the
        // seed's, while anything HR has since typed into those fields is left alone.
        var detailedSeeds = seedOptions
            .Where(item => item.ParentCode is not null || item.Description is not null)
            .GroupBy(item => $"{item.TenantKey}:{item.Category}:{item.Code}", StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        if (detailedSeeds.Count > 0)
        {
            var detailedCategories = detailedSeeds.Values.Select(item => item.Category).Distinct().ToList();
            var incomplete = await dbContext.MasterOptions
                .Where(m => detailedCategories.Contains(m.Category) && (m.ParentCode == null || m.Description == null))
                .ToListAsync(cancellationToken);

            foreach (var row in incomplete)
            {
                if (detailedSeeds.TryGetValue($"{row.TenantKey}:{row.Category}:{row.Code}", out var seed))
                {
                    row.ParentCode ??= seed.ParentCode;
                    row.Description ??= seed.Description;
                }
            }
        }

        // Additive, like the masters above: a policy the client has since edited or retired is
        // left alone, and only codes that do not exist yet are inserted.
        var seedPolicies = await ReadJsonAsync<List<PolicySeedDto>>(
            Path.Combine(seedDataPath, "kapson-policies.json"), cancellationToken);

        var existingPolicyKeys = (await dbContext.Policies
                .Select(policy => new { policy.TenantKey, policy.Code })
                .ToListAsync(cancellationToken))
            .Select(policy => $"{policy.TenantKey}:{policy.Code}")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var policiesToAdd = seedPolicies
            .Where(item => !existingPolicyKeys.Contains($"{item.TenantKey}:{item.Code}"))
            .Select(item => new PolicyEntity
            {
                TenantKey = item.TenantKey,
                Code = item.Code,
                Title = item.Title,
                Icon = item.Icon,
                Excerpt = item.Excerpt,
                SectionsJson = JsonSerializer.Serialize(item.Sections, JsonOptions),
                Version = "1",
                IsPublished = item.IsPublished,
                UpdatedOn = DateOnly.FromDateTime(DateTime.UtcNow),
                UpdatedUtc = masterNow
            })
            .ToList();

        if (policiesToAdd.Count > 0)
        {
            logger.LogInformation("Seeding {Count} new company policy/policies.", policiesToAdd.Count);
            dbContext.Policies.AddRange(policiesToAdd);
        }

        var seedDesignations = await ReadJsonAsync<List<DesignationSeedDto>>(
            Path.Combine(seedDataPath, "kapson-designations.json"), cancellationToken);

        var existingDesignationKeys = (await dbContext.Designations
                .Select(item => new { item.TenantKey, item.Code })
                .ToListAsync(cancellationToken))
            .Select(item => $"{item.TenantKey}:{item.Code}")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        existingDesignationKeys.UnionWith((await dbContext.GetDeletedAsync(SeedDeletions.Designation, cancellationToken))
            .Select(item => $"{item.TenantKey}:{item.Code}"));

        var designationsToAdd = seedDesignations
            .Where(item => !existingDesignationKeys.Contains($"{item.TenantKey}:{item.Code}"))
            .Select(item => new DesignationEntity
            {
                TenantKey = item.TenantKey,
                Code = item.Code,
                Name = item.Name,
                GradeCode = item.GradeCode,
                DepartmentCode = item.DepartmentCode,
                Description = item.Description,
                SortOrder = item.SortOrder,
                IsActive = item.IsActive,
                UpdatedUtc = masterNow
            })
            .ToList();

        if (designationsToAdd.Count > 0)
        {
            logger.LogInformation("Seeding {Count} new designation(s).", designationsToAdd.Count);
            dbContext.Designations.AddRange(designationsToAdd);
        }

        var gradeSalarySeed = await ReadJsonAsync<GradeSalarySeedFileDto>(
            Path.Combine(seedDataPath, "kapson-grade-salaries.json"), cancellationToken);

        var existingGradeSalaryKeys = (await dbContext.GradeSalaryStructures
                .Select(item => new { item.TenantKey, item.GradeCode })
                .ToListAsync(cancellationToken))
            .Select(item => $"{item.TenantKey}:{item.GradeCode}")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var defaultComponentsJson = JsonSerializer.Serialize(gradeSalarySeed.DefaultComponents, JsonOptions);

        var gradeSalariesToAdd = gradeSalarySeed.Grades
            .Where(item => !existingGradeSalaryKeys.Contains($"{item.TenantKey}:{item.GradeCode}"))
            .Select(item => new GradeSalaryEntity
            {
                TenantKey = item.TenantKey,
                GradeCode = item.GradeCode,
                BasicMonthly = item.BasicMonthly,
                ComponentsJson = defaultComponentsJson,
                UpdatedUtc = masterNow
            })
            .ToList();

        if (gradeSalariesToAdd.Count > 0)
        {
            logger.LogInformation("Seeding {Count} grade salary structure(s).", gradeSalariesToAdd.Count);
            dbContext.GradeSalaryStructures.AddRange(gradeSalariesToAdd);
        }

        if (!await dbContext.CareerSites.AnyAsync(cancellationToken))
        {
            var site = await ReadJsonAsync<CareerSiteConfigurationDto>(
                Path.Combine(seedDataPath, "kapson-career-site.json"),
                cancellationToken);
            var now = DateTimeOffset.UtcNow;
            site.UpdatedUtc = now;
            site.PublishedUtc = now;
            site.PublishedVersion = 1;
            var json = JsonSerializer.Serialize(site, JsonOptions);
            dbContext.CareerSites.Add(new CareerSiteEntity
            {
                TenantKey = site.TenantKey,
                DraftJson = json,
                PublishedJson = json,
                PublishedVersion = 1,
                UpdatedUtc = now,
                PublishedUtc = now
            });
        }

        if (!await dbContext.JobOpenings.AnyAsync(cancellationToken))
        {
            var jobs = await ReadJsonAsync<List<JobOpeningDto>>(
                Path.Combine(seedDataPath, "kapson-jobs.json"),
                cancellationToken);
            var now = DateTimeOffset.UtcNow;
            dbContext.JobOpenings.AddRange(jobs.Select(job => new JobOpeningEntity
            {
                TenantKey = job.TenantKey,
                Slug = job.Slug,
                Title = job.Title,
                Department = job.Department,
                Location = job.Location,
                EmploymentType = job.EmploymentType,
                WorkMode = job.WorkMode,
                Experience = job.Experience,
                Summary = job.Summary,
                ResponsibilitiesJson = JsonSerializer.Serialize(job.Responsibilities, JsonOptions),
                RequirementsJson = JsonSerializer.Serialize(job.Requirements, JsonOptions),
                IsPublished = job.IsPublished,
                PublishedUtc = job.IsPublished ? now : null,
                UpdatedUtc = now
            }));
        }

        await SeedLeaveAsync(seedDataPath, cancellationToken);
        await SeedShiftsAsync(seedDataPath, cancellationToken);

        // An advance created before Advance Type existed still needs one to show on the report;
        // "Other" until HR edits it. A loan never gets one — this touches Type = Advance only.
        foreach (var untyped in await dbContext.Loans
                     .Where(item => item.Type == "Advance" && item.AdvanceTypeCode == null)
                     .ToListAsync(cancellationToken))
        {
            untyped.AdvanceTypeCode = "OTHER";
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        await WorkforceSampleSeeder.SeedIfEmptyAsync(dbContext, logger, cancellationToken);
        await MobileAppSampleSeeder.SeedIfEmptyAsync(dbContext, logger, cancellationToken);
    }

    /// <summary>
    /// Leave policies and public holidays, seeded additively by their natural keys. A tenant
    /// that has edited a policy keeps its edit: only codes that are missing are inserted.
    /// </summary>
    private async Task SeedLeaveAsync(string seedDataPath, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;

        var policies = await ReadJsonAsync<List<LeavePolicySeedDto>>(
            Path.Combine(seedDataPath, "kapson-leave-policies.json"), cancellationToken);

        var existingPolicies = (await dbContext.LeavePolicies
                .Select(item => new { item.TenantKey, item.Code })
                .ToListAsync(cancellationToken))
            .Select(item => $"{item.TenantKey}:{item.Code}")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        existingPolicies.UnionWith((await dbContext.GetDeletedAsync(SeedDeletions.LeavePolicy, cancellationToken))
            .Select(item => $"{item.TenantKey}:{item.Code}"));

        dbContext.LeavePolicies.AddRange(policies
            .Where(item => !existingPolicies.Contains($"{item.TenantKey}:{item.Code}"))
            .Select(item => new Workforce.LeavePolicyEntity
            {
                TenantKey = item.TenantKey,
                Code = item.Code,
                Name = item.Name,
                Unit = item.Unit,
                Version = item.Version,
                AnnualEntitlement = item.AnnualEntitlement,
                AccrualMode = item.AccrualMode,
                CarryForwardCap = item.CarryForwardCap,
                NoticeDays = item.NoticeDays,
                DocumentRequiredAboveDays = item.DocumentRequiredAboveDays,
                AllowsHalfDay = item.AllowsHalfDay,
                AllowsNegativeBalance = item.AllowsNegativeBalance,
                CountsNonWorkingDays = item.CountsNonWorkingDays,
                EligibilityText = item.EligibilityText,
                AccrualRuleText = item.AccrualRuleText,
                CarryForwardRuleText = item.CarryForwardRuleText,
                NoticeRuleText = item.NoticeRuleText,
                DocumentsJson = JsonSerializer.Serialize(item.Documents, JsonOptions),
                ToneKey = item.ToneKey ?? "blue",
                Emoji = item.Emoji ?? "🗓️",
                IsActive = true,
                CreatedUtc = now,
                UpdatedUtc = now
            }));

        // Fill in, never overwrite: a policy created before colours existed still carries the
        // column defaults, so it takes the seed's colour and icon. One HR has changed keeps its own.
        var seededLooks = policies
            .Where(item => item.ToneKey is not null || item.Emoji is not null)
            .ToDictionary(item => $"{item.TenantKey}:{item.Code}", StringComparer.OrdinalIgnoreCase);

        foreach (var existing in await dbContext.LeavePolicies
                     .Where(item => item.ToneKey == "blue" && item.Emoji == "🗓️")
                     .ToListAsync(cancellationToken))
        {
            if (seededLooks.TryGetValue($"{existing.TenantKey}:{existing.Code}", out var seed))
            {
                existing.ToneKey = seed.ToneKey ?? existing.ToneKey;
                existing.Emoji = seed.Emoji ?? existing.Emoji;
            }
        }

        // Only the fixed-date national holidays are seeded. Festival dates move every year and
        // vary by location, so they are left for the tenant to configure rather than guessed.
        var holidays = await ReadJsonAsync<List<LeaveHolidaySeedDto>>(
            Path.Combine(seedDataPath, "kapson-holidays.json"), cancellationToken);

        var existingHolidays = (await dbContext.LeaveHolidays
                .Select(item => new { item.TenantKey, item.Date, item.LocationCode })
                .ToListAsync(cancellationToken))
            .Select(item => $"{item.TenantKey}:{item.Date:yyyy-MM-dd}:{item.LocationCode}")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var deletedHolidays = (await dbContext.GetDeletedAsync(SeedDeletions.Holiday, cancellationToken))
            .Select(item => $"{item.TenantKey}:{item.Code}")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        dbContext.LeaveHolidays.AddRange(holidays
            .Where(item => !deletedHolidays.Contains(
                $"{item.TenantKey}:{SeedDeletions.HolidayCode(item.Date, item.LocationCode)}"))
            .Where(item => !existingHolidays.Contains(
                $"{item.TenantKey}:{item.Date:yyyy-MM-dd}:{item.LocationCode}"))
            .Select(item => new Workforce.LeaveHolidayEntity
            {
                TenantKey = item.TenantKey,
                Date = item.Date,
                Name = item.Name,
                LocationCode = item.LocationCode
            }));
    }

    /// <summary>
    /// Shift definitions, seeded additively by code. A tenant that has edited a shift keeps its
    /// edit, and exactly one shift is left marked default.
    /// </summary>
    private async Task SeedShiftsAsync(string seedDataPath, CancellationToken cancellationToken)
    {
        var shifts = await ReadJsonAsync<List<ShiftSeedDto>>(
            Path.Combine(seedDataPath, "kapson-shifts.json"), cancellationToken);

        var existing = (await dbContext.ShiftDefinitions
                .Select(item => new { item.TenantKey, item.Code })
                .ToListAsync(cancellationToken))
            .Select(item => $"{item.TenantKey}:{item.Code}")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        existing.UnionWith((await dbContext.GetDeletedAsync(SeedDeletions.Shift, cancellationToken))
            .Select(item => $"{item.TenantKey}:{item.Code}"));

        var tenantsWithDefault = (await dbContext.ShiftDefinitions
                .Where(item => item.IsDefault)
                .Select(item => item.TenantKey)
                .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var now = DateTimeOffset.UtcNow;

        foreach (var shift in shifts)
        {
            if (existing.Contains($"{shift.TenantKey}:{shift.Code}"))
            {
                continue;
            }

            // Never seed a second default over a tenant that already has one.
            var isDefault = shift.IsDefault && !tenantsWithDefault.Contains(shift.TenantKey);

            if (isDefault)
            {
                tenantsWithDefault.Add(shift.TenantKey);
            }

            dbContext.ShiftDefinitions.Add(new Workforce.ShiftDefinitionEntity
            {
                TenantKey = shift.TenantKey,
                Code = shift.Code,
                Name = shift.Name,
                StartTime = TimeOnly.Parse(shift.StartTime),
                EndTime = TimeOnly.Parse(shift.EndTime),
                BreakMinutes = shift.BreakMinutes,
                GraceMinutes = shift.GraceMinutes,
                WorkingDays = shift.WorkingDays,
                CrossesMidnight = shift.CrossesMidnight,
                IsDefault = isDefault,
                IsActive = true,
                CreatedUtc = now,
                UpdatedUtc = now
            });
        }
    }

    private sealed record ShiftSeedDto(
        string TenantKey,
        string Code,
        string Name,
        string StartTime,
        string EndTime,
        int BreakMinutes,
        int GraceMinutes,
        string WorkingDays,
        bool CrossesMidnight,
        bool IsDefault);

    private sealed record LeavePolicySeedDto(
        string TenantKey,
        string Code,
        string Name,
        string Unit,
        string Version,
        decimal AnnualEntitlement,
        string AccrualMode,
        decimal CarryForwardCap,
        int NoticeDays,
        decimal? DocumentRequiredAboveDays,
        bool AllowsHalfDay,
        bool AllowsNegativeBalance,
        bool CountsNonWorkingDays,
        string EligibilityText,
        string AccrualRuleText,
        string CarryForwardRuleText,
        string NoticeRuleText,
        IReadOnlyList<string> Documents,
        string? ToneKey = null,
        string? Emoji = null);

    private sealed record LeaveHolidaySeedDto(
        string TenantKey,
        DateOnly Date,
        string Name,
        string? LocationCode);

    private sealed record PolicySeedDto(
        string TenantKey,
        string Code,
        string Title,
        string Icon,
        string Excerpt,
        IReadOnlyList<PolicySectionSeedDto> Sections,
        bool IsPublished);

    private sealed record PolicySectionSeedDto(
        string Heading,
        IReadOnlyList<string> Points,
        string? Intro,
        IReadOnlyList<PolicySubsectionSeedDto>? Subsections);

    private sealed record PolicySubsectionSeedDto(string Label, IReadOnlyList<string> Points);

    private sealed record DesignationSeedDto(
        string TenantKey,
        string Code,
        string Name,
        string GradeCode,
        string DepartmentCode,
        string? Description,
        int SortOrder,
        bool IsActive);

    private sealed record GradeSalarySeedFileDto(
        IReadOnlyList<GradeSalaryComponentSeedDto> DefaultComponents,
        IReadOnlyList<GradeSalarySeedDto> Grades);

    private sealed record GradeSalaryComponentSeedDto(
        string Kind,
        string ComponentCode,
        string CalculationType,
        decimal Value,
        decimal? CapAmount,
        decimal? GrossCeiling);

    private sealed record GradeSalarySeedDto(string TenantKey, string GradeCode, decimal BasicMonthly);

    /// <summary>
    /// Idempotently repairs legacy recruitment.Applications rows seeded with Stage = "Offer"
    /// (instead of canonical "Offered") so dashboard applicant stage breakdowns always sum to Applied.
    /// </summary>
    public static async Task<int> NormalizeLegacyApplicationStagesAsync(
        HrManagementDbContext dbContext,
        ILogger? logger = null,
        CancellationToken cancellationToken = default)
    {
        if (dbContext.Database.IsSqlServer())
        {
            const string repairSql = """
                IF OBJECT_ID(N'[recruitment].[Applications]', N'U') IS NOT NULL
                BEGIN
                    UPDATE [recruitment].[Applications]
                    SET [Stage] = N'Offered',
                        [UpdatedUtc] = SYSUTCDATETIME()
                    WHERE LOWER(LTRIM(RTRIM([Stage]))) = N'offer';
                END
                """;
            var updated = await dbContext.Database.ExecuteSqlRawAsync(repairSql, cancellationToken);
            if (updated > 0)
            {
                logger?.LogInformation(
                    "Normalized {Count} legacy recruitment.Applications row(s) from Stage 'Offer' to 'Offered'.",
                    updated);
            }
            return updated;
        }

        var legacyRows = await dbContext.Applications
            .Where(a => a.Stage == "Offer" || a.Stage == "offer" || a.Stage == " Offer " || a.Stage == "OFFER")
            .ToListAsync(cancellationToken);

        if (legacyRows.Count == 0)
        {
            return 0;
        }

        var now = DateTimeOffset.UtcNow;
        foreach (var row in legacyRows)
        {
            row.Stage = ApplicationStages.Offered;
            row.UpdatedUtc = now;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        logger?.LogInformation(
            "Normalized {Count} legacy recruitment.Applications row(s) from Stage 'Offer' to 'Offered'.",
            legacyRows.Count);
        return legacyRows.Count;
    }

    /// <summary>
    /// Idempotently repairs master data inconsistencies:
    /// 1. BUG-1444: Enforces a clean 2-level Department -> Sub-Department hierarchy so canonical
    ///    top-level departments (and any department with child sub-departments) never sit under
    ///    another department such as MD.
    /// 2. BUG-1454: Separates ERP-synced retail store branches (STR-*, WH-*, Kapsons ...) out of
    ///    employee City/Office Location into their own StoreLocation master, soft-retires combined
    ///    overlapping region entries (CHD_MOH, DELHI_NCR) without breaking historical records, and
    ///    ensures clean individual Kapson city locations exist.
    /// </summary>
    public static async Task<int> NormalizeMasterDataIntegrityAsync(
        HrManagementDbContext dbContext,
        ILogger? logger = null,
        CancellationToken cancellationToken = default)
    {
        var rows = await dbContext.MasterOptions
            .Where(m => m.Category == MasterCategories.Department
                        || m.Category == MasterCategories.Location
                        || m.Category == MasterCategories.StoreLocation)
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            return 0;
        }

        var deletedLocations = (await dbContext.DeletedMasterOptions
                .Where(m => m.Category == MasterCategories.Location)
                .Select(m => new { m.TenantKey, m.Code })
                .ToListAsync(cancellationToken))
            .Select(m => $"{m.TenantKey}:{m.Code}")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var changes = ApplyMasterDataIntegrityRepairs(
            rows,
            entity =>
            {
                if (!deletedLocations.Contains($"{entity.TenantKey}:{entity.Code}"))
                {
                    dbContext.MasterOptions.Add(entity);
                }
            },
            DateTimeOffset.UtcNow);

        if (changes > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            logger?.LogInformation(
                "Applied {Count} master data integrity repair(s) (Department hierarchy & Store/City Location separation).",
                changes);
        }

        return changes;
    }

    public static int ApplyMasterDataIntegrityRepairs(
        IReadOnlyList<MasterOptionEntity> rows,
        Action<MasterOptionEntity> addNew,
        DateTimeOffset now)
    {
        if (rows.Count == 0)
        {
            return 0;
        }

        var canonicalTopDepts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "RETAIL", "FINOPS", "HR", "DIGITAL", "BRAND"
        };

        var canonicalSubDeptParents = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["RETAIL_FLOOR"] = "RETAIL",
            ["RETAIL_OPS"] = "RETAIL",
            ["FINOPS_ACCOUNTS"] = "FINOPS",
            ["FINOPS_FPNA"] = "FINOPS",
            ["HR_TALENT"] = "HR",
            ["HR_PEOPLE_OPS"] = "HR",
            ["DIGITAL_ENG"] = "DIGITAL",
            ["DIGITAL_CAT"] = "DIGITAL",
            ["BRAND_VM"] = "BRAND",
            ["BRAND_CAMPAIGNS"] = "BRAND"
        };

        var retiredRegionCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CHD_MOH", "DELHI_NCR"
        };

        var canonicalKapsonCities = new (string Code, string Name, int SortOrder)[]
        {
            ("AMRITSAR", "Amritsar", 1),
            ("CHANDIGARH", "Chandigarh", 2),
            ("GURUGRAM", "Gurugram", 3),
            ("JALANDHAR", "Jalandhar", 4),
            ("LUDHIANA", "Ludhiana", 5),
            ("MOHALI", "Mohali", 6),
            ("DELHI", "New Delhi", 7)
        };

        var changes = 0;

        foreach (var tenantGroup in rows.GroupBy(r => r.TenantKey, StringComparer.OrdinalIgnoreCase))
        {
            var tenantKey = tenantGroup.Key;
            var depts = tenantGroup
                .Where(r => string.Equals(r.Category, MasterCategories.Department, StringComparison.OrdinalIgnoreCase))
                .ToList();

            var deptCodeSet = depts.Select(d => d.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);

            // 1a. Clear self-parenting and dangling parents; restore canonical sub-department parents.
            foreach (var d in depts)
            {
                if (!string.IsNullOrWhiteSpace(d.ParentCode)
                    && (string.Equals(d.Code, d.ParentCode, StringComparison.OrdinalIgnoreCase)
                        || !deptCodeSet.Contains(d.ParentCode)))
                {
                    d.ParentCode = null;
                    d.UpdatedUtc = now;
                    changes++;
                }

                if (canonicalSubDeptParents.TryGetValue(d.Code, out var expectedParent)
                    && deptCodeSet.Contains(expectedParent)
                    && !string.Equals(d.ParentCode, expectedParent, StringComparison.OrdinalIgnoreCase))
                {
                    d.ParentCode = expectedParent;
                    d.UpdatedUtc = now;
                    changes++;
                }
            }

            // 1b. Enforce strict 2-level hierarchy: canonical top departments & any parent with children stay top-level.
            var parentsWithChildren = depts
                .Where(d => !string.IsNullOrWhiteSpace(d.ParentCode))
                .Select(d => d.ParentCode!)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var d in depts)
            {
                if (!string.IsNullOrWhiteSpace(d.ParentCode)
                    && (canonicalTopDepts.Contains(d.Code) || parentsWithChildren.Contains(d.Code)))
                {
                    d.ParentCode = null;
                    d.UpdatedUtc = now;
                    changes++;
                }
            }

            // 2a. Move ERP-synced store / warehouse rows out of Location into dedicated StoreLocation master.
            var locations = tenantGroup
                .Where(r => string.Equals(r.Category, MasterCategories.Location, StringComparison.OrdinalIgnoreCase))
                .ToList();
            var existingStoreCodes = tenantGroup
                .Where(r => string.Equals(r.Category, MasterCategories.StoreLocation, StringComparison.OrdinalIgnoreCase))
                .Select(r => r.Code)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var movedStores = 0;
            var retiredRegions = 0;
            foreach (var loc in locations)
            {
                if (IsStoreLocationRow(loc))
                {
                    if (!existingStoreCodes.Contains(loc.Code))
                    {
                        loc.Category = MasterCategories.StoreLocation;
                        loc.UpdatedUtc = now;
                        existingStoreCodes.Add(loc.Code);
                        movedStores++;
                        changes++;
                    }
                    else if (loc.IsActive)
                    {
                        loc.IsActive = false;
                        loc.UpdatedUtc = now;
                        changes++;
                    }
                    continue;
                }

                if (retiredRegionCodes.Contains(loc.Code) && loc.IsActive)
                {
                    loc.IsActive = false;
                    loc.UpdatedUtc = now;
                    retiredRegions++;
                    changes++;
                }
            }

            // 2b. Ensure clean individual Kapson city locations exist when normalizing Kapson's location master.
            var remainingLocCodes = locations
                .Where(l => string.Equals(l.Category, MasterCategories.Location, StringComparison.OrdinalIgnoreCase))
                .Select(l => l.Code)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            if (string.Equals(tenantKey, "kapson", StringComparison.OrdinalIgnoreCase)
                && (movedStores > 0 || retiredRegions > 0 || remainingLocCodes.Contains("CHD_MOH") || remainingLocCodes.Contains("CHANDIGARH")))
            {
                foreach (var (code, name, sortOrder) in canonicalKapsonCities)
                {
                    if (!remainingLocCodes.Contains(code))
                    {
                        addNew(new MasterOptionEntity
                        {
                            TenantKey = tenantKey,
                            Category = MasterCategories.Location,
                            Code = code,
                            Name = name,
                            SortOrder = sortOrder,
                            IsActive = true,
                            UpdatedUtc = now
                        });
                        remainingLocCodes.Add(code);
                        changes++;
                    }
                }
            }
        }

        return changes;
    }

    private static bool IsStoreLocationRow(MasterOptionEntity row) =>
        !string.IsNullOrWhiteSpace(row.ParentCode)
        || row.Code.StartsWith("STR-", StringComparison.OrdinalIgnoreCase)
        || row.Code.StartsWith("STR_", StringComparison.OrdinalIgnoreCase)
        || row.Code.StartsWith("WH-", StringComparison.OrdinalIgnoreCase)
        || row.Code.StartsWith("WH_", StringComparison.OrdinalIgnoreCase)
        || row.Code.StartsWith("STORE", StringComparison.OrdinalIgnoreCase)
        || row.Name.StartsWith("Kapsons ", StringComparison.OrdinalIgnoreCase);

    private static async Task<T> ReadJsonAsync<T>(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Required initial database seed file was not found.", path);
        }

        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, cancellationToken)
            ?? throw new InvalidDataException($"Seed file '{path}' did not contain valid data.");
    }
}
