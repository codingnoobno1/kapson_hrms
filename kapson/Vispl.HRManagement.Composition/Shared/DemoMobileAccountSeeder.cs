using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Vispl.HRManagement.Contracts.Admin;
using Vispl.HRManagement.DL.Employee;
using Vispl.HRManagement.DL.Recruitment;
using Vispl.HRManagement.DL.Shared;
using Vispl.HRManagement.Identity.Admin;

namespace Vispl.HRManagement.Composition.Shared;

/// <summary>
/// Idempotently enables ready-to-test mobile accounts on the `kapson` tenant for:
/// - HR App (`hr.demo`)
/// - Employee App — Hired staff (`emp.hired1`, `emp.hired2`)
/// - Employee App — Not-hired / Pre-joining onboarding (`emp.joiner1`, `emp.joiner2`)
/// </summary>
public static class DemoMobileAccountSeeder
{
    private const string TenantKey = "kapson";
    private const string DemoPassword = "Kapson@2026!";
    private const string HrRoleName = "DemoMobileHr";
    private const string EmpRoleName = "DemoMobileEmployee";

    public static async Task SeedAsync(IServiceProvider services, CancellationToken ct = default)
    {
        var identityDb = services.GetRequiredService<AdminIdentityDbContext>();
        var hrDb = services.GetRequiredService<HrManagementDbContext>();
        var userManager = services.GetRequiredService<UserManager<AdminUser>>();
        var roleManager = services.GetRequiredService<RoleManager<HrRole>>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("DemoMobileAccountSeeder");

        var hrRole = await EnsureRoleAsync(
            identityDb, roleManager, HrRoleName, "DEMO_MOBILE_HR", "HR Mobile Reviewer",
            AccountPortal.Hr, HrPermissionCatalog.All.Select(p => p.Key).ToList(), ct);

        var empPermissions = HrPermissionCatalog.All
            .Where(p => p.Key.StartsWith("SELF.", StringComparison.OrdinalIgnoreCase)
                        || p.Key.StartsWith("ATTENDANCE.", StringComparison.OrdinalIgnoreCase)
                        || p.Key.StartsWith("LEAVE.", StringComparison.OrdinalIgnoreCase)
                        || p.Key.StartsWith("MOVEMENT.", StringComparison.OrdinalIgnoreCase)
                        || p.Key.StartsWith("GATEPASS.", StringComparison.OrdinalIgnoreCase)
                        || p.Key.StartsWith("ONDUTY.", StringComparison.OrdinalIgnoreCase)
                        || p.Key.StartsWith("PAYROLL.SELF", StringComparison.OrdinalIgnoreCase)
                        || p.Key.StartsWith("POLICIES.", StringComparison.OrdinalIgnoreCase)
                        || p.Key.StartsWith("NOTIFICATIONS.", StringComparison.OrdinalIgnoreCase)
                        || p.Key.StartsWith("SEARCH.", StringComparison.OrdinalIgnoreCase)
                        || p.Key.StartsWith("CALENDAR.", StringComparison.OrdinalIgnoreCase)
                        || p.Key.StartsWith("EMPLOYEES.VIEW", StringComparison.OrdinalIgnoreCase))
            .Select(p => p.Key)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var empRole = await EnsureRoleAsync(
            identityDb, roleManager, EmpRoleName, "DEMO_MOBILE_EMP", "Employee Mobile Access",
            AccountPortal.Employee, empPermissions, ct);

        // 1. Hired active employees (no pending onboarding checklist -> full Work Home)
        var hiredEmployees = await hrDb.Employees
            .Where(e => e.TenantKey == TenantKey && e.IsActive && !e.IsDraft && e.CandidateId == null)
            .OrderBy(e => e.Id)
            .Take(2)
            .ToListAsync(ct);

        if (hiredEmployees.Count > 0)
        {
            await EnsureMobileUserAsync(
                userManager, hrDb, logger,
                userName: "hr.demo",
                email: "hr.demo@kapsons.com",
                displayName: "Kapson HR Mobile",
                portal: AccountPortal.Hr,
                roleName: hrRole.Name!,
                employee: hiredEmployees[0],
                linkEmployeeAccountId: false,
                ct: ct);

            await EnsureMobileUserAsync(
                userManager, hrDb, logger,
                userName: "emp.hired1",
                email: "emp.hired1@kapsons.com",
                displayName: $"{hiredEmployees[0].LegalFirstName} {hiredEmployees[0].LegalLastName}".Trim(),
                portal: AccountPortal.Employee,
                roleName: empRole.Name!,
                employee: hiredEmployees[0],
                linkEmployeeAccountId: true,
                ct: ct);
        }

        if (hiredEmployees.Count > 1)
        {
            await EnsureMobileUserAsync(
                userManager, hrDb, logger,
                userName: "emp.hired2",
                email: "emp.hired2@kapsons.com",
                displayName: $"{hiredEmployees[1].LegalFirstName} {hiredEmployees[1].LegalLastName}".Trim(),
                portal: AccountPortal.Employee,
                roleName: empRole.Name!,
                employee: hiredEmployees[1],
                linkEmployeeAccountId: true,
                ct: ct);
        }

        // 2. Not-hired / Pre-joining onboarding candidates -> Employee App opens Onboarding Checklist Home
        var activeOnboardings = await hrDb.Onboardings
            .Where(o => o.TenantKey == TenantKey)
            .OrderBy(o => o.Id)
            .ToListAsync(ct);

        var nonHiredOnboardings = new List<(long CandidateId, long ApplicationId, DateOnly? JoiningOn)>();
        foreach (var ob in activeOnboardings)
        {
            var app = await hrDb.Applications.AsNoTracking()
                .FirstOrDefaultAsync(a => a.TenantKey == TenantKey && a.Id == ob.ApplicationId, ct);
            if (app is not null && !string.Equals(app.Stage, "Hired", StringComparison.OrdinalIgnoreCase))
            {
                nonHiredOnboardings.Add((ob.CandidateId, ob.ApplicationId, ob.JoiningOn));
            }
            if (nonHiredOnboardings.Count >= 2) break;
        }

        for (var i = 0; i < nonHiredOnboardings.Count; i++)
        {
            var (candidateId, _, joiningOn) = nonHiredOnboardings[i];
            var cand = await hrDb.Candidates.AsNoTracking()
                .FirstOrDefaultAsync(c => c.TenantKey == TenantKey && c.Id == candidateId, ct);
            if (cand is null) continue;

            var empNumber = $"JOIN-{i + 1:000}";
            var joinerEmp = await hrDb.Employees
                .FirstOrDefaultAsync(e => e.TenantKey == TenantKey && (e.CandidateId == candidateId || e.EmployeeNumber == empNumber), ct);

            if (joinerEmp is null)
            {
                var nameParts = (cand.FullName ?? $"Joiner {i + 1}").Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
                var now = DateTimeOffset.UtcNow;
                joinerEmp = new EmployeeEntity
                {
                    TenantKey = TenantKey,
                    EmployeeNumber = empNumber,
                    LegalFirstName = nameParts.Length > 0 ? nameParts[0] : "Joiner",
                    LegalLastName = nameParts.Length > 1 ? nameParts[1] : $"{i + 1}",
                    Email = $"emp.joiner{i + 1}@kapsons.com",
                    Phone = cand.Phone ?? "9876500001",
                    JoinedOn = joiningOn ?? DateOnly.FromDateTime(DateTime.Today.AddDays(7)),
                    EmploymentTypeCode = "FULL_TIME",
                    EmploymentStatusCode = "Onboarding",
                    JobTitle = "New Joiner (Pre-Joining)",
                    DepartmentCode = hiredEmployees.FirstOrDefault()?.DepartmentCode ?? "OPS",
                    LocationCode = hiredEmployees.FirstOrDefault()?.LocationCode ?? "HO",
                    CandidateId = candidateId,
                    IsActive = true,
                    IsDraft = false,
                    CreatedUtc = now,
                    UpdatedUtc = now
                };
                hrDb.Employees.Add(joinerEmp);
                await hrDb.SaveChangesAsync(ct);
            }
            else if (joinerEmp.CandidateId != candidateId)
            {
                joinerEmp.CandidateId = candidateId;
                joinerEmp.UpdatedUtc = DateTimeOffset.UtcNow;
                await hrDb.SaveChangesAsync(ct);
            }

            await EnsureMobileUserAsync(
                userManager, hrDb, logger,
                userName: $"emp.joiner{i + 1}",
                email: $"emp.joiner{i + 1}@kapsons.com",
                displayName: $"{joinerEmp.LegalFirstName} {joinerEmp.LegalLastName}".Trim(),
                portal: AccountPortal.Employee,
                roleName: empRole.Name!,
                employee: joinerEmp,
                linkEmployeeAccountId: true,
                ct: ct);
        }

        // If fewer than 2 non-hired onboardings existed in DB, create demo pre-joining candidates & checklists.
        if (nonHiredOnboardings.Count < 2)
        {
            var job = await hrDb.JobOpenings.AsNoTracking()
                .Where(j => j.TenantKey == TenantKey)
                .OrderBy(j => j.Id)
                .FirstOrDefaultAsync(ct);

            if (job is not null)
            {
                (string User, string First, string Last, string EmpNo, string Phone)[] demoJoiners =
                [
                    ("emp.joiner1", "Aarav", "Mehta", "JOIN-001", "9876541001"),
                    ("emp.joiner2", "Riya", "Kapoor", "JOIN-002", "9876541002")
                ];

                for (var idx = nonHiredOnboardings.Count; idx < demoJoiners.Length; idx++)
                {
                    var d = demoJoiners[idx];
                    var email = $"{d.User}@kapsons.com";
                    var now = DateTimeOffset.UtcNow;

                    var cand = await hrDb.Candidates
                        .FirstOrDefaultAsync(c => c.TenantKey == TenantKey && c.Email == email, ct);
                    if (cand is null)
                    {
                        cand = new CandidateEntity
                        {
                            TenantKey = TenantKey,
                            Email = email,
                            FullName = $"{d.First} {d.Last}",
                            Phone = d.Phone,
                            CurrentLocation = "Chandigarh",
                            TotalExperienceYears = 2m,
                            CreatedUtc = now,
                            UpdatedUtc = now
                        };
                        hrDb.Candidates.Add(cand);
                        await hrDb.SaveChangesAsync(ct);
                    }

                    var app = await hrDb.Applications
                        .FirstOrDefaultAsync(a => a.TenantKey == TenantKey && a.CandidateId == cand.Id, ct);
                    if (app is null)
                    {
                        app = new ApplicationEntity
                        {
                            TenantKey = TenantKey,
                            JobOpeningId = job.Id,
                            CandidateId = cand.Id,
                            Stage = "Offer",
                            Source = "CareerSite",
                            ConsentGranted = true,
                            ConsentPolicyVersion = "1.0",
                            ConsentUtc = now,
                            AppliedUtc = now.AddDays(-5),
                            StageChangedUtc = now.AddDays(-1),
                            UpdatedUtc = now
                        };
                        hrDb.Applications.Add(app);
                        await hrDb.SaveChangesAsync(ct);
                    }

                    var ob = await hrDb.Onboardings
                        .FirstOrDefaultAsync(o => o.TenantKey == TenantKey && o.CandidateId == cand.Id, ct);
                    if (ob is null)
                    {
                        ob = new OnboardingEntity
                        {
                            TenantKey = TenantKey,
                            ApplicationId = app.Id,
                            CandidateId = cand.Id,
                            Stage = "InProgress",
                            JoiningOn = DateOnly.FromDateTime(DateTime.Today.AddDays(7)),
                            StartedUtc = now.AddDays(-1),
                            UpdatedUtc = now
                        };
                        hrDb.Onboardings.Add(ob);
                        await hrDb.SaveChangesAsync(ct);

                        hrDb.OnboardingTasks.AddRange(
                            new OnboardingTaskEntity { TenantKey = TenantKey, OnboardingId = ob.Id, Code = "KYC_ID", Title = "Upload Aadhaar & PAN", Instructions = "Upload clear copies of Aadhaar and PAN card.", TaskType = "Document", OwnerKind = "Candidate", IsRequired = true, SortOrder = 1, Status = "Pending", UpdatedUtc = now },
                            new OnboardingTaskEntity { TenantKey = TenantKey, OnboardingId = ob.Id, Code = "BANK_PROOF", Title = "Submit Bank Cancelled Cheque", Instructions = "Provide salary bank account details and cancelled cheque.", TaskType = "Document", OwnerKind = "Candidate", IsRequired = true, SortOrder = 2, Status = "Pending", UpdatedUtc = now },
                            new OnboardingTaskEntity { TenantKey = TenantKey, OnboardingId = ob.Id, Code = "HR_BGV", Title = "HR Background Verification", Instructions = "HR verifies identity and prior employment.", TaskType = "Verification", OwnerKind = "Hr", IsRequired = true, SortOrder = 3, Status = "InProgress", UpdatedUtc = now },
                            new OnboardingTaskEntity { TenantKey = TenantKey, OnboardingId = ob.Id, Code = "HR_KIT", Title = "Prepare Store ID & Welcome Kit", Instructions = "Issue employee ID badge and store uniform.", TaskType = "Checklist", OwnerKind = "Hr", IsRequired = false, SortOrder = 4, Status = "Pending", UpdatedUtc = now }
                        );
                        await hrDb.SaveChangesAsync(ct);
                    }

                    var joinerEmp = await hrDb.Employees
                        .FirstOrDefaultAsync(e => e.TenantKey == TenantKey && (e.CandidateId == cand.Id || e.EmployeeNumber == d.EmpNo), ct);
                    if (joinerEmp is null)
                    {
                        joinerEmp = new EmployeeEntity
                        {
                            TenantKey = TenantKey,
                            EmployeeNumber = d.EmpNo,
                            LegalFirstName = d.First,
                            LegalLastName = d.Last,
                            Email = email,
                            Phone = d.Phone,
                            JoinedOn = ob.JoiningOn ?? DateOnly.FromDateTime(DateTime.Today.AddDays(7)),
                            EmploymentTypeCode = "FULL_TIME",
                            EmploymentStatusCode = "Onboarding",
                            JobTitle = "New Joiner (Pre-Joining)",
                            DepartmentCode = hiredEmployees.FirstOrDefault()?.DepartmentCode ?? "OPS",
                            LocationCode = hiredEmployees.FirstOrDefault()?.LocationCode ?? "HO",
                            CandidateId = cand.Id,
                            IsActive = true,
                            IsDraft = false,
                            CreatedUtc = now,
                            UpdatedUtc = now
                        };
                        hrDb.Employees.Add(joinerEmp);
                        await hrDb.SaveChangesAsync(ct);
                    }

                    await EnsureMobileUserAsync(
                        userManager, hrDb, logger,
                        userName: d.User,
                        email: email,
                        displayName: $"{d.First} {d.Last}",
                        portal: AccountPortal.Employee,
                        roleName: empRole.Name!,
                        employee: joinerEmp,
                        linkEmployeeAccountId: true,
                        ct: ct);
                }
            }
        }
    }

