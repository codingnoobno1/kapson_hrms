namespace Vispl.HRManagement.VO.Employee;

public sealed record EmployeeSkillRecord(
    long Id,
    string TenantKey,
    long EmployeeId,
    string SkillCode,
    string SkillName,
    string ProficiencyLevel,
    decimal? YearsExperience,
    DateTimeOffset CreatedUtc);
