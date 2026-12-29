using Vispl.HRManagement.BM.ITF.Admin;
using Vispl.HRManagement.Contracts.Admin;
using Vispl.HRManagement.DL.ITF.Admin;
using Vispl.HRManagement.VO.Admin;

namespace Vispl.HRManagement.BM.Admin;

public sealed class MasterDataService(IMasterOptionRepository repository) : IMasterDataService
{
    public async Task<IReadOnlyList<MasterOptionDto>> GetAllAsync(string tenantKey, CancellationToken cancellationToken = default) =>
        (await repository.GetAllAsync(Normalize(tenantKey), cancellationToken)).Select(ToDto).ToList();

    public async Task<IReadOnlyList<MasterOptionDto>> GetActiveAsync(string tenantKey, string category, CancellationToken cancellationToken = default) =>
        (await repository.GetActiveAsync(Normalize(tenantKey), category, cancellationToken)).Select(ToDto).ToList();

    public async Task<long> SaveAsync(MasterOptionDto option, CancellationToken cancellationToken = default)
    {
        if (!MasterCategories.All.Contains(option.Category))
            throw new ArgumentException($"Unknown master category '{option.Category}'.", nameof(option));

        var tenantKey = Normalize(option.TenantKey);
        var parentCode = await ResolveParentAsync(tenantKey, option, cancellationToken);

        // Worked out before anything is written, so a clash stops the whole save.
        var subDepartment = await ResolveSubDepartmentAsync(tenantKey, option, parentCode, cancellationToken);

        var savedId = await repository.UpsertAsync(new MasterOptionRecord
        {
            Id = option.Id, TenantKey = tenantKey, Category = option.Category,
            Code = option.Code.Trim().ToUpperInvariant(), Name = option.Name.Trim(), SortOrder = option.SortOrder,
            ParentCode = parentCode,
            Description = string.IsNullOrWhiteSpace(option.Description) ? null : option.Description.Trim(),
            MetadataJson = string.IsNullOrWhiteSpace(option.MetadataJson) ? null : option.MetadataJson.Trim(),
            IsActive = option.IsActive, UpdatedUtc = DateTimeOffset.UtcNow
        }, cancellationToken);

        if (subDepartment is not null)
        {
            await repository.UpsertAsync(subDepartment, cancellationToken);
        }

        return savedId;
    }

    public async Task DeleteAsync(string tenantKey, long id, CancellationToken cancellationToken = default)
    {
        var tenant = Normalize(tenantKey);
        var all = await repository.GetAllAsync(tenant, cancellationToken);
        if (all.FirstOrDefault(item => item.Id == id) is not { } target)
        {
            return;
        }

        var children = all
            .Where(item => string.Equals(MasterCategories.ParentOf(item.Category), target.Category, StringComparison.OrdinalIgnoreCase)
                && string.Equals(item.ParentCode, target.Code, StringComparison.OrdinalIgnoreCase))
            .ToList();

        // The sub-department shown in the department's own row goes with it; any other child blocks.
        var removing = new List<MasterOptionRecord> { target };
        if (string.Equals(target.Category, MasterCategories.Department, StringComparison.OrdinalIgnoreCase)
            && DepartmentHierarchy.ReadSubDepartment(target.MetadataJson) is { } sub)
        {
            removing.AddRange(children.Where(item =>
                DepartmentHierarchy.IsLinkedChild(item.ParentCode, item.Code, item.Name, target.Code, sub)));
        }

        var usage = new List<(string Kind, int Count)>();
        foreach (var item in removing)
        {
            usage.AddRange(await repository.GetUsageAsync(item, cancellationToken));
        }

        var otherChildren = children.Count(item => !removing.Contains(item));
        if (otherChildren > 0)
        {
            usage.Add((string.Equals(target.Category, MasterCategories.Department, StringComparison.OrdinalIgnoreCase)
                ? "sub-department" : "linked value", otherChildren));
        }

        if (usage.Count > 0)
        {
            throw new MasterInUseException(string.Join(", ", usage
                .GroupBy(item => item.Kind)
                .Select(group => (Kind: group.Key, Count: group.Sum(item => item.Count)))
                .Select(item => $"{item.Count} {item.Kind}{(item.Count == 1 ? "" : "s")}")));
        }

        await repository.DeleteAsync(tenant, removing.Select(item => item.Id).ToList(), cancellationToken);
    }

