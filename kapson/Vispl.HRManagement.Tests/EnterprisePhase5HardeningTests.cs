using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Vispl.HRManagement.Api.Admin.Controllers;
using Vispl.HRManagement.BM.ITF.Admin;
using Vispl.HRManagement.Contracts.Admin;
using Vispl.HRManagement.Identity.Admin;
using Vispl.HRManagement.Identity.Sso;
using Vispl.HRManagement.Mobile.Client.Http;
using Vispl.HRManagement.Worker.Shared;
using Xunit;

namespace Vispl.HRManagement.Tests;

public sealed class EnterprisePhase5HardeningTests
{
    private sealed class StubTokenValidator(ServiceTokenValidationResult result) : IEnterpriseSsoTokenValidator
    {
        public Task<ServiceTokenValidationResult> ValidateServiceTokenAsync(
            string? authorizationHeader, string requiredScope, CancellationToken cancellationToken = default) =>
            Task.FromResult(result);
    }

    private sealed class StubSummaryService : IKapmanageSummaryService
    {
        public Task<KapmanageHrmsSummaryDto> GetSummaryAsync(string tenantKey, CancellationToken cancellationToken = default) =>
            Task.FromResult(new KapmanageHrmsSummaryDto(tenantKey, 26, 5, 10, 2, 1, true, "OK", DateTimeOffset.UtcNow));
    }

    private sealed class StubAuditReader : IIdentityAuditReader
    {
        public Task<IReadOnlyList<HrmsIdentityAuditDto>> GetRecentAsync(
            string tenantKey, int take = 50, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<HrmsIdentityAuditDto>>(
            [
                new HrmsIdentityAuditDto(1, tenantKey, "admin", "AccountCreated", "User", "KPS-HR-0601", "{\"portal\":\"Hr\"}", DateTimeOffset.UtcNow)
            ]);
    }

    [Fact]
    public void HrWorkerExtensions_Honors_WorkersEnabled_Configuration_Toggle()
    {
        var enabledCfg = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Workers:Enabled"] = "true" })
            .Build();
        var enabledServices = new ServiceCollection();
        enabledServices.AddHrWorkers(enabledCfg);
        Assert.Equal(3, enabledServices.Count(s => s.ServiceType == typeof(IHostedService)));

        var disabledCfg = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Workers:Enabled"] = "false" })
            .Build();
        var disabledServices = new ServiceCollection();
        disabledServices.AddHrWorkers(disabledCfg);
        Assert.Equal(0, disabledServices.Count(s => s.ServiceType == typeof(IHostedService)));
    }

    [Fact]
    public async Task KapmanageIntegrationController_Audits_Enforces_M2m_Scope_And_Returns_Entries()
    {
        var deniedCtrl = new KapmanageIntegrationController(
            new StubTokenValidator(new ServiceTokenValidationResult(false, null, 401, "missing_bearer_token")),
            new StubSummaryService(),
            auditReader: new StubAuditReader())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var unauth = Assert.IsType<ObjectResult>(await deniedCtrl.GetIdentityAudits("kapson", 25));
        Assert.Equal(401, unauth.StatusCode);

        var okCtrl = new KapmanageIntegrationController(
            new StubTokenValidator(new ServiceTokenValidationResult(true, new ClaimsPrincipal(new ClaimsIdentity("m2m")), 200, null)),
            new StubSummaryService(),
            auditReader: new StubAuditReader())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var ok = Assert.IsType<OkObjectResult>(await okCtrl.GetIdentityAudits("kapson", 25));
        var rows = Assert.IsAssignableFrom<IReadOnlyList<HrmsIdentityAuditDto>>(ok.Value);
        Assert.Single(rows);
        Assert.Equal("AccountCreated", rows[0].Action);
    }

    [Fact]
    public void MobileApiOptions_DefaultBaseAddress_Uses_Permanent_Https_Host_Not_Ephemeral_Tunnel()
    {
        Assert.StartsWith("https://", MobileApiOptions.DefaultBaseAddress, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("trycloudflare.com", MobileApiOptions.DefaultBaseAddress, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ngrok", MobileApiOptions.DefaultBaseAddress, StringComparison.OrdinalIgnoreCase);
    }
}
