using Microsoft.EntityFrameworkCore;
using Vispl.HRManagement.DL.ITF.Admin;
using Vispl.HRManagement.DL.Shared;

namespace Vispl.HRManagement.DL.Admin;

public sealed class UserThemePreferenceRepository(HrManagementDbContext dbContext)
    : IUserThemePreferenceRepository
{
    public async Task<UserThemePreferenceRecord?> GetAsync(
        string tenantKey,
        string userId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(tenantKey) || string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        var normalizedTenant = tenantKey.Trim();
        var normalizedUser = userId.Trim();

        var entity = await dbContext.UserThemePreferences
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.TenantKey == normalizedTenant && x.UserId == normalizedUser,
                cancellationToken);

        return entity is null
            ? null
            : new UserThemePreferenceRecord(
                entity.TenantKey,
                entity.UserId,
                entity.ThemeKey,
                entity.CustomPrimaryHex,
                entity.UpdatedUtc);
    }

    public async Task<UserThemePreferenceRecord> SaveAsync(
        string tenantKey,
        string userId,
        string themeKey,
        string? customPrimaryHex,
        CancellationToken cancellationToken = default)
    {
        var normalizedTenant = tenantKey.Trim();
        var normalizedUser = userId.Trim();
        var normalizedTheme = string.IsNullOrWhiteSpace(themeKey) ? "classic-royal" : themeKey.Trim();
        var normalizedHex = string.IsNullOrWhiteSpace(customPrimaryHex) ? null : customPrimaryHex.Trim();
        var now = DateTimeOffset.UtcNow;

        var entity = await dbContext.UserThemePreferences
            .FirstOrDefaultAsync(
                x => x.TenantKey == normalizedTenant && x.UserId == normalizedUser,
                cancellationToken);

        if (entity is null)
        {
            entity = new UserThemePreferenceEntity
            {
                TenantKey = normalizedTenant,
                UserId = normalizedUser,
                ThemeKey = normalizedTheme,
                CustomPrimaryHex = normalizedHex,
                UpdatedUtc = now
            };
            dbContext.UserThemePreferences.Add(entity);
        }
        else
        {
            entity.ThemeKey = normalizedTheme;
            entity.CustomPrimaryHex = normalizedHex;
            entity.UpdatedUtc = now;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return new UserThemePreferenceRecord(
            entity.TenantKey,
            entity.UserId,
            entity.ThemeKey,
            entity.CustomPrimaryHex,
            entity.UpdatedUtc);
    }
}
