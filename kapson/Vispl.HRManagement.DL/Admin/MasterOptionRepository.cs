using Microsoft.EntityFrameworkCore;
using Vispl.HRManagement.Contracts.Admin;
using Vispl.HRManagement.DL.ITF.Admin;
using Vispl.HRManagement.DL.Shared;
using Vispl.HRManagement.VO.Admin;

namespace Vispl.HRManagement.DL.Admin;

public sealed class MasterOptionRepository(HrManagementDbContext dbContext) : IMasterOptionRepository
{
    public async Task<IReadOnlyList<MasterOptionRecord>> GetAllAsync(string tenantKey, CancellationToken cancellationToken = default) =>
        (await dbContext.MasterOptions.AsNoTracking().Where(item => item.TenantKey == tenantKey)
            .OrderBy(item => item.Category).ThenBy(item => item.SortOrder).ThenBy(item => item.Name).ToListAsync(cancellationToken))
        .Select(ToRecord).ToList();

    public async Task<IReadOnlyList<MasterOptionRecord>> GetActiveAsync(string tenantKey, string category, CancellationToken cancellationToken = default) =>
        (await dbContext.MasterOptions.AsNoTracking().Where(item => item.TenantKey == tenantKey && item.Category == category && item.IsActive)
            .OrderBy(item => item.SortOrder).ThenBy(item => item.Name).ToListAsync(cancellationToken))
        .Select(ToRecord).ToList();

    public async Task<long> UpsertAsync(MasterOptionRecord option, CancellationToken cancellationToken = default)
    {
        var entity = option.Id == 0 ? null : await dbContext.MasterOptions.SingleOrDefaultAsync(item => item.Id == option.Id, cancellationToken);
        if (entity is null) { entity = new MasterOptionEntity(); dbContext.MasterOptions.Add(entity); }
        entity.TenantKey = option.TenantKey;
        entity.Category = option.Category;
        entity.Code = option.Code;
        entity.Name = option.Name;
        entity.SortOrder = option.SortOrder;
        entity.ParentCode = option.ParentCode;
        entity.Description = option.Description;
        entity.MetadataJson = option.MetadataJson;
        entity.IsActive = option.IsActive;
        entity.UpdatedUtc = option.UpdatedUtc;
        await dbContext.SaveChangesAsync(cancellationToken);
        return entity.Id;
    }

