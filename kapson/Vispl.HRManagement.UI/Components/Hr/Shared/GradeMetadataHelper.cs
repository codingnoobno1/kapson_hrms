using System.Globalization;
using System.Text.Json;
using Vispl.HRManagement.Contracts.Admin;

namespace Vispl.HRManagement.UI.Components.Hr.Shared;

/// <summary>
/// Structured metadata, state-allocation rules, and validation for the locked Figma Grade master
/// (<c>scopedocs/web-portal/references/M01-grade-master.jpg</c> and <c>M02-grade-add-modal.jpg</c>).
/// Keeps every Grade backed by <see cref="MasterCategories.Grade"/> so Designations, Employees,
/// Grade Salary structures, and Payroll stay 100% compatible without a schema migration.
/// </summary>
public static class GradeMetadataHelper
{
    public static IReadOnlyList<string> HolidayBenefitOptions { get; } =
    [
        "No Benefit",
        "Full Day Benefit",
        "1.5 Day Benefit",
        "2 Day Benefit",
        "2.5 Day Benefit"
    ];

    public sealed class GradeFormModel
    {
        public long Id { get; set; }
        public string ExistingCode { get; set; } = string.Empty;
        public string GradeName { get; set; } = string.Empty;
        public string GradeShortName { get; set; } = string.Empty;
        public string MinBasicSalary { get; set; } = "0";
        public string MaxBasicSalary { get; set; } = "0";
        public string FixedBasicSalary { get; set; } = "0";
        public string HolidayBenefit { get; set; } = string.Empty;
        public string LeaveAllowedPerMonth { get; set; } = "0";
        public string CancelBenefitLeaves { get; set; } = "0";
        public bool IsActive { get; set; } = true;
        public int SortOrder { get; set; }
        public bool AllStates { get; set; }
        public List<string> StateCodes { get; set; } = [];
    }

    public static Dictionary<string, string> ParseRaw(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json)
                   ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public static string ShortNameOf(MasterOptionDto option)
    {
        var map = ParseRaw(option.MetadataJson);
        return map.TryGetValue("shortName", out var shortName) && !string.IsNullOrWhiteSpace(shortName)
            ? shortName.Trim()
            : option.Code;
    }

    public static string MinBasicOf(MasterOptionDto option) =>
        FormatNumber(ReadMeta(option, "minBasic", "0"));

    public static string MaxBasicOf(MasterOptionDto option) =>
        FormatNumber(ReadMeta(option, "maxBasic", "0"));

    public static string FixedBasicOf(MasterOptionDto option) =>
        FormatNumber(ReadMeta(option, "fixedBasic", "0"));

    public static string HolidayBenefitOf(MasterOptionDto option)
    {
        var value = ReadMeta(option, "holidayBenefit", "No Benefit");
        return string.IsNullOrWhiteSpace(value) ? "No Benefit" : value;
    }

    public static string LeaveAllowedOf(MasterOptionDto option) =>
        FormatNumber(ReadMeta(option, "leaveAllowedMonth", "0"));

    public static string CancelBenefitLeavesOf(MasterOptionDto option) =>
        FormatNumber(ReadMeta(option, "cancelBenefitLeaves", "0"));

    public static bool IsAllocatedToAllStates(MasterOptionDto option)
    {
        var map = ParseRaw(option.MetadataJson);
        if (map.TryGetValue("allStates", out var flag) &&
            bool.TryParse(flag, out var parsed))
        {
            return parsed;
        }

        // Legacy seeded grades without explicit state scoping apply across all states.
        return !map.TryGetValue("stateCodes", out var codes) || string.IsNullOrWhiteSpace(codes);
    }

