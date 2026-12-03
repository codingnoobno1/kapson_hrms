using Vispl.HRManagement.BM.ITF.Admin;
using Vispl.HRManagement.DL.ITF.Admin;

namespace Vispl.HRManagement.BM.Admin;

public sealed class UserThemePreferenceService(IUserThemePreferenceRepository repository)
    : IUserThemePreferenceService
{
    public async Task<UserThemePreferenceDto?> GetAsync(
        string tenantKey,
        string userId,
        CancellationToken cancellationToken = default)
    {
        var record = await repository.GetAsync(tenantKey, userId, cancellationToken);
        return record is null
            ? null
            : new UserThemePreferenceDto(record.ThemeKey, record.CustomPrimaryHex, record.UpdatedUtc);
    }

    public async Task<UserThemePreferenceDto> SaveAsync(
        string tenantKey,
        string userId,
        string themeKey,
        string? customPrimaryHex = null,
        CancellationToken cancellationToken = default)
    {
        var saved = await repository.SaveAsync(tenantKey, userId, themeKey, customPrimaryHex, cancellationToken);
        return new UserThemePreferenceDto(saved.ThemeKey, saved.CustomPrimaryHex, saved.UpdatedUtc);
    }
}