    public async Task<IReadOnlyList<(string Kind, int Count)>> GetUsageAsync(MasterOptionRecord option, CancellationToken cancellationToken = default)
    {
        var tenant = option.TenantKey;
        var code = option.Code;
        var name = option.Name;
        var json = $"\"{code}\"";
        var usage = new List<(string Kind, int Count)>();

        async Task Count(string kind, IQueryable<long> matches)
        {
            var count = await matches.Distinct().CountAsync(cancellationToken);
            if (count > 0) usage.Add((kind, count));
        }

        var employees = dbContext.Employees.Where(e => e.TenantKey == tenant);
        var jobs = dbContext.JobOpenings.Where(j => j.TenantKey == tenant);
        var payroll = dbContext.PayrollLines.Where(p => p.TenantKey == tenant);
        var addresses = dbContext.EmployeeAddresses.Where(a => a.TenantKey == tenant);
        var education = dbContext.EmployeeEducation.Where(e => e.TenantKey == tenant);

        // Job openings hold what the recruiter saw, which can be the name rather than the code.
        switch (option.Category)
        {
            case MasterCategories.Department:
                await Count("employee", employees.Where(e => e.DepartmentCode == code || e.SubDepartmentCode == code).Select(e => e.Id));
                await Count("designation", dbContext.Designations.Where(d => d.TenantKey == tenant && d.DepartmentCode == code).Select(d => d.Id));
                await Count("job opening", jobs.Where(j => j.Department == code || j.Department == name).Select(j => j.Id));
                await Count("payroll record", payroll.Where(p => p.DepartmentCode == code).Select(p => p.Id));
                await Count("offer", dbContext.Set<OnboardingOfferEntity>().Where(o => o.TenantKey == tenant && o.DepartmentCode == code).Select(o => o.Id));
                break;
            case MasterCategories.Division:
                await Count("employee", employees.Where(e => e.DivisionCode == code).Select(e => e.Id));
                await Count("payroll record", payroll.Where(p => p.DivisionCode == code).Select(p => p.Id));
                break;
            case MasterCategories.Grade:
                await Count("employee", employees.Where(e => e.GradeCode == code).Select(e => e.Id));
                await Count("designation", dbContext.Designations.Where(d => d.TenantKey == tenant && d.GradeCode == code).Select(d => d.Id));
                await Count("salary structure", dbContext.GradeSalaryStructures.Where(g => g.TenantKey == tenant && g.GradeCode == code).Select(g => g.Id));
                await Count("payroll record", payroll.Where(p => p.GradeCode == code).Select(p => p.Id));
                break;
            case MasterCategories.AllowanceType:
            case MasterCategories.DeductionType:
                await Count("salary structure", dbContext.GradeSalaryStructures.Where(g => g.TenantKey == tenant && g.ComponentsJson.Contains(json)).Select(g => g.Id));
                await Count("employee", dbContext.EmployeeSalaryConfigs.Where(c => c.TenantKey == tenant && c.ComponentsJson.Contains(json)).Select(c => c.EmployeeId));
                break;
            case MasterCategories.Gender:
                await Count("employee", employees.Where(e => e.GenderCode == code).Select(e => e.Id));
                break;
            case MasterCategories.MaritalStatus:
                await Count("employee", employees.Where(e => e.MaritalStatusCode == code).Select(e => e.Id));
                break;
            case MasterCategories.BloodGroup:
                await Count("employee", employees.Where(e => e.BloodGroupCode == code).Select(e => e.Id));
                break;
            case MasterCategories.Religion:
                await Count("employee", employees.Where(e => e.ReligionCode == code).Select(e => e.Id));
                break;
            case MasterCategories.Nationality:
                await Count("employee", employees.Where(e => e.NationalityCode == code).Select(e => e.Id));
                break;
            case MasterCategories.Occupation:
                await Count("employee", employees.Where(e => e.FatherOccupationCode == code || e.MotherOccupationCode == code || e.SpouseOccupationCode == code).Select(e => e.Id));
                break;
            case MasterCategories.Relation:
                await Count("employee", dbContext.EmployeeDependants.Where(d => d.TenantKey == tenant && d.RelationCode == code).Select(d => d.EmployeeId)
                    .Union(dbContext.EmployeeContacts.Where(c => c.TenantKey == tenant && (c.Relationship == code || c.Relationship == name)).Select(c => c.EmployeeId)));
                break;
            case MasterCategories.EducationLevel:
                await Count("employee", education.Where(e => e.EducationLevelCode == code).Select(e => e.EmployeeId));
                break;
            case MasterCategories.Qualification:
                await Count("employee", education.Where(e => e.QualificationCode == code).Select(e => e.EmployeeId));
                break;
            case MasterCategories.LeavingReason:
                await Count("employee", dbContext.EmployeeLeavingDetails.Where(l => l.TenantKey == tenant && l.LeavingReasonCode == code).Select(l => l.EmployeeId)
                    .Union(dbContext.EmployeePreviousEmployment.Where(l => l.TenantKey == tenant && l.LeavingReasonCode == code).Select(l => l.EmployeeId)));
                break;
            case MasterCategories.Country:
                await Count("employee", addresses.Where(a => a.CountryCode == code).Select(a => a.EmployeeId));
                break;
            case MasterCategories.State:
                await Count("employee", addresses.Where(a => a.StateCode == code).Select(a => a.EmployeeId));
                break;
            case MasterCategories.City:
                await Count("employee", addresses.Where(a => a.CityCode == code).Select(a => a.EmployeeId));
                break;
            case MasterCategories.Location:
            case MasterCategories.StoreLocation:
                await Count("employee", employees.Where(e => e.LocationCode == code).Select(e => e.Id));
                await Count("job opening", jobs.Where(j => j.Location == code || j.Location == name).Select(j => j.Id));
                await Count("holiday", dbContext.LeaveHolidays.Where(h => h.TenantKey == tenant && h.LocationCode == code).Select(h => h.Id));
                await Count("offer", dbContext.Set<OnboardingOfferEntity>().Where(o => o.TenantKey == tenant && o.LocationCode == code).Select(o => o.Id));
                break;
            case MasterCategories.Skill:
                await Count("employee", dbContext.Set<EmployeeSkillEntity>().Where(s => s.TenantKey == tenant && s.SkillCode == code).Select(s => s.EmployeeId));
                break;
            case MasterCategories.SkillCategory:
                break; // Only skills are filed under it, and those are checked as linked values.
            case MasterCategories.DocumentCategory:
                await Count("employee", dbContext.EmployeeDocuments.Where(d => d.TenantKey == tenant && (d.DocumentType == code || d.DocumentType == name)).Select(d => d.EmployeeId));
                await Count("application document", dbContext.ApplicationDocuments.Where(d => d.TenantKey == tenant && d.CategoryCode == code).Select(d => d.Id));
                await Count("job opening", jobs.Where(j => j.RequiredDocumentCodesJson.Contains(json)).Select(j => j.Id));
                break;
            case MasterCategories.AdvanceType:
                await Count("loan", dbContext.Loans.Where(l => l.TenantKey == tenant && l.AdvanceTypeCode == code).Select(l => l.Id));
                break;
            default:
                throw new InvalidOperationException($"{MasterCategories.DisplayName(option.Category)} values can only be marked inactive.");
        }

        return usage;
    }

    public async Task DeleteAsync(string tenantKey, IReadOnlyCollection<long> ids, CancellationToken cancellationToken = default)
    {
        var rows = await dbContext.MasterOptions
            .Where(item => item.TenantKey == tenantKey && ids.Contains(item.Id))
            .ToListAsync(cancellationToken);

        foreach (var row in rows)
        {
            await dbContext.RememberDeletedAsync(row.TenantKey, row.Category, row.Code, cancellationToken);
        }

        dbContext.MasterOptions.RemoveRange(rows);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static MasterOptionRecord ToRecord(MasterOptionEntity entity) => new()
    {
        Id = entity.Id, TenantKey = entity.TenantKey, Category = entity.Category, Code = entity.Code,
        Name = entity.Name, SortOrder = entity.SortOrder, ParentCode = entity.ParentCode, Description = entity.Description,
        MetadataJson = entity.MetadataJson,
        IsActive = entity.IsActive, UpdatedUtc = entity.UpdatedUtc
    };
}