    private static async Task<HrRole> EnsureRoleAsync(
        AdminIdentityDbContext identityDb,
        RoleManager<HrRole> roleManager,
        string roleName,
        string roleCode,
        string displayName,
        AccountPortal portal,
        IReadOnlyList<string> permissionKeys,
        CancellationToken ct)
    {
        var role = await roleManager.Roles.FirstOrDefaultAsync(r => r.Name == roleName, ct);
        if (role is null)
        {
            role = new HrRole
            {
                Name = roleName,
                RoleCode = roleCode,
                DisplayName = displayName,
                Description = "Demo mobile app access role.",
                Portal = portal,
                TenantKey = TenantKey,
                IsSystem = false,
                IsActive = true,
                CreatedUtc = DateTimeOffset.UtcNow,
                UpdatedUtc = DateTimeOffset.UtcNow
            };
            await roleManager.CreateAsync(role);
        }

        var existingKeys = await identityDb.RolePermissions
            .Where(rp => rp.RoleId == role.Id)
            .Select(rp => rp.PermissionKey)
            .ToListAsync(ct);

        var missing = permissionKeys
            .Where(k => !existingKeys.Contains(k, StringComparer.OrdinalIgnoreCase))
            .Select(k => new RolePermissionEntity
            {
                RoleId = role.Id,
                PermissionKey = k,
                CreatedUtc = DateTimeOffset.UtcNow
            })
            .ToList();

        if (missing.Count > 0)
        {
            identityDb.RolePermissions.AddRange(missing);
            await identityDb.SaveChangesAsync(ct);
        }

        return role;
    }

