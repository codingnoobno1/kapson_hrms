using System.Reflection;
using Vispl.HRManagement.BM.ITF.Admin;
using Vispl.HRManagement.Contracts.Admin;
using Vispl.HRManagement.DL.ITF.Admin;
using Vispl.HRManagement.VO.Admin;

namespace Vispl.HRManagement.PortalHost;

public sealed class NotConnectedException() : InvalidOperationException("This screen is not connected to the new database yet.");

/// <summary>Stands in for storage that has no version for the approved schema yet, so nothing touches other tables.</summary>
public class NotConnectedProxy : DispatchProxy
{
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => throw new NotConnectedException();
}

public static class NotConnectedExtensions
{
    /// <summary>Call last: fills in only the interfaces that nothing else has registered.</summary>
    public static IServiceCollection AddNotConnected(this IServiceCollection services)
    {
        var registered = services.Select(service => service.ServiceType).ToHashSet();
        var missing = new[] { typeof(ITenantRepository).Assembly, typeof(ITenantService).Assembly, typeof(TenantDto).Assembly }
            .SelectMany(assembly => assembly.GetExportedTypes())
            .Where(type => type.IsInterface && !type.IsGenericType && !registered.Contains(type));
        foreach (var type in missing)
        {
            services.AddSingleton(type, _ => DispatchProxy.Create(type, typeof(NotConnectedProxy)));
        }
        return services;
    }
}

/// <summary>This site runs on its own, so there is no enterprise identity system to notify about joiners and leavers.</summary>
public sealed class NoLifecycleEvents : IEnterpriseLifecyclePublisher
{
    public Task PublishAsync(EnterpriseLifecycleEventDto lifecycleEvent, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

/// <summary>The script describes one company and has no tenant table, so that company comes from settings.</summary>
public sealed class SingleCompany(IConfiguration configuration) : ITenantRepository
{
    private readonly TenantRecord _company = new()
    {
        Id = 1,
        TenantKey = configuration["Company:Key"]!,
        DisplayName = configuration["Company:Name"]!,
        TimeZoneId = configuration["Company:TimeZoneId"]!,
        IsActive = true
    };

    public Task<IReadOnlyList<TenantRecord>> GetAllAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<TenantRecord>>([_company]);

    public Task<TenantRecord?> GetByKeyAsync(string tenantKey, CancellationToken cancellationToken = default) =>
        Task.FromResult(string.Equals(tenantKey, _company.TenantKey, StringComparison.OrdinalIgnoreCase) ? _company : null);

    public Task<long> UpsertAsync(TenantRecord tenant, CancellationToken cancellationToken = default) => throw new NotConnectedException();
}

/// <summary>The script has no table for themes: everyone gets the default, and saving one is refused.</summary>
public sealed class DefaultThemeOnly : IUserThemePreferenceRepository
{
    public Task<UserThemePreferenceRecord?> GetAsync(string tenantKey, string userId, CancellationToken cancellationToken = default) =>
        Task.FromResult<UserThemePreferenceRecord?>(null);

    public Task<UserThemePreferenceRecord> SaveAsync(
        string tenantKey, string userId, string themeKey, string? customPrimaryHex, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("The database has no place to store themes.");
}
