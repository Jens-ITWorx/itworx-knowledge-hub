namespace ItWorx.KnowledgeHub.Api.Knowledge;

/// <summary>HTTP ETags are quoted strings; the concurrency token we compare against
/// (PostgreSQL's <c>xmin</c>) is a bare number. This centralizes the quoting/unquoting
/// so every endpoint agrees on the wire format (docs/09-api-contract.md — "strong ETag
/// plus If-Match").</summary>
public static class ETagHelper
{
    public static string ToHeaderValue(string etag) => $"\"{etag}\"";

    public static string? FromHeaderValue(string? headerValue) =>
        string.IsNullOrEmpty(headerValue) ? null : headerValue.Trim().Trim('"');
}