    private static async Task EnsureMobileUserAsync(
        UserManager<AdminUser> userManager,
        HrManagementDbContext hrDb,
        ILogger logger,
        string userName,
        string email,
        string displayName,
        AccountPortal portal,
        string roleName,
        EmployeeEntity employee,
        bool linkEmployeeAccountId,
        CancellationToken ct)
    {
        var user = await userManager.FindByNameAsync(userName);
        if (user is null)
        {
            user = new AdminUser
            {
                UserName = userName,
                Email = email,
                DisplayName = displayName,
                TenantKey = TenantKey,
                Portal = portal,
                EmployeeNumber = employee.EmployeeNumber,
                IsActive = true,
                MobileAccessEnabled = true,
                MustChangePassword = false,
                CreatedUtc = DateTimeOffset.UtcNow,
                UpdatedUtc = DateTimeOffset.UtcNow
            };
            var created = await userManager.CreateAsync(user, DemoPassword);
            if (!created.Succeeded)
            {
                logger.LogWarning("Could not seed demo mobile account {User}: {Err}",
                    userName, string.Join("; ", created.Errors.Select(e => e.Description)));
                return;
            }
        }
        else
        {
            var dirty = false;
            if (!user.MobileAccessEnabled) { user.MobileAccessEnabled = true; dirty = true; }
            if (!user.IsActive) { user.IsActive = true; dirty = true; }
            if (user.MustChangePassword) { user.MustChangePassword = false; dirty = true; }
            if (!string.Equals(user.EmployeeNumber, employee.EmployeeNumber, StringComparison.OrdinalIgnoreCase))
            {
                user.EmployeeNumber = employee.EmployeeNumber;
                dirty = true;
            }
            if (dirty)
            {
                user.UpdatedUtc = DateTimeOffset.UtcNow;
                await userManager.UpdateAsync(user);
            }
        }

        if (!await userManager.IsInRoleAsync(user, roleName))
        {
            await userManager.AddToRoleAsync(user, roleName);
        }

        if (linkEmployeeAccountId && employee.AccountId != user.Id)
        {
            employee.AccountId = user.Id;
            employee.UpdatedUtc = DateTimeOffset.UtcNow;
            await hrDb.SaveChangesAsync(ct);
        }
    }
}
