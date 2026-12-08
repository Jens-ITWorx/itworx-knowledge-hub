using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ItWorx.KnowledgeHub.Application.Automation;
using ItWorx.KnowledgeHub.Contracts.Errors;
using ItWorx.KnowledgeHub.Domain.Automation;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ItWorx.KnowledgeHub.Api.Security;

/// <summary>
/// Honors an optional <c>Idempotency-Key</c> header on retryable create/append
/// endpoints (docs/09-api-contract.md). A retried request with the same key from the
/// same caller replays the original response verbatim instead of re-executing the
/// mutation a second time. A reused key with genuinely different request content is a
/// real conflict, not a safe retry, and is rejected.
///
/// Deliberately does *not* take <see cref="IIdempotencyStore"/> as a constructor
/// parameter: <c>.AddEndpointFilter&lt;T&gt;()</c> constructs a DI-injected filter
/// once, from the *application* root service provider, at route-table-build time —
/// not per request. A scoped service (this store wraps the per-request
/// <c>DbContext</c>) captured that way becomes a captive dependency, silently reused
/// and corrupted across unrelated requests (found via real integration tests failing
/// unpredictably once multiple tests ran in the same process, not by inspection).
/// Resolving it from <c>HttpContext.RequestServices</c> inside <see cref="InvokeAsync"/>
/// instead gets the correct, per-request-scoped instance every time.
/// </summary>
public sealed class IdempotencyEndpointFilter(TimeProvider timeProvider) : IEndpointFilter
{
    private static readonly TimeSpan Retention = TimeSpan.FromHours(24);

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var httpContext = context.HttpContext;
        if (!httpContext.Request.Headers.TryGetValue("Idempotency-Key", out var keyValues) || keyValues.Count == 0)
        {
            return await next(context);
        }

        var key = keyValues.ToString();
        if (string.IsNullOrWhiteSpace(key) || key.Length > 200)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, detail: "Ongeldige Idempotency-Key.");
        }

        var callerId = ResolveCallerId(httpContext.User);
        if (callerId is null)
        {
            return await next(context);
        }

        var store = httpContext.RequestServices.GetRequiredService<IIdempotencyStore>();

        // Minimal API argument binding ([FromBody]) already fully consumed the request
        // body by the time any endpoint filter runs — the body stream's position is at
        // the end. Program.cs's early EnableBuffering() (before routing) is what makes
        // this stream seekable at all; rewinding to the start here, *before* this
        // filter's own read, is what actually recovers the original content (a real
        // bug found via IdempotencyTests: every reused key was hashing an empty body,
        // so a conflicting retry was silently treated as an identical replay instead
        // of being rejected).
        var fingerprint = await FingerprintAsync(httpContext.Request, httpContext.RequestAborted);

        var existing = await store.FindAsync(callerId.Value, key, httpContext.RequestAborted);
        if (existing is not null)
        {
            if (existing.RequestFingerprint != fingerprint)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    type: ProblemTypes.IdempotencyKeyConflict,
                    title: "Idempotency-Key hergebruikt met een andere aanvraag.",
                    detail: "Deze Idempotency-Key is eerder gebruikt voor een andere aanvraag-inhoud.");
            }

            return TypedResults.Json(
                JsonSerializer.Deserialize<object>(existing.ResponseBodyJson), statusCode: existing.ResponseStatusCode);
        }

        var result = await next(context);

        // An endpoint that returns a union type (`Results<Ok<T>, ProblemHttpResult>`,
        // used by every V2-R1 staging endpoint and — found by this fix — the
        // pre-existing CreatePageAsync/UpdatePageAsync) hands this filter the *union
        // wrapper* instance, which itself does NOT implement IStatusCodeHttpResult —
        // confirmed empirically, not assumed, via a real integration test retrying a
        // staged-commit request: the wrapper's status/value surface only exists on the
        // concrete result it wraps, reachable through INestedHttpResult.Result. Without
        // unwrapping first, this filter silently never cached a response for any
        // union-typed endpoint, so a retried mutation could re-execute for real instead
        // of replaying the original response — no exception, no test failure anywhere
        // else, just quietly-absent idempotency.
        var concreteResult = result is INestedHttpResult nested ? nested.Result : result;

        if (concreteResult is IStatusCodeHttpResult { StatusCode: >= 200 and < 300 } statusResult
            && TryExtractBody(concreteResult, out var bodyJson))
        {
            var record = IdempotencyRecord.Create(
                callerId.Value, key, fingerprint, statusResult.StatusCode ?? StatusCodes.Status200OK, bodyJson,
                timeProvider.GetUtcNow(), Retention);
            await store.SaveAsync(record, httpContext.RequestAborted);
        }

        return result;
    }

    private static Guid? ResolveCallerId(ClaimsPrincipal principal)
    {
        var raw = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    /// <summary>Reflects for a public <c>Value</c> property on an already-unwrapped
    /// concrete result (e.g. <c>Ok&lt;T&gt;</c> — the caller unwraps any
    /// <see cref="INestedHttpResult"/> union first; see its own comment for why that
    /// matters).</summary>
    private static bool TryExtractBody(object? concrete, out string bodyJson)
    {
        bodyJson = string.Empty;
        var valueProperty = concrete?.GetType().GetProperty("Value");
        var value = valueProperty?.GetValue(concrete);
        if (value is null)
        {
            return false;
        }

        bodyJson = JsonSerializer.Serialize(value);
        return true;
    }

    private static async Task<string> FingerprintAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Append(string value) => hash.AppendData(Encoding.UTF8.GetBytes(value));
        Append(request.Method + " " + request.Path + "\n");

        // Multipart boundaries vary between retries. Hash the bound file metadata and
        // bytes instead, in chunks, so a 100 MB source never becomes several 100 MB
        // strings and an otherwise identical retry has the same fingerprint.
        if (request.HasFormContentType)
        {
            var form = await request.ReadFormAsync(cancellationToken);
            foreach (var field in form.OrderBy(entry => entry.Key, StringComparer.Ordinal))
            {
                Append("field\n" + field.Key + "\n" + field.Value + "\n");
            }
            foreach (var file in form.Files.OrderBy(file => file.Name, StringComparer.Ordinal).ThenBy(file => file.FileName, StringComparer.Ordinal))
            {
                Append("file\n" + file.Name + "\n" + file.FileName + "\n" + file.ContentType + "\n" + file.Length + "\n");
                await using var fileStream = file.OpenReadStream();
                var buffer = new byte[64 * 1024];
                int count;
                while ((count = await fileStream.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    hash.AppendData(buffer, 0, count);
                }
            }
        }
        else
        {
            request.EnableBuffering();
            request.Body.Position = 0;
            var buffer = new byte[64 * 1024];
            int count;
            while ((count = await request.Body.ReadAsync(buffer, cancellationToken)) > 0)
            {
                hash.AppendData(buffer, 0, count);
            }
            request.Body.Position = 0;
        }

        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }
}
