using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Vispl.HRManagement.Api.Admin.Controllers;
using Vispl.HRManagement.BM.ITF.Admin;
using Vispl.HRManagement.Contracts.Admin;
using Vispl.HRManagement.Identity.Sso;
using Xunit;

namespace Vispl.HRManagement.Tests;

public sealed class EnterpriseSsoFederationTests
{
    private sealed class StubTokenValidator(ServiceTokenValidationResult result) : IEnterpriseSsoTokenValidator
    {
        public string? CapturedScope { get; private set; }

        public Task<ServiceTokenValidationResult> ValidateServiceTokenAsync(
            string? authorizationHeader,
            string requiredScope,
            CancellationToken cancellationToken = default)
        {
            CapturedScope = requiredScope;
            return Task.FromResult(result);
        }
    }

    private sealed class StubSummaryService(KapmanageHrmsSummaryDto dto) : IKapmanageSummaryService
    {
        public Task<KapmanageHrmsSummaryDto> GetSummaryAsync(string tenantKey, CancellationToken cancellationToken = default) =>
            Task.FromResult(dto with { TenantKey = tenantKey });
    }

    [Fact]
    public void EnterpriseSsoOptions_Defaults_To_Standalone_Mode_For_External_Vispl_Buyers()
    {
        var opts = new EnterpriseSsoOptions();
        Assert.False(opts.Enabled);
        Assert.Equal("Standalone", opts.Mode);
        Assert.True(opts.AllowLocalFallbackLogin);
        Assert.True(opts.RequireHttpsMetadata);
    }

    [Fact]
    public async Task TokenValidator_Rejects_Requests_When_Federation_Is_Disabled()
    {
        var validator = new EnterpriseSsoTokenValidator(
            Options.Create(new EnterpriseSsoOptions { Enabled = false }),
            NullLogger<EnterpriseSsoTokenValidator>.Instance);

        var outcome = await validator.ValidateServiceTokenAsync("Bearer fake-token", "hrms.admin.read");
        Assert.False(outcome.Succeeded);
        Assert.Equal(404, outcome.StatusCode);
    }

    [Fact]
    public async Task KapmanageIntegrationController_Enforces_M2M_Scope_And_Returns_Summary()
    {
        var sample = new KapmanageHrmsSummaryDto("kapson", 24, 5, 16, 6, 3, true, "OK", DateTimeOffset.UtcNow);

        // Unauthorized when validator returns 401
        var unauthController = new KapmanageIntegrationController(
            new StubTokenValidator(new(false, null, 401, "Missing Bearer")),
            new StubSummaryService(sample))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var unauthRes = Assert.IsType<ObjectResult>(await unauthController.GetSummary("kapson"));
        Assert.Equal(401, unauthRes.StatusCode);

        // Forbidden when scope is missing
        var forbidController = new KapmanageIntegrationController(
            new StubTokenValidator(new(false, null, 403, "Missing scope")),
            new StubSummaryService(sample))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var forbidRes = Assert.IsType<ObjectResult>(await forbidController.GetSummary("kapson"));
        Assert.Equal(403, forbidRes.StatusCode);

        // 200 OK with live summary when valid M2M token passes
        var okValidator = new StubTokenValidator(new(true, new ClaimsPrincipal(), 200, null));
        var okController = new KapmanageIntegrationController(okValidator, new StubSummaryService(sample))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var okRes = Assert.IsType<OkObjectResult>(await okController.GetSummary("kapson"));
        var payload = Assert.IsType<KapmanageHrmsSummaryDto>(okRes.Value);
        Assert.Equal("hrms.admin.read", okValidator.CapturedScope);
        Assert.Equal(24, payload.ActiveEmployees);
        Assert.Equal(5, payload.PublishedOpenings);
        Assert.True(payload.IsLive);
    }

    [Fact]
    public async Task SsoProvisioner_Rejects_ZoneA_Customer_And_NonHr_Portals_Before_Touching_Database()
    {
        var provisioner = new EnterpriseSsoProvisioner(
            dbContext: null!,
            userManager: null!,
            roleManager: null!,
            principalFactory: null!,
            tenantService: null!,
            accessRoleService: null!,
            ssoOptions: Options.Create(new EnterpriseSsoOptions { Enabled = true }),
            logger: NullLogger<EnterpriseSsoProvisioner>.Instance);

        var customerPrincipal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("auth_zone", "customer"),
            new Claim("account_portal", "Hr"),
            new Claim("preferred_username", "shopper@kapson.com")
        ], "test"));

        var custOutcome = await provisioner.ProvisionAndCreatePrincipalAsync(customerPrincipal);
        Assert.False(custOutcome.Succeeded);
        Assert.Equal("sso_denied", custOutcome.ErrorCode);

        var posPrincipal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("auth_zone", "enterprise"),
            new Claim("account_portal", "Pos"),
            new Claim("preferred_username", "KPS-POS-0301")
        ], "test"));

        var posOutcome = await provisioner.ProvisionAndCreatePrincipalAsync(posPrincipal);
        Assert.False(posOutcome.Succeeded);
        Assert.Equal("sso_denied", posOutcome.ErrorCode);
    }
}
