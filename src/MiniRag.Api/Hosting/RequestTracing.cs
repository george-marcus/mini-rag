using System.Diagnostics;

namespace MiniRag.Api.Hosting;

public static class RequestTracing
{
    public const string CorrelationIdHeader = "X-Correlation-ID";

    public static IApplicationBuilder UseRequestTracing(this WebApplication app, params string[] ignorePathPrefixes)
    {
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("MiniRag.Api.Request");

        return app.Use(async (context, next) =>
        {
            var correlationId = ResolveCorrelationId(context);
            context.Items[CorrelationIdHeader] = correlationId;
            context.Response.OnStarting(() =>
            {
                context.Response.Headers[CorrelationIdHeader] = correlationId;
                return Task.CompletedTask;
            });

            var activity = Activity.Current;
            using var scope = logger.BeginScope(new Dictionary<string, object?>
            {
                ["CorrelationId"] = correlationId,
                ["TraceId"] = activity?.TraceId.ToString(),
                ["SpanId"] = activity?.SpanId.ToString(),
            });

            var path = context.Request.Path;
            if (IsIgnored(path, ignorePathPrefixes))
            {
                await next();
                return;
            }

            var startedAt = Stopwatch.GetTimestamp();
            logger.LogInformation("HTTP {Method} {Path} started", context.Request.Method, path);
            try
            {
                await next();
            }
            finally
            {
                var elapsedMs = Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;
                logger.LogInformation("HTTP {Method} {Path} responded {StatusCode} in {ElapsedMs:0.0}ms",
                    context.Request.Method, path, context.Response.StatusCode, elapsedMs);
            }
        });
    }

    private static string ResolveCorrelationId(HttpContext context)
    {
        if (context.Request.Headers.TryGetValue(CorrelationIdHeader, out var header) &&
            !string.IsNullOrWhiteSpace(header))
        {
            return header.ToString();
        }

        return Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;
    }

    private static bool IsIgnored(PathString path, string[] ignorePathPrefixes)
    {
        foreach (var prefix in ignorePathPrefixes)
        {
            if (path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}
