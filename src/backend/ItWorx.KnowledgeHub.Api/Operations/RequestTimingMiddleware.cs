using System.Diagnostics;

namespace ItWorx.KnowledgeHub.Api.Operations;

/// <summary>
/// Logs one structured line per <c>/api</c> request: method, route template, status and
/// duration (docs/19-observability.md "Request timing"). The route is the endpoint's
/// template (for example <c>/api/v1/pages/{pageId:guid}</c>), never the concrete path or
/// query string, so identifiers, search terms and tokens never reach the log. Requests of
/// one second or longer are logged as a warning. Static files and the SPA are not logged.
/// </summary>
public sealed partial class RequestTimingMiddleware(RequestDelegate next, ILogger<RequestTimingMiddleware> logger)
{
    public const double SlowThresholdMilliseconds = 1000;

    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            await next(context);
            return;
        }

        var started = Stopwatch.GetTimestamp();
        var failed = false;
        try
        {
            await next(context);
        }
        catch
        {
            failed = true;
            throw;
        }
        finally
        {
            var elapsed = Math.Round(Stopwatch.GetElapsedTime(started).TotalMilliseconds, 1);
            var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "(geen route)";
            var status = failed ? StatusCodes.Status500InternalServerError : context.Response.StatusCode;
            if (elapsed >= SlowThresholdMilliseconds)
            {
                LogSlowRequest(logger, context.Request.Method, route, status, elapsed);
            }
            else
            {
                LogRequest(logger, context.Request.Method, route, status, elapsed);
            }
        }
    }

    [LoggerMessage(EventId = 4100, Level = LogLevel.Information, Message = "HTTP {Method} {Route} {StatusCode} in {ElapsedMilliseconds} ms")]
    private static partial void LogRequest(ILogger logger, string method, string route, int statusCode, double elapsedMilliseconds);

    [LoggerMessage(EventId = 4101, Level = LogLevel.Warning, Message = "Trage aanvraag: HTTP {Method} {Route} {StatusCode} in {ElapsedMilliseconds} ms")]
    private static partial void LogSlowRequest(ILogger logger, string method, string route, int statusCode, double elapsedMilliseconds);
}
