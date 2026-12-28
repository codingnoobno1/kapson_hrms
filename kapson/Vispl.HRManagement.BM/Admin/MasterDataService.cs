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

        return await repository.UpsertAsync(new MasterOptionRecord
        {
            Id = option.Id, TenantKey = tenantKey, Category = option.Category,
            Code = option.Code.Trim().ToUpperInvariant(), Name = option.Name.Trim(), SortOrder = option.SortOrder,
            ParentCode = parentCode,
            Description = string.IsNullOrWhiteSpace(option.Description) ? null : option.Description.Trim(),
            MetadataJson = string.IsNullOrWhiteSpace(option.MetadataJson) ? null : option.MetadataJson.Trim(),
            IsActive = option.IsActive, UpdatedUtc = DateTimeOffset.UtcNow
        }, cancellationToken);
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
