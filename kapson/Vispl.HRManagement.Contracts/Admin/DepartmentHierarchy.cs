using System.Text.Json;
using System.Text.RegularExpressions;

namespace Vispl.HRManagement.Contracts.Admin;

/// <summary>
/// The Department popup captures one sub-department beside the department itself (kept in
/// <see cref="MasterOptionDto.MetadataJson"/>), while every picker reads sub-departments as
/// separate Department values filed under a parent. This is the one place that relates the two.
/// </summary>
public static partial class DepartmentHierarchy
{
    public const int MaxCodeLength = 80;

    /// <summary>The sub-department typed into the popup, or null when either part is missing.</summary>
    public static (string Name, string ShortName)? ReadSubDepartment(string? metadataJson)
    {
        if (string.IsNullOrWhiteSpace(metadataJson))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(metadataJson);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var name = Read(document.RootElement, "subDeptName");
            var shortName = NonCodeChars().Replace(Read(document.RootElement, "subDeptShort").ToUpperInvariant(), "_").Trim('_');
            return name.Length == 0 || shortName.Length == 0 ? null : (name, shortName);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The code a new sub-department is stored under, e.g. IT + DEV = IT_DEV. Prefixed so two
    /// departments can each have an "OPS", matching the seeded RETAIL_OPS style.
    /// </summary>
    public static string ChildCode(string departmentCode, string shortName)
    {
        var parent = departmentCode.Trim().ToUpperInvariant();
        return shortName.StartsWith(parent + "_", StringComparison.OrdinalIgnoreCase) ? shortName : $"{parent}_{shortName}";
    }

    /// <summary>Whether a Department value is the sub-department described by its parent's popup fields.</summary>
    public static bool IsLinkedChild(
        string? childParentCode, string childCode, string childName,
        string departmentCode, (string Name, string ShortName) sub) =>
        string.Equals(childParentCode, departmentCode, StringComparison.OrdinalIgnoreCase)
        && (string.Equals(childCode, ChildCode(departmentCode, sub.ShortName), StringComparison.OrdinalIgnoreCase)
            || string.Equals(childCode, sub.ShortName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(childName.Trim(), sub.Name, StringComparison.OrdinalIgnoreCase));

    private static string Read(JsonElement root, string key) =>
        root.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()!.Trim()
            : string.Empty;

    [GeneratedRegex("[^A-Z0-9-]+")]
    private static partial Regex NonCodeChars();
}
