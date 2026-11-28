using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Vispl.HRManagement.Api.Shared;

public static class MobileApiApplicationBuilderExtensions
{
    public const string CorrelationHeaderName = "X-Correlation-ID";

    public static IApplicationBuilder UseMobileApiCorrelation(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var path = context.Request.Path;
            var shouldCorrelate =
                path.StartsWithSegments("/api/mobile") ||
                path.StartsWithSegments("/api/internal") ||
                path.StartsWithSegments("/api/public") ||
                path.StartsWithSegments("/identity") ||
                path.StartsWithSegments("/health");

            if (!shouldCorrelate)
            {
                await next();
                return;
            }

            var supplied = context.Request.Headers[CorrelationHeaderName].FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(supplied) && supplied.Length <= 100 &&
                supplied.All(character => char.IsLetterOrDigit(character) || character is '-' or '_' or '.'))
            {
                context.TraceIdentifier = supplied;
            }

            context.Response.Headers[CorrelationHeaderName] = context.TraceIdentifier;
            var logger = context.RequestServices.GetService<ILoggerFactory>()?.CreateLogger("Vispl.HRManagement.Correlation");
            using var _ = logger?.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = context.TraceIdentifier });
            await next();
        });
}
