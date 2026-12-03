namespace Vispl.HRManagement.DL.Admin;

public sealed class UserThemePreferenceEntity
{
    public long Id { get; set; }
    public string TenantKey { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string ThemeKey { get; set; } = "classic-royal";
    public string? CustomPrimaryHex { get; set; }
    public DateTimeOffset UpdatedUtc { get; set; } = DateTimeOffset.UtcNow;
}
