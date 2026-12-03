namespace Vispl.HRManagement.DL.ITF.Admin;

public sealed record UserThemePreferenceRecord(
    string TenantKey,
    string UserId,
    string ThemeKey,
    string? CustomPrimaryHex,
    DateTimeOffset UpdatedUtc);

public interface IUserThemePreferenceRepository
{
    Task<UserThemePreferenceRecord?> GetAsync(
        string tenantKey,
        string userId,
        CancellationToken cancellationToken = default);

    Task<UserThemePreferenceRecord> SaveAsync(
        string tenantKey,
        string userId,
        string themeKey,
        string? customPrimaryHex,
        CancellationToken cancellationToken = default);
}
