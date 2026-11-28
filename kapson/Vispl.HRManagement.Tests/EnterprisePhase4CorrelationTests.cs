using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Vispl.HRManagement.Api.Shared;
using Xunit;

namespace Vispl.HRManagement.Tests;

public sealed class EnterprisePhase4CorrelationTests
{
    private static RequestDelegate BuildPipeline()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        var provider = services.BuildServiceProvider();

        var app = new ApplicationBuilder(provider);
        app.UseMobileApiCorrelation();
        app.Run(_ => Task.CompletedTask);
        return app.Build();
    }

    [Theory]
    [InlineData("/api/mobile/v1/profile")]
    [InlineData("/api/internal/v1/kapmanage/summary")]
    [InlineData("/api/public/v1/openings")]
    [InlineData("/identity/health")]
    [InlineData("/health/live")]
    public async Task UseMobileApiCorrelation_Propagates_Safe_Header_Across_CrossService_Endpoints(string path)
    {
        var pipeline = BuildPipeline();
        var services = new ServiceCollection().AddLogging().BuildServiceProvider();

        var ctx = new DefaultHttpContext
        {
            RequestServices = services,
            TraceIdentifier = "default-trace"
        };
        ctx.Request.Path = path;
        ctx.Request.Headers[MobileApiApplicationBuilderExtensions.CorrelationHeaderName] = "kps-trace_2026.04";

        await pipeline(ctx);

        Assert.Equal("kps-trace_2026.04", ctx.TraceIdentifier);
        Assert.Equal("kps-trace_2026.04",
            ctx.Response.Headers[MobileApiApplicationBuilderExtensions.CorrelationHeaderName].ToString());
    }

    [Fact]
    public async Task UseMobileApiCorrelation_Rejects_Unsafe_Header_And_Keeps_Safe_TraceIdentifier()
    {
        var pipeline = BuildPipeline();
        var services = new ServiceCollection().AddLogging().BuildServiceProvider();

        var ctx = new DefaultHttpContext
        {
            RequestServices = services,
            TraceIdentifier = "safe-server-trace-01"
        };
        ctx.Request.Path = "/api/internal/v1/kapmanage/accounting/outbox";
        ctx.Request.Headers[MobileApiApplicationBuilderExtensions.CorrelationHeaderName] = "invalid <script> header";

        await pipeline(ctx);

        Assert.Equal("safe-server-trace-01", ctx.TraceIdentifier);
        Assert.Equal("safe-server-trace-01",
            ctx.Response.Headers[MobileApiApplicationBuilderExtensions.CorrelationHeaderName].ToString());
    }
}