    public static IReadOnlyList<string> StateCodesOf(MasterOptionDto option)
    {
        var map = ParseRaw(option.MetadataJson);
        if (!map.TryGetValue("stateCodes", out var raw) || string.IsNullOrWhiteSpace(raw))
        {
            return [];
        }

        return raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(code => code.ToUpperInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static bool MatchesState(MasterOptionDto option, string? stateCode)
    {
        if (string.IsNullOrWhiteSpace(stateCode))
        {
            return true;
        }

        if (IsAllocatedToAllStates(option))
        {
            return true;
        }

        var codes = StateCodesOf(option);
        return codes.Count == 0 || codes.Contains(stateCode.Trim(), StringComparer.OrdinalIgnoreCase);
    }

    public static GradeFormModel FromOption(MasterOptionDto option)
    {
        var map = ParseRaw(option.MetadataJson);
        return new GradeFormModel
        {
            Id = option.Id,
            ExistingCode = option.Code,
            GradeName = option.Name,
            GradeShortName = ShortNameOf(option),
            MinBasicSalary = FormatNumber(ReadFromMap(map, "minBasic", "0")),
            MaxBasicSalary = FormatNumber(ReadFromMap(map, "maxBasic", "0")),
            FixedBasicSalary = FormatNumber(ReadFromMap(map, "fixedBasic", "0")),
            HolidayBenefit = ReadFromMap(map, "holidayBenefit", "No Benefit"),
            LeaveAllowedPerMonth = FormatNumber(ReadFromMap(map, "leaveAllowedMonth", "0")),
            CancelBenefitLeaves = FormatNumber(ReadFromMap(map, "cancelBenefitLeaves", "0")),
            IsActive = option.IsActive,
            SortOrder = option.SortOrder,
            AllStates = IsAllocatedToAllStates(option),
            StateCodes = StateCodesOf(option).ToList()
        };
    }

    public static GradeFormModel CreateNew(int nextSortOrder, string? selectedStateCode)
    {
        var hasState = !string.IsNullOrWhiteSpace(selectedStateCode);
        return new GradeFormModel
        {
            Id = 0,
            GradeName = string.Empty,
            GradeShortName = string.Empty,
            MinBasicSalary = "0",
            MaxBasicSalary = "0",
            FixedBasicSalary = "0",
            HolidayBenefit = string.Empty,
            LeaveAllowedPerMonth = "0",
            CancelBenefitLeaves = "0",
            IsActive = true,
            SortOrder = nextSortOrder,
            AllStates = !hasState,
            StateCodes = hasState ? [selectedStateCode!.Trim().ToUpperInvariant()] : []
        };
    }

    public static string SerializeMetadata(GradeFormModel model, string? existingJson = null)
    {
        var map = ParseRaw(existingJson);
        map["shortName"] = model.GradeShortName.Trim();
        map["minBasic"] = NormalizeNumberString(model.MinBasicSalary);
        map["maxBasic"] = NormalizeNumberString(model.MaxBasicSalary);
        map["fixedBasic"] = NormalizeNumberString(model.FixedBasicSalary);
        map["holidayBenefit"] = model.HolidayBenefit.Trim();
        map["leaveAllowedMonth"] = NormalizeNumberString(model.LeaveAllowedPerMonth);
        map["cancelBenefitLeaves"] = NormalizeNumberString(model.CancelBenefitLeaves);
        map["allStates"] = model.AllStates ? "true" : "false";

        var distinctStates = model.StateCodes
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim().ToUpperInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (distinctStates.Count > 0)
        {
            map["stateCodes"] = string.Join(",", distinctStates);
        }
        else
        {
            map.Remove("stateCodes");
        }

        return JsonSerializer.Serialize(map);
    }

    public static string AllocateMetadataToAllStates(string? existingJson, IEnumerable<string> allStateCodes)
    {
        var map = ParseRaw(existingJson);
        map["allStates"] = "true";

        var codes = allStateCodes
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim().ToUpperInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (codes.Count > 0)
        {
            map["stateCodes"] = string.Join(",", codes);
        }
        else
        {
            map.Remove("stateCodes");
        }

        return JsonSerializer.Serialize(map);
    }

    /// <summary>
    /// Derives the storage-safe <see cref="MasterOptionDto.Code"/> from <c>Grade Short Name</c>
    /// (e.g. <c>"GR 1"</c> -&gt; <c>"GR_1"</c>) while keeping <c>ExistingCode</c> immutable on edit.
    /// </summary>
    public static string ResolveMasterCode(GradeFormModel model)
    {
        if (model.Id != 0 && !string.IsNullOrWhiteSpace(model.ExistingCode))
        {
            return MasterFormHelper.NormalizeCode(model.ExistingCode);
        }

        var fromShort = MasterFormHelper.GenerateCode(model.GradeShortName, maxLength: 50);
        return string.IsNullOrWhiteSpace(fromShort)
            ? MasterFormHelper.GenerateCode(model.GradeName, maxLength: 50)
            : fromShort;
    }

    public static Dictionary<string, string> ValidateForm(
        GradeFormModel model,
        IEnumerable<MasterOptionDto> existingGrades)
    {
        var errors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var name = (model.GradeName ?? string.Empty).Trim();
        var shortName = (model.GradeShortName ?? string.Empty).Trim();
        var resolvedCode = ResolveMasterCode(model);

        if (string.IsNullOrWhiteSpace(name))
        {
            errors["gradeName"] = "Grade Name is required.";
        }
        else if (existingGrades.Any(g =>
                     g.Id != model.Id &&
                     string.Equals(g.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)))
        {
            errors["gradeName"] = $"Grade '{name}' already exists.";
        }

        if (string.IsNullOrWhiteSpace(shortName))
        {
            errors["gradeShortName"] = "Grade Short Name is required.";
        }
        else if (string.IsNullOrWhiteSpace(resolvedCode) || !MasterFormHelper.IsValidCode(resolvedCode))
        {
            errors["gradeShortName"] = "Grade Short Name must contain letters or numbers.";
        }
        else if (existingGrades.Any(g =>
                     g.Id != model.Id &&
                     (string.Equals(g.Code, resolvedCode, StringComparison.OrdinalIgnoreCase) ||
                      string.Equals(ShortNameOf(g), shortName, StringComparison.OrdinalIgnoreCase))))
        {
            errors["gradeShortName"] = $"Grade Short Name '{shortName}' already exists.";
        }

        var hasMin = TryNonNegative(model.MinBasicSalary, allowEmptyAsZero: true, out var minBasic);
        var hasMax = TryNonNegative(model.MaxBasicSalary, allowEmptyAsZero: true, out var maxBasic);
        var hasFixed = TryNonNegative(model.FixedBasicSalary, allowEmptyAsZero: true, out _);

        if (!hasMin) errors["minBasic"] = "Minimum Basic Salary must be 0 or greater.";
        if (!hasMax) errors["maxBasic"] = "Maximum Basic Salary must be 0 or greater.";
        if (!hasFixed) errors["fixedBasic"] = "Fixed Basic Salary must be 0 or greater.";

        if (hasMin && hasMax && maxBasic > 0m && minBasic > maxBasic)
        {
            errors["maxBasic"] = "Maximum Basic Salary cannot be less than Minimum Basic Salary.";
        }

        if (string.IsNullOrWhiteSpace(model.HolidayBenefit))
        {
            errors["holidayBenefit"] = "Holiday Benefit is required.";
        }

        if (string.IsNullOrWhiteSpace(model.LeaveAllowedPerMonth) ||
            !TryNonNegative(model.LeaveAllowedPerMonth, allowEmptyAsZero: false, out _))
        {
            errors["leaveAllowedMonth"] = "Leave Allowed (Per Month) must be 0 or greater.";
        }

        if (string.IsNullOrWhiteSpace(model.CancelBenefitLeaves) ||
            !TryNonNegative(model.CancelBenefitLeaves, allowEmptyAsZero: false, out _))
        {
            errors["cancelBenefitLeaves"] = "No. Of Leaves To Cancel Benefit Of Allowed Leaves must be 0 or greater.";
        }

        return errors;
    }

    public static string FormatNumber(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "0";
        }

        return decimal.TryParse(raw.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var num)
            ? num.ToString("0.##", CultureInfo.InvariantCulture)
            : raw.Trim();
    }

    private static string NormalizeNumberString(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "0";
        }

        return decimal.TryParse(raw.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var num)
            ? num.ToString("0.##", CultureInfo.InvariantCulture)
            : "0";
    }

    private static bool TryNonNegative(string? text, bool allowEmptyAsZero, out decimal value)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            value = 0m;
            return allowEmptyAsZero;
        }

        return decimal.TryParse(text.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out value) && value >= 0m;
    }

    private static string ReadMeta(MasterOptionDto option, string key, string fallback) =>
        ReadFromMap(ParseRaw(option.MetadataJson), key, fallback);

    private static string ReadFromMap(IReadOnlyDictionary<string, string> map, string key, string fallback) =>
        map.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val) ? val.Trim() : fallback;
}
