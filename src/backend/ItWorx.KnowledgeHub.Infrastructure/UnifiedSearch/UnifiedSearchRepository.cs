using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ItWorx.KnowledgeHub.Application.UnifiedSearch;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace ItWorx.KnowledgeHub.Infrastructure.UnifiedSearch;

/// <summary>
/// Searches the current workspace across the five user-facing content kinds. The
/// parameterized PostgreSQL query applies workspace, trash and service-visibility
/// predicates before it derives grouped counts, ranked rows or snippets.
/// </summary>
public sealed class UnifiedSearchRepository(KnowledgeHubDbContext db) : IUnifiedSearchRepository
{
    private const int MaxQueryLength = 500;
    private const int MaxPageSize = 100;

    /// <summary>Maximum number of ancestors walked for a knowledge result's path.</summary>
    public const int MaxPathDepth = 25;
    private static readonly TimeSpan CursorLifetime = TimeSpan.FromMinutes(30);

    private const string Sql =
        """
        WITH search_query AS MATERIALIZED (
            SELECT plainto_tsquery('simple', @query) AS ts_query
        ),
        candidates AS MATERIALIZED (
            SELECT
                'knowledge'::text AS kind,
                p.id,
                p.title,
                ''::text AS summary,
                '/knowledge/' || p.id::text || '/' || p.slug AS href,
                p.updated_at,
                CASE
                    WHEN lower(p.title) = lower(@query) THEN 1.0::double precision
                    WHEN p.title ILIKE @prefix ESCAPE E'\\' THEN 0.95::double precision
                    WHEN p.title ILIKE @pattern ESCAPE E'\\' THEN 0.9::double precision
                    WHEN p.title % @query THEN 0.8 + similarity(p.title, @query) * 0.1
                    WHEN p.search_vector @@ q.ts_query THEN 0.6 + LEAST(ts_rank_cd(p.search_vector, q.ts_query), 1.0) * 0.15
                    ELSE 0.5::double precision
                END AS rank
            FROM pages AS p
            CROSS JOIN search_query AS q
            WHERE p.workspace_id = @workspaceId
                AND p.trashed_at IS NULL
                AND (@tagFilter IS NULL OR EXISTS (
                    SELECT 1 FROM unnest(p.tags) AS candidate_tag(value)
                    WHERE lower(candidate_tag.value) = @tagFilter))
                AND NOT EXISTS (SELECT 1 FROM runbook_profiles AS rb WHERE rb.page_id = p.id)
                AND NOT EXISTS (SELECT 1 FROM decision_records AS dr WHERE dr.page_id = p.id)
                AND (@query = '' OR (
                    p.search_vector @@ q.ts_query
                    OR p.title % @query
                    OR p.title ILIKE @pattern ESCAPE E'\\'
                    OR p.markdown ILIKE @pattern ESCAPE E'\\'
                ))

            UNION ALL

            SELECT
                'project'::text,
                pr.id,
                pr.name,
                pr.summary,
                '/projects/' || pr.id::text,
                pr.updated_at,
                CASE
                    WHEN lower(pr.name) = lower(@query) THEN 1.0::double precision
                    WHEN pr.name ILIKE @prefix ESCAPE E'\\' THEN 0.95::double precision
                    WHEN pr.name ILIKE @pattern ESCAPE E'\\' THEN 0.9::double precision
                    WHEN pr.name % @query THEN 0.8 + similarity(pr.name, @query) * 0.1
                    WHEN to_tsvector('simple', concat_ws(' ', pr.name, pr.summary, pr.current_state_markdown,
                        array_to_string(pr.technologies, ' '),
                        CASE pr.status WHEN 0 THEN 'concept' WHEN 1 THEN 'planned' WHEN 2 THEN 'active'
                            WHEN 3 THEN 'blocked' WHEN 4 THEN 'maintenance' WHEN 5 THEN 'paused'
                            WHEN 6 THEN 'completed' WHEN 7 THEN 'archived' ELSE '' END)) @@ q.ts_query
                        THEN 0.6 + LEAST(ts_rank_cd(to_tsvector('simple', concat_ws(' ', pr.name, pr.summary,
                            pr.current_state_markdown, array_to_string(pr.technologies, ' '))), q.ts_query), 1.0) * 0.15
                    ELSE 0.5::double precision
                END
            FROM projects AS pr
            CROSS JOIN search_query AS q
            WHERE pr.workspace_id = @workspaceId
                AND @tagFilter IS NULL
                AND (
                    pr.name ILIKE @pattern ESCAPE E'\\'
                    OR pr.summary ILIKE @pattern ESCAPE E'\\'
                    OR pr.current_state_markdown ILIKE @pattern ESCAPE E'\\'
                    OR array_to_string(pr.technologies, ' ') ILIKE @pattern ESCAPE E'\\'
                    OR (CASE pr.status WHEN 0 THEN 'Concept' WHEN 1 THEN 'Planned' WHEN 2 THEN 'Active'
                        WHEN 3 THEN 'Blocked' WHEN 4 THEN 'Maintenance' WHEN 5 THEN 'Paused'
                        WHEN 6 THEN 'Completed' WHEN 7 THEN 'Archived' ELSE '' END) ILIKE @pattern ESCAPE E'\\'
                    OR to_tsvector('simple', concat_ws(' ', pr.name, pr.summary, pr.current_state_markdown,
                        array_to_string(pr.technologies, ' '))) @@ q.ts_query
                    OR EXISTS (
                        SELECT 1 FROM project_updates AS pu
                        WHERE pu.project_id = pr.id
                            AND (pu.title ILIKE @pattern ESCAPE E'\\' OR pu.summary_markdown ILIKE @pattern ESCAPE E'\\')
                    )
                    OR EXISTS (
                        SELECT 1
                        FROM decision_records AS linked_decision
                        JOIN pages AS linked_decision_page ON linked_decision_page.id = linked_decision.page_id
                        WHERE linked_decision.workspace_id = @workspaceId
                            AND linked_decision.project_id = pr.id
                            AND linked_decision_page.workspace_id = @workspaceId
                            AND linked_decision_page.trashed_at IS NULL
                            AND linked_decision.summary ILIKE @pattern ESCAPE E'\\'
                    )
                    OR EXISTS (
                        SELECT 1
                        FROM project_documents AS pd
                        JOIN pages AS linked_page ON linked_page.id = pd.page_id
                        WHERE pd.project_id = pr.id
                            AND linked_page.workspace_id = @workspaceId
                            AND linked_page.trashed_at IS NULL
                            AND (linked_page.title ILIKE @pattern ESCAPE E'\\' OR linked_page.search_vector @@ q.ts_query)
                    )
                )

            UNION ALL

            SELECT
                'service'::text,
                service.id,
                COALESCE(NULLIF(profile.display_name, ''), service.detected_name),
                COALESCE(NULLIF(profile.summary, ''), NULLIF(profile.purpose, ''), ''),
                '/infrastructure/services/' || service.id::text,
                GREATEST(service.last_seen_at, COALESCE(profile.updated_at, service.last_seen_at)),
                CASE
                    WHEN lower(COALESCE(NULLIF(profile.display_name, ''), service.detected_name)) = lower(@query) THEN 1.0::double precision
                    WHEN COALESCE(NULLIF(profile.display_name, ''), service.detected_name) ILIKE @prefix ESCAPE E'\\' THEN 0.95::double precision
                    WHEN COALESCE(NULLIF(profile.display_name, ''), service.detected_name) ILIKE @pattern ESCAPE E'\\' THEN 0.9::double precision
                    WHEN to_tsvector('simple', concat_ws(' ', service.detected_name, service.runtime_kind,
                        service.image_reference, profile.display_name, profile.summary, profile.category,
                        profile.purpose, array_to_string(profile.tags, ' '))) @@ q.ts_query
                        THEN 0.6 + LEAST(ts_rank_cd(to_tsvector('simple', concat_ws(' ', service.detected_name,
                            service.runtime_kind, service.image_reference, profile.display_name, profile.summary,
                            profile.category, profile.purpose, array_to_string(profile.tags, ' '))), q.ts_query), 1.0) * 0.15
                    ELSE 0.5::double precision
                END
            FROM infrastructure_services AS service
            LEFT JOIN infrastructure_editorial_profiles AS profile
                ON profile.workspace_id = service.workspace_id
                AND profile.target_kind = 1
                AND profile.target_id = service.id
            CROSS JOIN search_query AS q
            WHERE service.workspace_id = @workspaceId
                AND @tagFilter IS NULL
                AND service.presence IN (1, 2)
                AND (profile.id IS NULL OR (profile.is_hidden = FALSE AND profile.is_archived = FALSE))
                AND (
                    service.detected_name ILIKE @pattern ESCAPE E'\\'
                    OR service.runtime_kind ILIKE @pattern ESCAPE E'\\'
                    OR service.runtime_status ILIKE @pattern ESCAPE E'\\'
                    OR service.image_reference ILIKE @pattern ESCAPE E'\\'
                    OR COALESCE(profile.display_name, '') ILIKE @pattern ESCAPE E'\\'
                    OR COALESCE(profile.summary, '') ILIKE @pattern ESCAPE E'\\'
                    OR COALESCE(profile.category, '') ILIKE @pattern ESCAPE E'\\'
                    OR COALESCE(profile.purpose, '') ILIKE @pattern ESCAPE E'\\'
                    OR array_to_string(profile.tags, ' ') ILIKE @pattern ESCAPE E'\\'
                    OR to_tsvector('simple', concat_ws(' ', service.detected_name, service.runtime_kind,
                        service.image_reference, profile.display_name, profile.summary, profile.category,
                        profile.purpose, array_to_string(profile.tags, ' '))) @@ q.ts_query
                )

            UNION ALL

            SELECT
                'runbook'::text,
                runbook.id,
                page.title,
                CASE runbook.status WHEN 0 THEN 'Draft' WHEN 1 THEN 'Active' ELSE 'Deprecated' END,
                '/runbooks/' || runbook.id::text,
                runbook.updated_at,
                CASE
                    WHEN lower(page.title) = lower(@query) THEN 1.0::double precision
                    WHEN page.title ILIKE @prefix ESCAPE E'\\' THEN 0.95::double precision
                    WHEN page.title ILIKE @pattern ESCAPE E'\\' THEN 0.9::double precision
                    WHEN page.title % @query THEN 0.8 + similarity(page.title, @query) * 0.1
                    WHEN page.search_vector @@ q.ts_query THEN 0.6 + LEAST(ts_rank_cd(page.search_vector, q.ts_query), 1.0) * 0.15
                    ELSE 0.5::double precision
                END
            FROM runbook_profiles AS runbook
            JOIN pages AS page ON page.id = runbook.page_id
            CROSS JOIN search_query AS q
            WHERE page.workspace_id = @workspaceId
                AND page.trashed_at IS NULL
                AND page.document_type = 5
                AND (@tagFilter IS NULL OR EXISTS (
                    SELECT 1 FROM unnest(page.tags) AS candidate_tag(value)
                    WHERE lower(candidate_tag.value) = @tagFilter))
                AND (@query = '' OR (
                    page.search_vector @@ q.ts_query
                    OR page.title % @query
                    OR page.title ILIKE @pattern ESCAPE E'\\'
                    OR page.markdown ILIKE @pattern ESCAPE E'\\'
                ))

            UNION ALL

            SELECT
                'decision'::text,
                decision.id,
                page.title,
                decision.summary,
                CASE WHEN project.id IS NULL
                    THEN '/knowledge/' || page.id::text || '/' || page.slug
                    ELSE '/projects/' || project.id::text || '/decisions/' || decision.id::text END,
                decision.updated_at,
                CASE
                    WHEN lower(page.title) = lower(@query) THEN 1.0::double precision
                    WHEN page.title ILIKE @prefix ESCAPE E'\\' THEN 0.95::double precision
                    WHEN page.title ILIKE @pattern ESCAPE E'\\' THEN 0.9::double precision
                    WHEN page.title % @query THEN 0.8 + similarity(page.title, @query) * 0.1
                    WHEN page.search_vector @@ q.ts_query OR decision.summary ILIKE @pattern ESCAPE E'\\'
                        THEN 0.6 + LEAST(ts_rank_cd(page.search_vector, q.ts_query), 1.0) * 0.15
                    ELSE 0.5::double precision
                END
            FROM decision_records AS decision
            JOIN pages AS page ON page.id = decision.page_id
            LEFT JOIN projects AS project ON project.id = decision.project_id AND project.workspace_id = @workspaceId
            CROSS JOIN search_query AS q
            WHERE decision.workspace_id = @workspaceId
                AND page.workspace_id = @workspaceId
                AND page.trashed_at IS NULL
                AND page.document_type = 4
                AND (@tagFilter IS NULL OR EXISTS (
                    SELECT 1 FROM unnest(page.tags) AS candidate_tag(value)
                    WHERE lower(candidate_tag.value) = @tagFilter))
                AND (@query = '' OR (
                    page.search_vector @@ q.ts_query
                    OR decision.summary ILIKE @pattern ESCAPE E'\\'
                    OR page.title % @query
                    OR page.title ILIKE @pattern ESCAPE E'\\'
                    OR page.markdown ILIKE @pattern ESCAPE E'\\'
                ))
        ),
        grouped_counts AS (
            SELECT
                COUNT(*) FILTER (WHERE kind = 'knowledge')::integer AS knowledge_count,
                COUNT(*) FILTER (WHERE kind = 'project')::integer AS project_count,
                COUNT(*) FILTER (WHERE kind = 'service')::integer AS service_count,
                COUNT(*) FILTER (WHERE kind = 'runbook')::integer AS runbook_count,
                COUNT(*) FILTER (WHERE kind = 'decision')::integer AS decision_count
            FROM candidates
        ),
        page AS MATERIALIZED (
            SELECT *
            FROM candidates AS candidate
            WHERE (@kindFilter IS NULL OR candidate.kind = @kindFilter)
                AND (@hasCursor = FALSE
                    OR candidate.rank < @cursorRank
                    OR (candidate.rank = @cursorRank AND candidate.updated_at < @cursorUpdatedAt)
                    OR (candidate.rank = @cursorRank AND candidate.updated_at = @cursorUpdatedAt AND candidate.kind > @cursorKind)
                    OR (candidate.rank = @cursorRank AND candidate.updated_at = @cursorUpdatedAt AND candidate.kind = @cursorKind AND candidate.id > @cursorId))
            ORDER BY candidate.rank DESC, candidate.updated_at DESC, candidate.kind ASC, candidate.id ASC
            LIMIT @take
        )
        SELECT
            page.kind, page.id, page.title, page.summary, page.href, page.updated_at, page.rank,
            CASE page.kind
                WHEN 'knowledge' THEN (
                    SELECT COALESCE(NULLIF(ts_headline('simple', source.markdown, query.ts_query,
                        'StartSel=**,StopSel=**,MaxWords=35,MinWords=15,MaxFragments=1'), ''),
                        LEFT(regexp_replace(source.markdown, E'[\\r\\n\\t]+', ' ', 'g'), 280))
                    FROM pages AS source CROSS JOIN search_query AS query WHERE source.id = page.id
                )
                WHEN 'project' THEN (
                    SELECT COALESCE(NULLIF(ts_headline('simple', concat_ws(' ', source.name, source.summary,
                        source.current_state_markdown, array_to_string(source.technologies, ' ')), query.ts_query,
                        'StartSel=**,StopSel=**,MaxWords=35,MinWords=15,MaxFragments=1'), ''),
                        LEFT(regexp_replace(source.summary, E'[\\r\\n\\t]+', ' ', 'g'), 280))
                    FROM projects AS source CROSS JOIN search_query AS query WHERE source.id = page.id
                )
                WHEN 'service' THEN (
                    SELECT COALESCE(NULLIF(ts_headline('simple', concat_ws(' ', service.detected_name,
                        profile.display_name, profile.summary, profile.category, profile.purpose,
                        array_to_string(profile.tags, ' ')), query.ts_query,
                        'StartSel=**,StopSel=**,MaxWords=35,MinWords=15,MaxFragments=1'), ''),
                        LEFT(regexp_replace(COALESCE(profile.summary, service.detected_name), E'[\\r\\n\\t]+', ' ', 'g'), 280))
                    FROM infrastructure_services AS service
                    LEFT JOIN infrastructure_editorial_profiles AS profile
                        ON profile.workspace_id = service.workspace_id AND profile.target_kind = 1 AND profile.target_id = service.id
                    CROSS JOIN search_query AS query WHERE service.id = page.id
                )
                WHEN 'runbook' THEN (
                    SELECT COALESCE(NULLIF(ts_headline('simple', source.markdown, query.ts_query,
                        'StartSel=**,StopSel=**,MaxWords=35,MinWords=15,MaxFragments=1'), ''),
                        LEFT(regexp_replace(source.markdown, E'[\\r\\n\\t]+', ' ', 'g'), 280))
                    FROM runbook_profiles AS runbook
                    JOIN pages AS source ON source.id = runbook.page_id
                    CROSS JOIN search_query AS query WHERE runbook.id = page.id
                )
                WHEN 'decision' THEN (
                    SELECT COALESCE(NULLIF(ts_headline('simple', concat_ws(' ', decision.summary, source.markdown), query.ts_query,
                        'StartSel=**,StopSel=**,MaxWords=35,MinWords=15,MaxFragments=1'), ''),
                        LEFT(regexp_replace(decision.summary, E'[\\r\\n\\t]+', ' ', 'g'), 280))
                    FROM decision_records AS decision
                    JOIN pages AS source ON source.id = decision.page_id
                    CROSS JOIN search_query AS query WHERE decision.id = page.id
                )
                ELSE ''
            END AS snippet,
            grouped_counts.knowledge_count, grouped_counts.project_count,
            grouped_counts.service_count, grouped_counts.runbook_count, grouped_counts.decision_count,
            ancestry.titles AS path, ancestry.truncated AS path_truncated
        FROM grouped_counts
        LEFT JOIN page ON TRUE
        -- Knowledge results only, and only for the returned page of results: walk the
        -- parent chain with the same workspace and trash predicates as the search
        -- itself, bounded by depth and a visited list so a corrupt cycle ends. The
        -- walk stops at the first unreadable ancestor; nothing above it is exposed.
        LEFT JOIN LATERAL (
            -- Each step is a primary-key lookup (OFFSET 0 keeps the planner from
            -- flattening it into a join that scans every page per result row).
            WITH RECURSIVE ancestor_chain(id, parent_page_id, title, depth, visited) AS (
                SELECT parent.id, parent.parent_page_id, parent.title, 1, ARRAY[page.id, parent.id]
                FROM (
                    SELECT candidate.id, candidate.parent_page_id, candidate.title
                    FROM pages AS candidate
                    WHERE candidate.id = (SELECT source.parent_page_id FROM pages AS source WHERE source.id = page.id)
                        AND candidate.workspace_id = @workspaceId
                        AND candidate.trashed_at IS NULL
                    OFFSET 0
                ) AS parent
                WHERE page.kind = 'knowledge'
                UNION ALL
                SELECT next_parent.id, next_parent.parent_page_id, next_parent.title, chain.depth + 1,
                    chain.visited || next_parent.id
                FROM ancestor_chain AS chain
                CROSS JOIN LATERAL (
                    SELECT candidate.id, candidate.parent_page_id, candidate.title
                    FROM pages AS candidate
                    WHERE candidate.id = chain.parent_page_id
                        AND candidate.workspace_id = @workspaceId
                        AND candidate.trashed_at IS NULL
                    OFFSET 0
                ) AS next_parent
                WHERE chain.depth < @maxPathDepth
                    AND NOT (next_parent.id = ANY(chain.visited))
            )
            SELECT
                COALESCE((SELECT array_agg(chain.title ORDER BY chain.depth DESC) FROM ancestor_chain AS chain),
                    ARRAY[]::text[]) AS titles,
                COALESCE(
                    (SELECT chain.parent_page_id IS NOT NULL FROM ancestor_chain AS chain ORDER BY chain.depth DESC LIMIT 1),
                    (SELECT source.parent_page_id IS NOT NULL FROM pages AS source WHERE source.id = page.id)) AS truncated
        ) AS ancestry ON page.kind = 'knowledge'
        ORDER BY page.rank DESC NULLS LAST, page.updated_at DESC NULLS LAST, page.kind ASC NULLS LAST, page.id ASC NULLS LAST
        """;

