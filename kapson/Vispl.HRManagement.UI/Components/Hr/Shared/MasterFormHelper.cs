using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Vispl.HRManagement.UI.Components.Hr.Shared;

/// <summary>
/// Shared validation, code auto-generation, and date safety helpers for HR &amp; Admin master forms.
/// Keeps client-side form robustness consistent across <c>HrMasterDetail</c>, dedicated master
/// pages (<c>HrDesignations</c>, <c>HrShifts</c>, <c>HrHolidays</c>, <c>HrLeaveTypes</c>,
/// <c>HrGradeSalary</c>), and Admin configuration screens.
/// </summary>
public static partial class MasterFormHelper
{
    /// <summary>
    /// Converts a display name into a clean uppercase master code (e.g. "Retail Ops &amp; Stores" -&gt; "RETAIL_OPS_STORES").
    /// </summary>
    public static string GenerateCode(string? name, int maxLength = 32)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return string.Empty;
        }

        var replaced = NonCodeCharsRegex().Replace(name.Trim().ToUpperInvariant(), "_");
        var collapsed = MultiUnderscoreRegex().Replace(replaced, "_").Trim('_');
        if (collapsed.Length > maxLength)
        {
            collapsed = collapsed[..maxLength].TrimEnd('_');
        }

        return collapsed;
    }

    /// <summary>Normalizes a user-typed code before validation and save.</summary>
    public static string NormalizeCode(string? code) =>
        string.IsNullOrWhiteSpace(code) ? string.Empty : code.Trim().ToUpperInvariant();

    /// <summary>True when <paramref name="code"/> matches standard master code syntax (letters, digits, _ or -).</summary>
    public static bool IsValidCode(string? code)
    {
        var normalized = NormalizeCode(code);
        return normalized.Length > 0 && ValidCodeRegex().IsMatch(normalized);
    }

    /// <summary>
    /// Clamps <paramref name="day"/> to the valid days in <paramref name="year"/>/<paramref name="month"/>
    /// so opening a Holiday form for a non-leap year on Feb 29 never throws <see cref="ArgumentOutOfRangeException"/>.
    /// </summary>
    public static DateOnly SafeDate(int year, int month, int day)
    {
        var clampedYear = Math.Clamp(year, 1900, 2100);
        var clampedMonth = Math.Clamp(month, 1, 12);
        var maxDay = DateTime.DaysInMonth(clampedYear, clampedMonth);
        return new DateOnly(clampedYear, clampedMonth, Math.Clamp(day, 1, maxDay));
    }

    /// <summary>
    /// Validates required metadata fields and numeric invariants for specialized <c>HrMasterDetail</c> screens.
    /// Returns a map of metadata field keys to human-readable validation messages (empty when valid).
    /// </summary>
    public static Dictionary<string, string> ValidateMasterMeta(
        string? masterKey,
        IReadOnlyDictionary<string, string> meta)
    {
        var errors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var key = (masterKey ?? string.Empty).Trim().ToLowerInvariant();

        string Val(string k) => meta.TryGetValue(k, out var v) ? v.Trim() : string.Empty;
        void Require(string k, string label)
        {
            if (string.IsNullOrWhiteSpace(Val(k)))
            {
                errors[k] = $"{label} is required.";
            }
        }

        switch (key)
        {
            case "department-sub-department":
                Require("subDeptName", "Sub Department Name");
                Require("subDeptShort", "Sub Department Short Name");
                break;

            case "qualification":
                Require("level", "Level");
                Require("duration", "Duration");
                break;

            case "allowance-deduction":
                Require("accountType", "Account Type");
                Require("headKind", "Allowance or Deduction");
                Require("subType", "Allowance/Deduction Type");
                Require("roundingMode", "Rounding Mode");
                break;

            case "grade":
                var hasMin = TryNonNegative(Val("minBasic"), out var minBasic);
                var hasMax = TryNonNegative(Val("maxBasic"), out var maxBasic);
                var hasFixed = TryNonNegative(Val("fixedBasic"), out _);
                if (!hasMin) errors["minBasic"] = "Minimum Basic Salary must be 0 or greater.";
                if (!hasMax) errors["maxBasic"] = "Maximum Basic Salary must be 0 or greater.";
                if (!hasFixed) errors["fixedBasic"] = "Fixed Basic Salary must be 0 or greater.";
                if (hasMin && hasMax && maxBasic > 0 && minBasic > maxBasic)
                {
                    errors["maxBasic"] = "Maximum Basic Salary cannot be less than Minimum Basic Salary.";
                }
                if (!TryNonNegative(Val("leaveAllowedMonth"), out _))
                {
                    errors["leaveAllowedMonth"] = "Leave Allowed (Per Month) must be 0 or greater.";
                }
                if (!TryNonNegative(Val("cancelBenefitLeaves"), out _))
                {
                    errors["cancelBenefitLeaves"] = "Cancel Benefit Leaves must be 0 or greater.";
                }
                break;

            case "marital-status":
                if (!TryNonNegative(Val("defaultDependents"), out _))
                {
                    errors["defaultDependents"] = "Default Dependents must be 0 or greater.";
                }
                break;

            case "division-office-location":
                Require("officeLocation", "Office Location");
                Require("officeAddress", "Office Address");
                Require("city", "City");
                Require("state", "State");
                Require("country", "Country");
                break;

            case "document-category":
                Require("subCategory", "Sub Category");
                break;

            case "occupation":
                Require("occCategory", "Category");
                break;
        }

        return errors;
    }

    private static bool TryNonNegative(string text, out decimal value)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            value = 0m;
            return true;
        }

        return decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value) && value >= 0m;
    }

    /// <summary>
    /// Builds an Excel-friendly UTF-8 (with BOM) RFC-4180 CSV document for master table exports (BUG-1509).
    /// </summary>
    public static string BuildCsv(IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string?>> rows)
    {
        var sb = new StringBuilder();
        sb.Append('\uFEFF');
        AppendCsvRow(sb, headers);
        foreach (var row in rows)
        {
            AppendCsvRow(sb, row);
        }
        return sb.ToString();
    }

    /// <summary>Produces a safe, lowercase kebab-case CSV file name (e.g. "department-sub-department-2026-12-29.csv").</summary>
    public static string BuildExportFileName(string title, DateOnly? date = null)
    {
        var slug = NonSlugCharsRegex().Replace((title ?? "export").Trim().ToLowerInvariant(), "-").Trim('-');
        if (string.IsNullOrEmpty(slug)) slug = "export";
        var stamp = (date ?? DateOnly.FromDateTime(DateTime.Today)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return $"{slug}-{stamp}.csv";
    }

    /// <summary>
    /// Computes clean alphanumeric avatar initials from a display name, skipping punctuation tokens
    /// such as "&amp;" (e.g. "HR &amp; Payroll Manager" -> "HP", never "H&amp;" — BUG-1527).
    /// </summary>
    public static string ComputeInitials(string? displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
        {
            return "HR";
        }

        var tokens = displayName
            .Split([' ', '\t', '-', '/', '.', ','], StringSplitOptions.RemoveEmptyEntries)
            .Select(part => new string(part.Where(char.IsLetterOrDigit).ToArray()))
            .Where(clean => clean.Length > 0)
            .ToList();

        if (tokens.Count == 0)
        {
            return "HR";
        }

        if (tokens.Count == 1)
        {
            var single = tokens[0];
            return single.Length >= 2
                ? single[..2].ToUpperInvariant()
                : single.ToUpperInvariant();
        }

        return string.Concat(char.ToUpperInvariant(tokens[0][0]), char.ToUpperInvariant(tokens[1][0]));
    }

    /// <summary>
    /// Strips technical namespace segments (e.g. "Tenant::Kapson::Hr::HR_ADMINISTRATOR") and formats
    /// role labels in clean human-readable English (e.g. "HR Administrator" — BUG-1527).
    /// </summary>
    public static string FormatRoleLabel(string? rawRole)
    {
        if (string.IsNullOrWhiteSpace(rawRole))
        {
            return "HR Portal";
        }

        var leaf = rawRole
            .Split(["::", ":", "/"], StringSplitOptions.RemoveEmptyEntries)
            .LastOrDefault()?.Trim() ?? rawRole.Trim();

        if (string.IsNullOrWhiteSpace(leaf))
        {
            return "HR Portal";
        }

        var words = leaf
            .Replace('_', ' ')
            .Replace('-', ' ')
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);

        var formatted = words.Select(w =>
        {
            var start = 0;
            while (start < w.Length && !char.IsLetterOrDigit(w[start])) start++;
            var end = w.Length - 1;
            while (end >= start && !char.IsLetterOrDigit(w[end])) end--;
            if (start > end) return w;

            var prefix = w[..start];
            var core = w[start..(end + 1)];
            var suffix = w[(end + 1)..];
            var upper = core.ToUpperInvariant();
            if (upper is "HR" or "IT" or "CEO" or "CFO" or "CTO" or "MD" or "VP" or "ERP" or "POS" or "HOD")
            {
                return $"{prefix}{upper}{suffix}";
            }
            return $"{prefix}{CultureInfo.InvariantCulture.TextInfo.ToTitleCase(core.ToLowerInvariant())}{suffix}";
        });

        return string.Join(' ', formatted);
    }

    private static void AppendCsvRow(StringBuilder sb, IReadOnlyList<string?> cells)
    {
        for (var i = 0; i < cells.Count; i++)
        {
            if (i > 0) sb.Append(',');
            var raw = cells[i] ?? string.Empty;
            if (raw.IndexOfAny([',', '"', '\r', '\n']) >= 0)
            {
                sb.Append('"').Append(raw.Replace("\"", "\"\"")).Append('"');
            }
            else
            {
                sb.Append(raw);
            }
        }
        sb.Append("\r\n");
    }

    [GeneratedRegex(@"[^A-Z0-9]+")]
    private static partial Regex NonCodeCharsRegex();

    [GeneratedRegex(@"_+")]
    private static partial Regex MultiUnderscoreRegex();

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex NonSlugCharsRegex();

    [GeneratedRegex(@"^[A-Z0-9][A-Z0-9_-]{0,49}$")]
    private static partial Regex ValidCodeRegex();
}
