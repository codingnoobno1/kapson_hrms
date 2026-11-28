using System.Net;
using System.Security.Claims;
using System.Text;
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

public sealed class EnterprisePhase2MasterSyncTests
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

    private sealed class StubSummaryService : IKapmanageSummaryService
    {
        public Task<KapmanageHrmsSummaryDto> GetSummaryAsync(string tenantKey, CancellationToken cancellationToken = default) =>
            Task.FromResult(new KapmanageHrmsSummaryDto(tenantKey, 10, 3, 8, 2, 1, true, "OK", DateTimeOffset.UtcNow));
    }

    private sealed class StubMasterSyncService : IHrmsMasterSyncService
    {
        public Task<OrgMasterSyncResultDto> SyncOrgMastersAsync(OrgMasterSyncRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(new OrgMasterSyncResultDto(
                request.TenantKey,
                request.Companies.Count,
                request.Locations.Count,
                request.CostCentres.Count,
                request.Locations.Count(l => l.IsActive),
                DateTimeOffset.UtcNow));

        public Task<TenantPolicySyncResultDto> SyncTenantPolicyAsync(TenantPolicySyncRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(new TenantPolicySyncResultDto(request.TenantKey, request.IsActive, request.HrPortalEnabled, DateTimeOffset.UtcNow));

        public Task<IReadOnlyList<SyncedLocationOptionDto>> GetActiveLocationsAsync(string tenantKey, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SyncedLocationOptionDto>>(
            [
                new SyncedLocationOptionDto("STR-CHD-01", "Kapsons Sector 17", "KAPSON-RETAIL", "Chandigarh", true)
            ]);
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        public int CallCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            return handler(request, cancellationToken);
        }
    }

    [Fact]
    public async Task KapmanageIntegrationController_Enforces_Scopes_For_OrgMasterSync_TenantPolicy_And_Locations()
    {
        var req = new OrgMasterSyncRequest(
            "kapson",
            [new OrgMasterSyncItemDto("KAPSON-RETAIL", "Kapsons Retail", null, null, true, 10)],
            [new OrgMasterSyncItemDto("STR-CHD-01", "Kapsons Sector 17", "KAPSON-RETAIL", "Chandigarh", true, 100)],
            [new OrgMasterSyncItemDto("CC-STR-CHD-01", "Sector 17 CC", "STR-CHD-01", null, true, 100)]);

        // 401 when token missing
        var unauth = new KapmanageIntegrationController(
            new StubTokenValidator(new(false, null, 401, "Missing Bearer")),
            new StubSummaryService(),
            new StubMasterSyncService())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var r401 = Assert.IsType<ObjectResult>(await unauth.SyncOrgMasters(req));
        Assert.Equal(401, r401.StatusCode);

        // 403 when scope missing
        var forbid = new KapmanageIntegrationController(
            new StubTokenValidator(new(false, null, 403, "Missing scope")),
            new StubSummaryService(),
            new StubMasterSyncService())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var r403 = Assert.IsType<ObjectResult>(await forbid.SyncTenantPolicy(new TenantPolicySyncRequest("kapson", "Kapsons", true, true)));
        Assert.Equal(403, r403.StatusCode);

        // 200 OK with exact scopes verified
        var validator = new StubTokenValidator(new(true, new ClaimsPrincipal(), 200, null));
        var okController = new KapmanageIntegrationController(validator, new StubSummaryService(), new StubMasterSyncService())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        var syncOk = Assert.IsType<OkObjectResult>(await okController.SyncOrgMasters(req));
        var syncDto = Assert.IsType<OrgMasterSyncResultDto>(syncOk.Value);
        Assert.Equal("hrms.masters.sync", validator.CapturedScope);
        Assert.Equal(1, syncDto.CompaniesUpserted);
        Assert.Equal(1, syncDto.LocationsUpserted);
        Assert.Equal(1, syncDto.CostCentresUpserted);

        var polOk = Assert.IsType<OkObjectResult>(await okController.SyncTenantPolicy(new TenantPolicySyncRequest("kapson", "Kapsons", true, false)));
        var polDto = Assert.IsType<TenantPolicySyncResultDto>(polOk.Value);
        Assert.Equal("hrms.masters.sync", validator.CapturedScope);
        Assert.False(polDto.HrPortalEnabled);

        var locOk = Assert.IsType<OkObjectResult>(await okController.GetSyncedLocations("kapson"));
        var locs = Assert.IsAssignableFrom<IReadOnlyList<SyncedLocationOptionDto>>(locOk.Value);
        Assert.Equal("hrms.admin.read", validator.CapturedScope);
        Assert.Single(locs);
        Assert.Equal("STR-CHD-01", locs[0].Code);
    }

    [Fact]
    public async Task LifecyclePublisher_Is_Strict_NoOp_When_Running_In_Standalone_Vispl_Mode()
    {
        var handler = new StubHttpHandler((_, _) => throw new InvalidOperationException("HTTP must not be called in Standalone mode."));
        using var http = new HttpClient(handler);

        var publisher = new EnterpriseLifecycleHttpPublisher(
            http,
            Options.Create(new EnterpriseSsoOptions { Enabled = false }),
            NullLogger<EnterpriseLifecycleHttpPublisher>.Instance);

        await publisher.PublishAsync(new EnterpriseLifecycleEventDto(
            "hire:kapson:EMP-1099",
            EnterpriseLifecycleEventTypes.EmployeeHired,
            "kapson",
            "EMP-1099",
            "Aarav Sharma",
            "aarav@kapson.com",
            "RETAIL",
            "STR-CHD-01",
            "KAPSON-RETAIL",
            false,
            "Test",
            DateTimeOffset.UtcNow));

        Assert.Equal(0, handler.CallCount);
    }

    [Fact]
    public async Task LifecyclePublisher_Acquires_M2M_Token_And_Posts_To_Kapson_Inbox_When_Federated()
    {
        string? capturedBearer = null;
        string? capturedPayload = null;
        string? capturedTokenBody = null;

        var handler = new StubHttpHandler(async (req, ct) =>
        {
            var path = req.RequestUri!.AbsolutePath;
            if (path == "/connect/token")
            {
                capturedTokenBody = await req.Content!.ReadAsStringAsync(ct);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"access_token":"rs256.mock.jwt","token_type":"Bearer","expires_in":300}""", Encoding.UTF8, "application/json")
                };
            }

            if (path == "/api/internal/v1/identity/lifecycle")
            {
                capturedBearer = req.Headers.Authorization?.ToString();
                capturedPayload = await req.Content!.ReadAsStringAsync(ct);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"idempotencyKey":"hire:kapson:EMP-1099","eventType":"hrms.employee.hired.v1","alreadyProcessed":false,"accountUserName":"KPS-EMP-1099","actionTaken":"PROVISIONED_EMPLOYEE"}""", Encoding.UTF8, "application/json")
                };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var http = new HttpClient(handler);
        var publisher = new EnterpriseLifecycleHttpPublisher(
            http,
            Options.Create(new EnterpriseSsoOptions
            {
                Enabled = true,
                Authority = "https://idp.kapson.com",
                ClientId = "vispl-hrms-web",
                ClientSecret = "secret-xyz"
            }),
            NullLogger<EnterpriseLifecycleHttpPublisher>.Instance);

        await publisher.PublishAsync(new EnterpriseLifecycleEventDto(
            "hire:kapson:EMP-1099",
            EnterpriseLifecycleEventTypes.EmployeeHired,
            "kapson",
            "EMP-1099",
            "Aarav Sharma",
            "aarav@kapson.com",
            "RETAIL",
            "STR-CHD-02",
            "KAPSON-RETAIL",
            false,
            "Onboarding completed",
            DateTimeOffset.UtcNow));

        Assert.Equal(2, handler.CallCount);
        Assert.Contains("grant_type=client_credentials", capturedTokenBody!);
        Assert.Contains("scope=hrms.lifecycle.write", capturedTokenBody!);
        Assert.Equal("Bearer rs256.mock.jwt", capturedBearer);
        Assert.Contains("\"employeeNumber\":\"EMP-1099\"", capturedPayload!);
        Assert.Contains("\"locationCode\":\"STR-CHD-02\"", capturedPayload!);
    }
}
