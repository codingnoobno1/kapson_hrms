using Microsoft.EntityFrameworkCore;
using Vispl.HRManagement.Contracts.Admin;
using Vispl.HRManagement.DL.ITF.Admin;
using Vispl.HRManagement.DL.Shared;

namespace Vispl.HRManagement.DL.Admin;

public sealed class KapmanageSummaryRepository(HrManagementDbContext dbContext) : IKapmanageSummaryRepository
{
    public async Task<KapmanageHrmsSummaryDto> GetSummaryAsync(string tenantKey, CancellationToken cancellationToken = default)
    {
        var key = string.IsNullOrWhiteSpace(tenantKey) ? "kapson" : tenantKey.Trim().ToLowerInvariant();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var activeEmployees = await dbContext.Employees.AsNoTracking()
            .CountAsync(e => e.TenantKey == key && e.IsActive, cancellationToken);

        var publishedOpenings = await dbContext.JobOpenings.AsNoTracking()
            .CountAsync(j => j.TenantKey == key && j.IsPublished && (j.ExpiresOn == null || j.ExpiresOn >= today), cancellationToken);

        var totalApplications = await dbContext.Applications.AsNoTracking()
            .CountAsync(a => a.TenantKey == key, cancellationToken);

        var pendingLeaves = await dbContext.LeaveRequests.AsNoTracking()
            .CountAsync(l => l.TenantKey == key && l.State == "Pending", cancellationToken);

        var pendingOnboarding = await dbContext.Onboardings.AsNoTracking()
            .CountAsync(o => o.TenantKey == key && o.Stage == "InProgress", cancellationToken);

        return new KapmanageHrmsSummaryDto(
            TenantKey: key,
            ActiveEmployees: activeEmployees,
            PublishedOpenings: publishedOpenings,
            TotalApplications: totalApplications,
            PendingLeaveRequests: pendingLeaves,
            PendingOnboarding: pendingOnboarding,
            IsLive: true,
            StatusMessage: "Connected to VISPL HRMS via RS256 M2M API.",
            AsOfUtc: DateTimeOffset.UtcNow);
    }
}
