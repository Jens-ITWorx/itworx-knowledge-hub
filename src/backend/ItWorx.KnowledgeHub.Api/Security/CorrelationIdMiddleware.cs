namespace ItWorx.KnowledgeHub.Api.Security;

/// <summary>Accepts/generates <c>X-Correlation-ID</c> per docs/09-api-contract.md and
/// makes it available to downstream code (audit events, problem details) via
/// <see cref="HttpContext.Items"/>, and to every structured log line written while
/// handling this request via an <see cref="ILogger"/> scope
/// (docs/19-observability.md "Logging": "correlation/request ID" is a core log
/// property).</summary>
public sealed class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
{
    public const string HeaderName = "X-Correlation-ID";
    public const string ItemKey = "CorrelationId";

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = context.Request.Headers.TryGetValue(HeaderName, out var provided)
            && !string.IsNullOrWhiteSpace(provided)
                ? provided.ToString()
                : Guid.NewGuid().ToString();

        context.Items[ItemKey] = correlationId;
        context.Response.Headers[HeaderName] = correlationId;

        using var scope = logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = correlationId });
        await next(context);
    }
}