    /// <summary>
    /// The Department popup names a sub-department as plain text, but New Employee and every other
    /// picker only offer Department values filed under a parent (BUG-1444/1504). This returns the
    /// child value to write alongside the department, or null when there is nothing to change.
    /// A different sub-department adds another child; the earlier one stays, since employees may use it.
    /// </summary>
    private async Task<MasterOptionRecord?> ResolveSubDepartmentAsync(
        string tenantKey, MasterOptionDto option, string? parentCode, CancellationToken cancellationToken)
    {
        if (!string.Equals(option.Category, MasterCategories.Department, StringComparison.OrdinalIgnoreCase)
            || parentCode is not null
            || !option.IsActive
            || DepartmentHierarchy.ReadSubDepartment(option.MetadataJson) is not { } sub)
        {
            return null;
        }

        var departmentCode = option.Code.Trim().ToUpperInvariant();
        var departments = (await repository.GetAllAsync(tenantKey, cancellationToken))
            .Where(item => string.Equals(item.Category, MasterCategories.Department, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var childCode = DepartmentHierarchy.ChildCode(departmentCode, sub.ShortName);
        var child = departments
            .Where(item => DepartmentHierarchy.IsLinkedChild(item.ParentCode, item.Code, item.Name, departmentCode, sub))
            .OrderByDescending(item => string.Equals(item.Code, childCode, StringComparison.OrdinalIgnoreCase))
            .FirstOrDefault();

        if (child is not null)
        {
            // Re-saving a department (or its order) must not undo a rename or removal made on the
            // sub-department itself; only a sub-department HR has just retyped is written through.
            var previous = departments.FirstOrDefault(item => item.Id == option.Id && option.Id != 0);
            if (previous is not null && DepartmentHierarchy.ReadSubDepartment(previous.MetadataJson) == sub)
            {
                return null;
            }

            if (child.IsActive && string.Equals(child.Name, sub.Name, StringComparison.Ordinal))
            {
                return null;
            }
        }
        else if (departments.Any(item => string.Equals(item.Code, childCode, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException($"Sub Department Short Name '{sub.ShortName}' clashes with the existing department code '{childCode}'.", nameof(option));
        }

        if (childCode.Length > DepartmentHierarchy.MaxCodeLength)
            throw new ArgumentException("Sub Department Short Name is too long.", nameof(option));

        if (sub.Name.Length > 160)
            throw new ArgumentException("Sub Department Name must be 160 characters or fewer.", nameof(option));

        return new MasterOptionRecord
        {
            Id = child?.Id ?? 0, TenantKey = tenantKey, Category = MasterCategories.Department,
            Code = child?.Code ?? childCode, Name = sub.Name,
            SortOrder = child?.SortOrder ?? Math.Max(option.SortOrder, departments.Select(item => item.SortOrder).DefaultIfEmpty(0).Max()) + 1,
            ParentCode = departmentCode, Description = child?.Description, MetadataJson = child?.MetadataJson,
            IsActive = true, UpdatedUtc = DateTimeOffset.UtcNow
        };
    }

    /// <summary>
    /// A parent code must name a real value of the parent category (a skill's Skill Category). A
    /// category without a parent never stores one, whatever the caller sent.
    /// </summary>
    private async Task<string?> ResolveParentAsync(string tenantKey, MasterOptionDto option, CancellationToken cancellationToken)
    {
        var parentCategory = MasterCategories.ParentOf(option.Category);
        if (parentCategory is null || string.IsNullOrWhiteSpace(option.ParentCode))
            return null;

        var code = option.Code.Trim().ToUpperInvariant();
        var parentCode = option.ParentCode.Trim().ToUpperInvariant();
        var all = await repository.GetAllAsync(tenantKey, cancellationToken);

        var parent = all.FirstOrDefault(item =>
            string.Equals(item.Category, parentCategory, StringComparison.OrdinalIgnoreCase)
            && string.Equals(item.Code, parentCode, StringComparison.OrdinalIgnoreCase));

        if (parent is null)
            throw new ArgumentException($"'{parentCode}' is not a {MasterCategories.DisplayName(parentCategory)}.", nameof(option));

        // Guard Department -> Sub-Department hierarchy so it stays strictly 2 levels (BUG-1444).
        if (string.Equals(option.Category, MasterCategories.Department, StringComparison.OrdinalIgnoreCase))
        {
            if (string.Equals(code, parentCode, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("A department cannot be its own parent department.", nameof(option));

            if (!string.IsNullOrWhiteSpace(parent.ParentCode))
                throw new ArgumentException($"'{parent.Name}' is already a sub-department and cannot be selected as a parent department.", nameof(option));

            var hasChildren = all.Any(item =>
                string.Equals(item.Category, MasterCategories.Department, StringComparison.OrdinalIgnoreCase)
                && string.Equals(item.ParentCode, code, StringComparison.OrdinalIgnoreCase));

            if (hasChildren)
                throw new ArgumentException($"'{option.Name.Trim()}' already has sub-departments and must remain a top-level department.", nameof(option));
        }

        return parentCode;
    }

    private static MasterOptionDto ToDto(MasterOptionRecord item) => new()
    {
        Id = item.Id, TenantKey = item.TenantKey, Category = item.Category, Code = item.Code,
        Name = item.Name, SortOrder = item.SortOrder, ParentCode = item.ParentCode, Description = item.Description,
        MetadataJson = item.MetadataJson,
        IsActive = item.IsActive, UpdatedUtc = item.UpdatedUtc
    };
    private static string Normalize(string value) { ArgumentException.ThrowIfNullOrWhiteSpace(value); return value.Trim().ToLowerInvariant(); }
}
