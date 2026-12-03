namespace Vispl.HRManagement.BM.ITF.Admin;

public sealed record UserThemePreferenceDto(
    string ThemeKey,
    string? CustomPrimaryHex,
    DateTimeOffset UpdatedUtc);

public interface IUserThemePreferenceService
{
    Task<UserThemePreferenceDto?> GetAsync(
        string tenantKey,
        string userId,
        CancellationToken cancellationToken = default);

    Task<UserThemePreferenceDto> SaveAsync(
        string tenantKey,
        string userId,
        string themeKey,
        string? customPrimaryHex = null,
        CancellationToken cancellationToken = default);
}
