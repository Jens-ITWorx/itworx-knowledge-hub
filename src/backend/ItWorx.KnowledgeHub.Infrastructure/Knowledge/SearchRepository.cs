using System.Data;
using System.Globalization;
using System.Text;
using ItWorx.KnowledgeHub.Application.Knowledge;
using ItWorx.KnowledgeHub.Domain.Knowledge;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ItWorx.KnowledgeHub.Infrastructure.Knowledge;

/// <summary>
/// Raw-SQL implementation of <see cref="ISearchRepository"/> — see the port's XML doc
/// for why this deliberately bypasses LINQ for the ranking/snippet/trigram query.
/// </summary>
public sealed class SearchRepository(KnowledgeHubDbContext db) : ISearchRepository
{
    private const int MaxQueryLength = 500;

    public async Task<SearchPage> SearchAsync(
        Guid workspaceId,
        string query,
        string? tag,
        string? documentType,
        string? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        var boundedLimit = Math.Clamp(limit, 1, 100);
        var boundedQuery = (query ?? string.Empty).Trim();
        if (boundedQuery.Length > MaxQueryLength)
        {
            boundedQuery = boundedQuery[..MaxQueryLength];
        }

        short? typeFilter = null;
        if (!string.IsNullOrWhiteSpace(documentType) && Enum.TryParse<DocumentType>(documentType, ignoreCase: true, out var parsedType))
        {
            typeFilter = (short)parsedType;
        }

        TryDecodeCursor(cursor, out var hasCursor, out var cursorRank, out var cursorUpdatedAt, out var cursorId);
        var tagPredicate = tag is null ? string.Empty : "AND p.tags @> ARRAY[@tag]::text[]";

        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        var ownsConnection = connection.State != ConnectionState.Open;
        if (ownsConnection)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            // Keep the established 0.2 typo-tolerance threshold while allowing the
            // title % query predicate to use the existing pg_trgm GIN index. SET LOCAL
            // confines the setting to this read-only transaction and cannot leak into a
            // pooled connection used by another request.
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using var thresholdCommand = connection.CreateCommand();
            thresholdCommand.Transaction = transaction;
            thresholdCommand.CommandText = "SET LOCAL pg_trgm.similarity_threshold = '0.2';";
            await thresholdCommand.ExecuteNonQueryAsync(cancellationToken);

            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText =
                $$"""
                WITH search_query AS (
                    SELECT plainto_tsquery('simple', @query) AS ts_query
                ), exact_candidates AS NOT MATERIALIZED (
                    SELECT
                        p.id, p.updated_at,
                        ts_rank_cd(p.search_vector, q.ts_query)::double precision AS rank
                    FROM pages AS p
                    CROSS JOIN search_query AS q
                    WHERE @query <> ''
                        AND p.workspace_id = @workspaceId
                        AND p.trashed_at IS NULL
                        AND p.search_vector @@ q.ts_query
                        {{tagPredicate}}
                        AND (@typeFilter::smallint IS NULL OR p.document_type = @typeFilter)
                ), candidates AS (
                    SELECT id, updated_at, rank
                    FROM exact_candidates
                    UNION ALL
                    -- Exact full-text results take precedence. When at least one
                    -- exact result exists, evaluating fuzzy candidates across the
                    -- workspace cannot improve the first result page and makes
                    -- common terms needlessly expensive. Typo-only queries still
                    -- reach this indexed trigram branch because exact_candidates is
                    -- empty.
                    SELECT
                        p.id, p.updated_at,
                        similarity(p.title, @query)::double precision AS rank
                    FROM pages AS p
                    CROSS JOIN search_query AS q
                    WHERE @query <> ''
                        AND NOT EXISTS (SELECT 1 FROM exact_candidates)
                        AND p.workspace_id = @workspaceId
                        AND p.trashed_at IS NULL
                        AND p.title % @query
                        {{tagPredicate}}
                        AND (@typeFilter::smallint IS NULL OR p.document_type = @typeFilter)
                    UNION ALL
                    SELECT
                        p.id, p.updated_at,
                        0::double precision AS rank
                    FROM pages AS p
                    WHERE @query = ''
                        AND p.workspace_id = @workspaceId
                        AND p.trashed_at IS NULL
                        {{tagPredicate}}
                        AND (@typeFilter::smallint IS NULL OR p.document_type = @typeFilter)
                ), ranked_candidates AS MATERIALIZED (
                    SELECT id, updated_at, rank
                    FROM candidates
                    WHERE @hasCursor = FALSE
                        OR (rank, updated_at, id) < (@cursorRank, @cursorUpdatedAt, @cursorId)
                    ORDER BY rank DESC, updated_at DESC, id DESC
                    LIMIT @take
                )
                SELECT p.id, p.parent_page_id, p.title, p.slug, p.document_type, p.document_status,
                    p.tags, p.updated_at, ranked.rank,
                    ts_headline('simple', p.markdown, plainto_tsquery('simple', @query),
                        'StartSel=**,StopSel=**,MaxWords=35,MinWords=15,MaxFragments=1') AS snippet
                FROM ranked_candidates AS ranked
                JOIN pages AS p ON p.id = ranked.id
                ORDER BY ranked.rank DESC, ranked.updated_at DESC, ranked.id DESC
                """;

            command.Parameters.Add(new NpgsqlParameter("workspaceId", workspaceId));
            command.Parameters.Add(new NpgsqlParameter("query", boundedQuery));
            if (tag is not null)
            {
                command.Parameters.Add(new NpgsqlParameter("tag", tag));
            }
            command.Parameters.Add(new NpgsqlParameter("typeFilter", (object?)typeFilter ?? DBNull.Value));
            command.Parameters.Add(new NpgsqlParameter("hasCursor", hasCursor));
            command.Parameters.Add(new NpgsqlParameter("cursorRank", hasCursor ? cursorRank : 0d));
            command.Parameters.Add(new NpgsqlParameter("cursorUpdatedAt", hasCursor ? cursorUpdatedAt : DateTimeOffset.MinValue));
            command.Parameters.Add(new NpgsqlParameter("cursorId", hasCursor ? cursorId : Guid.Empty));
            command.Parameters.Add(new NpgsqlParameter("take", boundedLimit + 1));

            var items = new List<SearchHit>();

            {
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    var id = reader.GetGuid(0);
                    var parentPageId = reader.IsDBNull(1) ? (Guid?)null : reader.GetGuid(1);
                    var title = reader.GetString(2);
                    var slug = reader.GetString(3);
                    var documentTypeValue = ((DocumentType)reader.GetInt16(4)).ToString();
                    var documentStatusValue = ((DocumentStatus)reader.GetInt16(5)).ToString();
                    var tags = reader.IsDBNull(6) ? [] : (string[])reader.GetValue(6);
                    var updatedAt = reader.GetFieldValue<DateTimeOffset>(7);
                    var rank = reader.GetDouble(8);
                    var snippet = reader.IsDBNull(9) ? string.Empty : reader.GetString(9);

                    items.Add(new SearchHit(id, parentPageId, title, slug, documentTypeValue, documentStatusValue, tags, updatedAt, snippet, rank));
                }
            }

