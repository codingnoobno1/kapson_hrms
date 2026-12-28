using Microsoft.EntityFrameworkCore;
using Vispl.HRManagement.Contracts.Admin;
using Vispl.HRManagement.DL.ITF.Admin;
using Vispl.HRManagement.DL.Shared;

namespace Vispl.HRManagement.DL.Admin;

public sealed class HrmsMasterSyncRepository(HrManagementDbContext dbContext) : IHrmsMasterSyncRepository
{
    private const string CompanyCategory = "Company";
    private const string LocationCategory = MasterCategories.Location;
    private const string StoreLocationCategory = MasterCategories.StoreLocation;
    private const string CostCentreCategory = "CostCentre";

    public async Task<OrgMasterSyncResultDto> SyncOrgMastersAsync(
        OrgMasterSyncRequest request,
        CancellationToken cancellationToken = default)
    {
        var tenantKey = NormalizeTenant(request.TenantKey);
        var now = DateTimeOffset.UtcNow;

        var companiesUpserted = await UpsertCategoryAsync(tenantKey, CompanyCategory, request.Companies, now, cancellationToken);
        // Keep physical ERP retail stores / warehouses in their own StoreLocation master
        // so they never pollute employee City/Office Location dropdowns (BUG-1454).
        var locationsUpserted = await UpsertCategoryAsync(tenantKey, StoreLocationCategory, request.Locations, now, cancellationToken);
        var costCentresUpserted = await UpsertCategoryAsync(tenantKey, CostCentreCategory, request.CostCentres, now, cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);

        var totalActiveLocations = await dbContext.MasterOptions.AsNoTracking()
            .CountAsync(o => o.TenantKey == tenantKey && o.Category == StoreLocationCategory && o.IsActive, cancellationToken);

        return new OrgMasterSyncResultDto(
            TenantKey: tenantKey,
            CompaniesUpserted: companiesUpserted,
            LocationsUpserted: locationsUpserted,
            CostCentresUpserted: costCentresUpserted,
            TotalActiveLocations: totalActiveLocations,
            SyncedUtc: now);
    }

    public async Task<TenantPolicySyncResultDto> SyncTenantPolicyAsync(
        TenantPolicySyncRequest request,
        CancellationToken cancellationToken = default)
    {
        var tenantKey = NormalizeTenant(request.TenantKey);
        var now = DateTimeOffset.UtcNow;

        var tenant = await dbContext.Tenants
            .SingleOrDefaultAsync(t => t.TenantKey == tenantKey, cancellationToken);

        if (tenant is null)
        {
            tenant = new TenantEntity
            {
                TenantKey = tenantKey,
                DisplayName = string.IsNullOrWhiteSpace(request.DisplayName) ? tenantKey.ToUpperInvariant() : request.DisplayName.Trim(),
                IsActive = request.IsActive,
                HrPortalEnabled = request.HrPortalEnabled,
                TimeZoneId = "India Standard Time",
                CreatedUtc = now,
                UpdatedUtc = now
            };
            dbContext.Tenants.Add(tenant);
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(request.DisplayName))
            {
                tenant.DisplayName = request.DisplayName.Trim();
            }
            tenant.IsActive = request.IsActive;
            tenant.HrPortalEnabled = request.HrPortalEnabled;
            tenant.UpdatedUtc = now;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return new TenantPolicySyncResultDto(
            TenantKey: tenant.TenantKey,
            IsActive: tenant.IsActive,
            HrPortalEnabled: tenant.HrPortalEnabled,
            UpdatedUtc: now);
    }

    public async Task<IReadOnlyList<SyncedLocationOptionDto>> GetActiveLocationsAsync(
        string tenantKey,
        CancellationToken cancellationToken = default)
    {
        var key = NormalizeTenant(tenantKey);
        var stores = await dbContext.MasterOptions.AsNoTracking()
            .Where(o => o.TenantKey == key && o.Category == StoreLocationCategory && o.IsActive)
            .OrderBy(o => o.SortOrder)
            .ThenBy(o => o.Code)
            .Select(o => new SyncedLocationOptionDto(o.Code, o.Name, o.ParentCode, o.Description, o.IsActive))
            .ToListAsync(cancellationToken);

        if (stores.Count > 0)
        {
            return stores;
        }

        return await dbContext.MasterOptions.AsNoTracking()
            .Where(o => o.TenantKey == key && o.Category == LocationCategory && o.IsActive)
            .OrderBy(o => o.SortOrder)
            .ThenBy(o => o.Code)
            .Select(o => new SyncedLocationOptionDto(o.Code, o.Name, o.ParentCode, o.Description, o.IsActive))
            .ToListAsync(cancellationToken);
    }

    private async Task<int> UpsertCategoryAsync(
        string tenantKey,
        string category,
        IReadOnlyList<OrgMasterSyncItemDto>? items,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (items is null || items.Count == 0)
        {
            return 0;
        }

        var existing = await dbContext.MasterOptions
            .Where(o => o.TenantKey == tenantKey && o.Category == category)
            .ToListAsync(cancellationToken);

        var lookup = existing.ToDictionary(o => o.Code, StringComparer.OrdinalIgnoreCase);
        var upserted = 0;

        foreach (var raw in items)
        {
            if (string.IsNullOrWhiteSpace(raw.Code) || string.IsNullOrWhiteSpace(raw.Name))
            {
                continue;
            }

            var code = raw.Code.Trim().ToUpperInvariant();
            if (code.Length > 60) code = code[..60];
            var name = raw.Name.Trim();
            if (name.Length > 140) name = name[..140];
            var parentCode = string.IsNullOrWhiteSpace(raw.ParentCode) ? null : raw.ParentCode.Trim().ToUpperInvariant();
            var desc = string.IsNullOrWhiteSpace(raw.Description) ? null : raw.Description.Trim();
            if (desc is { Length: > 280 }) desc = desc[..280];

            if (lookup.TryGetValue(code, out var entity))
            {
                entity.Name = name;
                entity.ParentCode = parentCode;
                entity.Description = desc;
                entity.IsActive = raw.IsActive;
                entity.SortOrder = raw.SortOrder;
                entity.UpdatedUtc = now;
            }
            else
            {
                var created = new MasterOptionEntity
                {
                    TenantKey = tenantKey,
                    Category = category,
                    Code = code,
                    Name = name,
                    ParentCode = parentCode,
                    Description = desc,
                    IsActive = raw.IsActive,
                    SortOrder = raw.SortOrder,
                    UpdatedUtc = now
                };
                dbContext.MasterOptions.Add(created);
                lookup[code] = created;
            }

            upserted++;
        }

        return upserted;
    }

    private static string NormalizeTenant(string? tenantKey) =>
        string.IsNullOrWhiteSpace(tenantKey) ? "kapson" : tenantKey.Trim().ToLowerInvariant();
}
