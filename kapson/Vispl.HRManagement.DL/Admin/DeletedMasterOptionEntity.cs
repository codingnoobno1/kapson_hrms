using Microsoft.EntityFrameworkCore;
using Vispl.HRManagement.DL.Shared;

namespace Vispl.HRManagement.DL.Admin;

/// <summary>A master value HR erased. Startup seeding adds any missing value, so it needs to know which are missing on purpose.</summary>
public sealed class DeletedMasterOptionEntity
{
    public long Id { get; set; }
    public string TenantKey { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public DateTimeOffset DeletedUtc { get; set; }
}

/// <summary>Records deletions of anything startup seeding would otherwise add again. The caller saves.</summary>
internal static class SeedDeletions
{
    // Designations, holidays, shifts, and leave policies have tables of their own, so they are told apart by these names.
    public const string Designation = "Designation";
    public const string Holiday = "Holiday";
    public const string Shift = "Shift";
    public const string LeavePolicy = "LeavePolicy";

    public static string HolidayCode(DateOnly date, string? locationCode)
    {
        var code = $"{date:yyyy-MM-dd}:{locationCode}";
        return code.Length > 80 ? code[..80] : code;
    }

    public static async Task RememberDeletedAsync(
        this HrManagementDbContext dbContext, string tenantKey, string category, string code, CancellationToken cancellationToken)
    {
        if (!await dbContext.DeletedMasterOptions.AnyAsync(
                item => item.TenantKey == tenantKey && item.Category == category && item.Code == code, cancellationToken))
        {
            dbContext.DeletedMasterOptions.Add(new DeletedMasterOptionEntity
            {
                TenantKey = tenantKey, Category = category, Code = code, DeletedUtc = DateTimeOffset.UtcNow
            });
        }
    }

    public static async Task<IReadOnlyList<(string TenantKey, string Code)>> GetDeletedAsync(
        this HrManagementDbContext dbContext, string category, CancellationToken cancellationToken) =>
        (await dbContext.DeletedMasterOptions
            .Where(item => item.Category == category)
            .Select(item => new { item.TenantKey, item.Code })
            .ToListAsync(cancellationToken))
        .Select(item => (item.TenantKey, item.Code)).ToList();
}