            var hasMore = items.Count > boundedLimit;
            var page = hasMore ? items[..boundedLimit] : items;
            // The cursor always encodes the last *returned* row, not the extra
            // lookahead row fetched only to detect whether more results exist.
            var nextCursor = hasMore && page.Count > 0
                ? EncodeCursor(page[^1].Rank, page[^1].UpdatedAt, page[^1].Id)
                : null;

            await transaction.CommitAsync(cancellationToken);
            return new SearchPage(page, nextCursor);
        }
        finally
        {
            if (ownsConnection)
            {
                await connection.CloseAsync();
            }
        }
    }

    private static string EncodeCursor(double rank, DateTimeOffset updatedAt, Guid id)
    {
        var raw = string.Join(
            '|',
            rank.ToString("R", CultureInfo.InvariantCulture),
            updatedAt.UtcTicks.ToString(CultureInfo.InvariantCulture),
            id.ToString("D", CultureInfo.InvariantCulture));
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(raw));
    }

    private static void TryDecodeCursor(string? cursor, out bool hasCursor, out double rank, out DateTimeOffset updatedAt, out Guid id)
    {
        hasCursor = false;
        rank = 0;
        updatedAt = DateTimeOffset.MinValue;
        id = Guid.Empty;

        if (string.IsNullOrEmpty(cursor))
        {
            return;
        }

        try
        {
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(cursor));
            var parts = decoded.Split('|');
            if (parts.Length != 3
                || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out rank)
                || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
                || !Guid.TryParse(parts[2], out id))
            {
                rank = 0;
                updatedAt = DateTimeOffset.MinValue;
                id = Guid.Empty;
                return;
            }

            updatedAt = new DateTimeOffset(ticks, TimeSpan.Zero);
            hasCursor = true;
        }
        catch (FormatException)
        {
            hasCursor = false;
        }
    }
}