    public async Task<UnifiedSearchPage> SearchAsync(
        Guid workspaceId,
        string query,
        string? tag,
        UnifiedSearchKind? kind,
        string? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        var normalizedQuery = (query ?? string.Empty).Trim();
        if (normalizedQuery.Length > MaxQueryLength)
        {
            normalizedQuery = normalizedQuery[..MaxQueryLength];
        }

        var normalizedTag = NormalizeTag(tag);
        var boundedLimit = Math.Clamp(limit, 1, MaxPageSize);
        var sqlKind = GetSqlKind(kind);
        var hasCursor = TryDecodeCursor(cursor, normalizedQuery, normalizedTag, kind, out var decodedCursor);
        var escapedQuery = EscapeLikePattern(normalizedQuery);
        var pattern = $"%{escapedQuery}%";
        var prefix = $"{escapedQuery}%";

        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        var ownsConnection = connection.State != ConnectionState.Open;
        if (ownsConnection)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using (var thresholdCommand = connection.CreateCommand())
            {
                thresholdCommand.Transaction = transaction;
                thresholdCommand.CommandText = "SET LOCAL pg_trgm.similarity_threshold = '0.2';";
                await thresholdCommand.ExecuteNonQueryAsync(cancellationToken);
            }

            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = Sql;
            command.Parameters.Add(new NpgsqlParameter<Guid>("workspaceId", NpgsqlDbType.Uuid) { Value = workspaceId });
            command.Parameters.Add(new NpgsqlParameter<string>("query", NpgsqlDbType.Text) { Value = normalizedQuery });
            command.Parameters.Add(new NpgsqlParameter("tagFilter", NpgsqlDbType.Text)
            {
                Value = (object?)normalizedTag ?? DBNull.Value
            });
            command.Parameters.Add(new NpgsqlParameter("kindFilter", NpgsqlDbType.Text)
            {
                Value = (object?)sqlKind ?? DBNull.Value
            });
            command.Parameters.Add(new NpgsqlParameter<string>("pattern", NpgsqlDbType.Text) { Value = pattern });
            command.Parameters.Add(new NpgsqlParameter<string>("prefix", NpgsqlDbType.Text) { Value = prefix });
            command.Parameters.Add(new NpgsqlParameter<bool>("hasCursor", NpgsqlDbType.Boolean) { Value = hasCursor });
            command.Parameters.Add(new NpgsqlParameter<double>("cursorRank", NpgsqlDbType.Double) { Value = decodedCursor?.Rank ?? 0d });
            command.Parameters.Add(new NpgsqlParameter<DateTimeOffset>("cursorUpdatedAt", NpgsqlDbType.TimestampTz)
            {
                Value = decodedCursor?.UpdatedAt ?? DateTimeOffset.MinValue
            });
            command.Parameters.Add(new NpgsqlParameter<string>("cursorKind", NpgsqlDbType.Text) { Value = decodedCursor?.Kind ?? string.Empty });
            command.Parameters.Add(new NpgsqlParameter<Guid>("cursorId", NpgsqlDbType.Uuid) { Value = decodedCursor?.Id ?? Guid.Empty });
            command.Parameters.Add(new NpgsqlParameter<int>("take", NpgsqlDbType.Integer) { Value = boundedLimit + 1 });
            command.Parameters.Add(new NpgsqlParameter<int>("maxPathDepth", NpgsqlDbType.Integer) { Value = MaxPathDepth });

            var items = new List<UnifiedSearchHit>();
            UnifiedSearchCountsResult counts = new(0, 0, 0, 0, 0);
            await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            {
                while (await reader.ReadAsync(cancellationToken))
                {
                    counts = new UnifiedSearchCountsResult(
                        reader.GetInt32(8), reader.GetInt32(9), reader.GetInt32(10), reader.GetInt32(11), reader.GetInt32(12));

                    if (reader.IsDBNull(0))
                    {
                        continue;
                    }

                    items.Add(new UnifiedSearchHit(
                        reader.GetString(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3),
                        reader.IsDBNull(7) ? string.Empty : reader.GetString(7),
                        reader.GetFieldValue<DateTimeOffset>(5), reader.GetString(4), reader.GetDouble(6),
                        reader.IsDBNull(13) ? null : reader.GetFieldValue<string[]>(13),
                        !reader.IsDBNull(14) && reader.GetBoolean(14)));
                }
            }

            var hasMore = items.Count > boundedLimit;
            var page = hasMore ? items[..boundedLimit] : items;
            var nextCursor = hasMore && page.Count > 0 ? EncodeCursor(page[^1], normalizedQuery, normalizedTag, kind) : null;
            await transaction.CommitAsync(cancellationToken);
            return new UnifiedSearchPage(page, counts, nextCursor);
        }
        finally
        {
            if (ownsConnection)
            {
                await connection.CloseAsync();
            }
        }
    }

    private static string EscapeLikePattern(string value) => value
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("%", "\\%", StringComparison.Ordinal)
        .Replace("_", "\\_", StringComparison.Ordinal);

    private static string? NormalizeTag(string? tag) =>
        string.IsNullOrWhiteSpace(tag) ? null : tag.Trim().ToLowerInvariant();

    private static string? GetSqlKind(UnifiedSearchKind? kind) => kind switch
    {
        null => null,
        UnifiedSearchKind.Knowledge => "knowledge",
        UnifiedSearchKind.Projects => "project",
        UnifiedSearchKind.Services => "service",
        UnifiedSearchKind.Runbooks => "runbook",
        UnifiedSearchKind.Decisions => "decision",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown unified search kind.")
    };

    private static string EncodeCursor(UnifiedSearchHit item, string query, string? tag, UnifiedSearchKind? kind)
    {
        var payload = new CursorPayload(
            1,
            item.Rank,
            item.UpdatedAt.UtcTicks,
            item.Kind,
            item.Id,
            QueryFingerprint(query, tag, kind),
            DateTimeOffset.UtcNow.Add(CursorLifetime).UtcTicks);
        return Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(payload))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private static bool TryDecodeCursor(
        string? value, string query, string? tag, UnifiedSearchKind? kind, out CursorPayload? payload)
    {
        payload = null;
        if (string.IsNullOrWhiteSpace(value) || value.Length > 1024)
        {
            return false;
        }

        try
        {
            var base64 = value.Replace('-', '+').Replace('_', '/');
            base64 += new string('=', (4 - base64.Length % 4) % 4);
            var parsed = JsonSerializer.Deserialize<CursorPayload>(Convert.FromBase64String(base64));
            if (parsed is null
                || parsed.Version != 1
                || parsed.Kind is not ("knowledge" or "project" or "service" or "runbook" or "decision")
                || !double.IsFinite(parsed.Rank)
                || parsed.Rank is < 0 or > 2
                || parsed.Id == Guid.Empty
                || parsed.QueryHash is null
                || parsed.QueryHash.Length != 64
                || parsed.ExpiresAtUtcTicks < DateTimeOffset.UtcNow.UtcTicks
                || !CryptographicOperations.FixedTimeEquals(
                    Encoding.ASCII.GetBytes(parsed.QueryHash), Encoding.ASCII.GetBytes(QueryFingerprint(query, tag, kind))))
            {
                return false;
            }

            _ = new DateTimeOffset(parsed.UpdatedAtUtcTicks, TimeSpan.Zero);
            payload = parsed;
            return true;
        }
        catch (Exception exception) when (exception is FormatException or JsonException or ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    private static string QueryFingerprint(string query, string? tag, UnifiedSearchKind? kind) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{query}\0{tag ?? string.Empty}\0{kind?.ToString() ?? string.Empty}")));

    private sealed record CursorPayload(
        int Version,
        double Rank,
        long UpdatedAtUtcTicks,
        string Kind,
        Guid Id,
        string QueryHash,
        long ExpiresAtUtcTicks)
    {
        public DateTimeOffset UpdatedAt => new(UpdatedAtUtcTicks, TimeSpan.Zero);
    }
}
