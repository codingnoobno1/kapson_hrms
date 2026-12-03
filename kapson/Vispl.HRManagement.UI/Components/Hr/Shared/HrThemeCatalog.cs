using System.Globalization;

namespace Vispl.HRManagement.UI.Components.Hr.Shared;

public sealed record HrThemePreset(
    string Key,
    string Name,
    string Genre,
    string Tagline,
    string Primary,
    string PrimaryDark,
    string PrimarySoft,
    string Accent,
    string PageBg,
    string Surface,
    string SurfaceAlt,
    string Border,
    string Text,
    string TextMuted,
    bool IsDark = false);

public static class HrThemeCatalog
{
    public const string DefaultKey = "classic-royal";

    public static readonly string[] Genres =
    [
        "Corporate & Executive",
        "Luxury & Retail",
        "Nature & Botanical",
        "Warm & Vibrant",
        "Minimal & Pastel",
        "Dark & Noir"
    ];

    public static readonly IReadOnlyList<HrThemePreset> Presets =
    [
        // 1. Corporate & Executive (5)
        new("classic-royal", "Classic Royal Blue", "Corporate & Executive", "Original VISPL blue chrome",
            "#3375EA", "#245BC2", "#4A86F0", "#7EE3C8",
            "#F5F7F9", "#FFFFFF", "#F8FAFC", "#E3E8F0", "#16202F", "#64748B"),

        new("midnight-navy", "Midnight Navy", "Corporate & Executive", "Boardroom deep navy",
            "#1E3A5F", "#152945", "#2D5282", "#60A5FA",
            "#F4F6FA", "#FFFFFF", "#F7F9FC", "#DDE3EE", "#111C2D", "#5E6B80"),

        new("oxford-indigo", "Oxford Indigo", "Corporate & Executive", "Executive royal indigo",
            "#3730A3", "#282280", "#4F46E5", "#A5B4FC",
            "#F5F5FC", "#FFFFFF", "#F8F8FE", "#E2E3F3", "#1A183B", "#636285"),

        new("slate-graphite", "Slate Graphite", "Corporate & Executive", "Crisp monochrome slate",
            "#334155", "#1E293B", "#475569", "#38BDF8",
            "#F4F6F8", "#FFFFFF", "#F8FAFC", "#E2E8F0", "#0F172A", "#64748B"),

        new("steel-horizon", "Steel Horizon", "Corporate & Executive", "Bright enterprise cobalt",
            "#2563EB", "#1D4ED8", "#3B82F6", "#93C5FD",
            "#F3F6FB", "#FFFFFF", "#F7FAFF", "#DCE5F4", "#142038", "#5C6B82"),

        // 2. Luxury & Retail (5)
        new("kapson-burgundy", "Kapson Burgundy", "Luxury & Retail", "Signature flagship wine",
            "#7C1D3A", "#5B1329", "#9B2C4D", "#F5C469",
            "#FAF6F7", "#FFFFFF", "#FDF9FA", "#EEDCE1", "#261218", "#765B64"),

        new("champagne-gold", "Champagne Gold", "Luxury & Retail", "Warm atelier gold & bronze",
            "#9A6B16", "#78510E", "#B88424", "#FDE68A",
            "#FAF8F3", "#FFFFFF", "#FDFBF7", "#EAE2D2", "#261E11", "#786B55"),

        new("velvet-plum", "Velvet Plum", "Luxury & Retail", "Boutique amethyst velvet",
            "#6B21A8", "#511682", "#7E22CE", "#E9D5FF",
            "#F9F6FC", "#FFFFFF", "#FCF9FE", "#E8DDF2", "#231433", "#6F5B82"),

        new("espresso-bronze", "Espresso Bronze", "Luxury & Retail", "Rich leather & roasted cocoa",
            "#6F4518", "#52310F", "#8B5A24", "#F2C57C",
            "#FAF7F4", "#FFFFFF", "#FCF9F6", "#EAE0D5", "#261A10", "#766454"),

        new("obsidian-luxe", "Obsidian Luxe", "Luxury & Retail", "Editorial black & gold",
            "#18181B", "#09090B", "#27272A", "#EAB308",
            "#F6F6F7", "#FFFFFF", "#FAFAFB", "#E4E4E7", "#18181B", "#63636B"),

        // 3. Nature & Botanical (5)
        new("emerald-forest", "Emerald Forest", "Nature & Botanical", "Fresh botanical emerald",
            "#047857", "#065F46", "#059669", "#6EE7B7",
            "#F3FAF7", "#FFFFFF", "#F7FCFA", "#D8ECE4", "#102820", "#557268"),

        new("ocean-teal", "Ocean Teal", "Nature & Botanical", "Calm coastal teal",
            "#0F766E", "#115E59", "#14B8A6", "#99F6E4",
            "#F3FAFA", "#FFFFFF", "#F7FCFC", "#D8ECEB", "#112827", "#557170"),

        new("deep-pine", "Deep Pine", "Nature & Botanical", "Nordic evergreen pine",
            "#14532D", "#0E3D20", "#166534", "#86EFAC",
            "#F4F9F5", "#FFFFFF", "#F8FCF9", "#DCE9DF", "#122618", "#586F5E"),

        new("sage-botanical", "Sage Botanical", "Nature & Botanical", "Organic olive & sage",
            "#3F6212", "#304B0D", "#4D7C0F", "#BEF264",
            "#F7FAF2", "#FFFFFF", "#FAFDF6", "#E2EBD6", "#1C2610", "#657157"),

        new("lagoon-aqua", "Lagoon Aqua", "Nature & Botanical", "Clear tropical cyan",
            "#0E7490", "#155E75", "#0891B2", "#67E8F9",
            "#F2FAFC", "#FFFFFF", "#F7FCFE", "#D8EAF0", "#102730", "#56707A"),

        // 4. Warm & Vibrant (5)
        new("sunset-coral", "Sunset Coral", "Warm & Vibrant", "Energetic coral vermilion",
            "#DC4C3E", "#B8372B", "#EA5E50", "#FDE047",
            "#FBF6F5", "#FFFFFF", "#FEF9F8", "#EFE0DE", "#2A1513", "#7A5F5C"),

        new("crimson-ruby", "Crimson Ruby", "Warm & Vibrant", "Bold ruby red",
            "#B91C1C", "#991B1B", "#DC2626", "#FCA5A5",
            "#FBF5F5", "#FFFFFF", "#FEF9F9", "#EEDDDD", "#2B1212", "#7A5B5B"),

        new("amber-marigold", "Amber Marigold", "Warm & Vibrant", "Radiant festive marigold",
            "#B45309", "#92400E", "#D97706", "#FDE68A",
            "#FBF8F3", "#FFFFFF", "#FEFBF7", "#EFE5D6", "#2B1D0E", "#7B6854"),

        new("terracotta-clay", "Terracotta Clay", "Warm & Vibrant", "Artisan burnt sienna",
            "#9A3412", "#7C2D12", "#C2410C", "#FDBA74",
            "#FBF6F4", "#FFFFFF", "#FEFAF8", "#EEE0DA", "#2A1710", "#796056"),

        new("magenta-bloom", "Magenta Bloom", "Warm & Vibrant", "Vibrant fuchsia rose",
            "#BE185D", "#9D174D", "#DB2777", "#F9A8D4",
            "#FBF5F8", "#FFFFFF", "#FEF9FB", "#EEDCE5", "#2B121E", "#7A5B6B"),

        // 5. Minimal & Pastel (5)
        new("nordic-ice", "Nordic Ice", "Minimal & Pastel", "Airy Scandinavian azure",
            "#0284C7", "#0369A1", "#0EA5E9", "#BAE6FD",
            "#F3F9FC", "#FFFFFF", "#F8FCFE", "#DAEAF3", "#0F2433", "#597182"),

        new("lavender-mist", "Lavender Mist", "Minimal & Pastel", "Soft studio violet",
            "#7C3AED", "#6D28D9", "#8B5CF6", "#DDD6FE",
            "#F7F5FC", "#FFFFFF", "#FAF8FE", "#E5DDF5", "#1F1536", "#6B5E85"),

        new("rose-quartz", "Rose Quartz", "Minimal & Pastel", "Refined blush rose",
            "#E11D48", "#BE123C", "#F43F5E", "#FECDD3",
            "#FBF5F7", "#FFFFFF", "#FEF9FA", "#F0DCE2", "#2B1219", "#7B5B64"),

        new("sky-cerulean", "Sky Cerulean", "Minimal & Pastel", "Crisp daylight cerulean",
            "#0369A1", "#075985", "#0284C7", "#7DD3FC",
            "#F4F8FB", "#FFFFFF", "#F8FBFE", "#DCE7F0", "#112331", "#5B6F80"),

        new("warm-sand", "Warm Sand", "Minimal & Pastel", "Calm stone & travertine",
            "#57534E", "#44403C", "#78716C", "#D6D3D1",
            "#F7F6F4", "#FFFFFF", "#FAF9F7", "#E6E3DF", "#1C1917", "#6B6560"),

        // 6. Dark & Noir (5)
        new("carbon-dark", "Carbon Dark", "Dark & Noir", "Sleek charcoal dark mode",
            "#1E293B", "#0F172A", "#334155", "#38BDF8",
            "#0B1120", "#131C31", "#1B2740", "#273552", "#F1F5F9", "#94A3B8", IsDark: true),

        new("cyber-violet", "Cyber Violet", "Dark & Noir", "Deep amethyst night mode",
            "#2E1065", "#1E0945", "#4C1D95", "#C084FC",
            "#0D081A", "#160F29", "#21173B", "#312354", "#F3E8FF", "#A78BFA", IsDark: true),

        new("aurora-teal-dark", "Aurora Teal Dark", "Dark & Noir", "Northern lights deep teal",
            "#113236", "#0A2124", "#164E54", "#2DD4BF",
            "#071517", "#0E2326", "#153237", "#1F454C", "#ECFEFF", "#88B4B8", IsDark: true),

        new("crimson-noir", "Crimson Noir", "Dark & Noir", "Velvet burgundy dark mode",
            "#450A19", "#2E0610", "#6B1128", "#FB7185",
            "#12070A", "#1E0D12", "#2B131A", "#421D28", "#FFF1F2", "#C4959E", IsDark: true),

        new("midnight-emerald", "Midnight Emerald", "Dark & Noir", "Deep forest night mode",
            "#064E3B", "#04382A", "#065F46", "#34D399",
            "#061410", "#0C211B", "#132F27", "#1E453A", "#ECFDF5", "#86B5A6", IsDark: true)
    ];

