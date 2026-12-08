using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Net.Http.Headers;

namespace ItWorx.KnowledgeHub.Api.Operations;

/// <summary>
/// How the built SPA is served (ADR-046). Vite names everything under <c>/assets/</c> after
/// its content hash, so those files never change and may be cached for a year.
/// <c>index.html</c> (and the SPA fallback) must be revalidated on every visit, otherwise a
/// browser could keep an old page that points at assets a new release no longer has.
/// The build writes Brotli and gzip copies next to each asset
/// (<c>src/frontend/scripts/precompress.mjs</c>); <see cref="PrecompressedAssetMiddleware"/>
/// serves them. API responses are never compressed, so no secret can leak through
/// compression side channels (BREACH).
/// </summary>
public static class StaticAssetDelivery
{
    public const string AssetsPrefix = "/assets";
    public const string ImmutableCacheControl = "public, max-age=31536000, immutable";
    public const string RevalidateCacheControl = "no-cache";

    public static StaticFileOptions FileOptions() => new()
    {
        ContentTypeProvider = new PrecompressedContentTypeProvider(),
        OnPrepareResponse = context => context.Context.Response.Headers.CacheControl =
            context.Context.Request.Path.StartsWithSegments(AssetsPrefix, StringComparison.Ordinal)
                ? ImmutableCacheControl
                : RevalidateCacheControl
    };

    /// <summary>For the SPA fallback (<c>index.html</c> on client-side routes).</summary>
    public static StaticFileOptions FallbackOptions() => new()
    {
        OnPrepareResponse = context => context.Context.Response.Headers.CacheControl = RevalidateCacheControl
    };

    /// <summary>The content type of <c>app.js.br</c> is that of <c>app.js</c>.</summary>
    private sealed class PrecompressedContentTypeProvider : IContentTypeProvider
    {
        private readonly FileExtensionContentTypeProvider inner = new();

        public bool TryGetContentType(string subpath, out string contentType)
        {
            foreach (var encoding in PrecompressedAssetMiddleware.Encodings)
            {
                if (subpath.EndsWith(encoding.Extension, StringComparison.OrdinalIgnoreCase))
                {
                    return inner.TryGetContentType(subpath[..^encoding.Extension.Length], out contentType!);
                }
            }

            return inner.TryGetContentType(subpath, out contentType!);
        }
    }
}

/// <summary>
/// Serves <c>/assets/x.js.br</c> or <c>.gz</c> instead of <c>/assets/x.js</c> when the
/// browser accepts that encoding and the build produced the file. Runs before
/// <c>UseStaticFiles</c>; only rewrites the request path, so ETags, ranges and
/// conditional requests stay the static file middleware's job.
/// </summary>
public sealed class PrecompressedAssetMiddleware(RequestDelegate next, IWebHostEnvironment environment)
{
    internal static readonly (string Name, string Extension)[] Encodings = [("br", ".br"), ("gzip", ".gz")];

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path;
        if (!(HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
            || !path.StartsWithSegments(StaticAssetDelivery.AssetsPrefix, StringComparison.Ordinal)
            || !path.HasValue)
        {
            await next(context);
            return;
        }

        if (Encodings.Any(encoding => path.Value!.EndsWith(encoding.Extension, StringComparison.OrdinalIgnoreCase)))
        {
            // The compressed copies are an implementation detail: without a
            // Content-Encoding header they would be served as garbled JavaScript.
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        var hasVariant = false;
        string? chosen = null;
        foreach (var encoding in Encodings)
        {
            if (!environment.WebRootFileProvider.GetFileInfo(path.Value + encoding.Extension).Exists)
            {
                continue;
            }

            hasVariant = true;
            if (chosen is null && Accepts(context.Request, encoding.Name))
            {
                chosen = encoding.Name;
                context.Request.Path = path.Value + encoding.Extension;
                context.Response.Headers.ContentEncoding = encoding.Name;
            }
        }

        if (hasVariant)
        {
            context.Response.Headers.Vary = HeaderNames.AcceptEncoding;
        }

        try
        {
            await next(context);
        }
        finally
        {
            context.Request.Path = path;
        }
    }

    private static bool Accepts(HttpRequest request, string encoding)
    {
        var accepted = request.GetTypedHeaders().AcceptEncoding;
        return accepted.Any(value =>
            string.Equals(value.Value.Value, encoding, StringComparison.OrdinalIgnoreCase) && (value.Quality ?? 1) > 0);
    }
}