    public static HrThemePreset Resolve(string? key, string? customPrimaryHex = null)
    {
        var baseTheme = Presets.FirstOrDefault(t =>
            string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase)) ?? Presets[0];

        if (!string.IsNullOrWhiteSpace(customPrimaryHex) && TryParseHex(customPrimaryHex, out var r, out var g, out var b))
        {
            var primary = $"#{r:X2}{g:X2}{b:X2}";
            var dark = Shade(r, g, b, -0.22);
            var soft = Shade(r, g, b, 0.14);
            return baseTheme with
            {
                Primary = primary,
                PrimaryDark = dark,
                PrimarySoft = soft
            };
        }

        return baseTheme;
    }

    public static Dictionary<string, object> ToJsPayload(HrThemePreset theme, string? userId = null, string? customPrimaryHex = null)
    {
        return new Dictionary<string, object>
        {
            ["key"] = theme.Key,
            ["userId"] = userId ?? string.Empty,
            ["customPrimaryHex"] = customPrimaryHex ?? string.Empty,
            ["isDark"] = theme.IsDark,
            ["vars"] = new Dictionary<string, string>
            {
                ["--hr-primary"] = theme.Primary,
                ["--hr-primary-dark"] = theme.PrimaryDark,
                ["--hr-primary-soft"] = theme.PrimarySoft,
                ["--hr-accent"] = theme.Accent,
                ["--hr-page-bg"] = theme.PageBg,
                ["--hr-surface"] = theme.Surface,
                ["--hr-surface-alt"] = theme.SurfaceAlt,
                ["--hr-border"] = theme.Border,
                ["--hr-text"] = theme.Text,
                ["--hr-text-muted"] = theme.TextMuted
            }
        };
    }

    private static bool TryParseHex(string hex, out byte r, out byte g, out byte b)
    {
        r = g = b = 0;
        var clean = hex.Trim().TrimStart('#');
        if (clean.Length != 6)
        {
            return false;
        }

        return byte.TryParse(clean[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r)
               && byte.TryParse(clean[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g)
               && byte.TryParse(clean[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b);
    }

    private static string Shade(byte r, byte g, byte b, double delta)
    {
        byte Adj(byte c)
        {
            var v = delta < 0
                ? c * (1.0 + delta)
                : c + (255 - c) * delta;
            return (byte)Math.Clamp((int)Math.Round(v), 0, 255);
        }

        return $"#{Adj(r):X2}{Adj(g):X2}{Adj(b):X2}";
    }
}
