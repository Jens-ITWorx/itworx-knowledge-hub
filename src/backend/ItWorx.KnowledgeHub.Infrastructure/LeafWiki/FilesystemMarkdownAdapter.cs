using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ItWorx.KnowledgeHub.Application.Knowledge;
using ItWorx.KnowledgeHub.Application.Migration;
using ItWorx.KnowledgeHub.Domain.Migration;

namespace ItWorx.KnowledgeHub.Infrastructure.LeafWiki;

/// <summary>
/// The filesystem-first adapter from docs/17-leafwiki-migration.md: imports Markdown
/// hierarchy directly from directory structure with no database enrichment. Applies
/// whenever at least one Markdown file is discovered — the safe universal fallback
/// when no validated database adapter applies.
/// </summary>
public sealed partial class FilesystemMarkdownAdapter(ILeafWikiSourceReader reader) : ILeafWikiAdapter
{
    private static readonly string[] IndexFileNames = ["index.md", "_index.md", "readme.md"];

    public string Name => "filesystem-markdown";

    public Task<AdapterAnalysisResult> AnalyzeAsync(string sourceRootPath, SourceFingerprint fingerprint, CancellationToken cancellationToken)
    {
        var hasMarkdown = fingerprint.Entries.Any(entry => entry.Kind == ImportSourceKind.Markdown);
        return Task.FromResult(hasMarkdown
            ? AdapterAnalysisResult.Applicable(["Alleen Markdown-mapstructuur beschikbaar: labels/revisies uit een database worden niet meegenomen."])
            : AdapterAnalysisResult.NotApplicable("Geen Markdown-bestanden gevonden in de bron."));
    }

    public async Task<ImportPlan> BuildPlanAsync(string sourceRootPath, SourceFingerprint fingerprint, CancellationToken cancellationToken)
    {
        var markdownEntries = fingerprint.Entries.Where(entry => entry.Kind == ImportSourceKind.Markdown).ToList();
        var assetPaths = fingerprint.Entries.Where(entry => entry.Kind == ImportSourceKind.Asset).Select(entry => entry.RelativePath).ToHashSet(StringComparer.Ordinal);

        // Every directory that (transitively) contains a Markdown file gets a plan
        // item: either the directory's own index file, or — when no index file
        // exists — a synthetic container page, so genuinely nested pages are
        // preserved rather than flattened to root level.
        var directoriesNeedingContainers = new SortedSet<string>(StringComparer.Ordinal);
        var indexFileByDirectory = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var entry in markdownEntries)
        {
            var directory = PosixDirectoryName(entry.RelativePath);
            var fileName = entry.RelativePath[(directory.Length == 0 ? 0 : directory.Length + 1)..];
            if (IndexFileNames.Contains(fileName, StringComparer.OrdinalIgnoreCase))
            {
                indexFileByDirectory[directory] = entry.RelativePath;
            }
        }

        foreach (var entry in markdownEntries)
        {
            var directory = PosixDirectoryName(entry.RelativePath);
            for (var d = directory; d.Length > 0; d = PosixDirectoryName(d))
            {
                if (!indexFileByDirectory.ContainsKey(d))
                {
                    directoriesNeedingContainers.Add(d);
                }
            }
        }

        var items = new List<ImportPlanItem>();
        var warnings = new List<string>();

        // Synthetic container pages first, shallowest directory first, so a child
        // container's proposed parent (a shallower container or index file) is always
        // already known to the executor.
        foreach (var directory in directoriesNeedingContainers.OrderBy(d => d.Count(c => c == '/')))
        {
            var parentDirectory = PosixDirectoryName(directory);
            var parentIdentity = ResolveParentIdentity(parentDirectory, indexFileByDirectory, directoriesNeedingContainers);

            items.Add(new ImportPlanItem(
                SourceIdentity: "dir:" + directory,
                Kind: ImportSourceKind.Markdown,
                SourceSha256: HashText(directory),
                ProposedTitle: TitleFromSegment(directory.Split('/')[^1]),
                ProposedParentSourceIdentity: parentIdentity,
                Markdown: string.Empty,
                AttachmentSourcePaths: [],
                Conflict: ImportConflictClassification.NoConflict,
                ConflictDetail: null));
        }

        foreach (var entry in markdownEntries.OrderBy(e => e.RelativePath, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();

            await using var stream = await reader.OpenFileAsync(sourceRootPath, entry.RelativePath, cancellationToken);
            // detectEncodingFromByteOrderMarks: true handles a UTF-8 BOM or common
            // Unicode BOMs transparently; falls back to UTF-8 otherwise
            // (docs/17-leafwiki-migration.md — "decode according to detected/declared
            // encoding; report replacements" — full replacement-character diagnostics
            // are a further refinement not yet implemented).
            using var streamReader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var text = await streamReader.ReadToEndAsync(cancellationToken);

            var directory = PosixDirectoryName(entry.RelativePath);
            var fileName = entry.RelativePath[(directory.Length == 0 ? 0 : directory.Length + 1)..];
            var isIndexFile = indexFileByDirectory.TryGetValue(directory, out var indexPath) && indexPath == entry.RelativePath;

            var parsed = ParseMarkdown(text, fileName);

            var parentIdentity = isIndexFile
                ? ResolveParentIdentity(PosixDirectoryName(directory), indexFileByDirectory, directoriesNeedingContainers)
                : ResolveParentIdentity(directory, indexFileByDirectory, directoriesNeedingContainers);

            // A real LeafWiki export commonly writes asset links as source-root-
            // absolute ("/assets/<id>/file.png"), while every fingerprint
            // RelativePath is always root-relative without a leading slash
            // (FileSystemLeafWikiSourceReader's own Path.GetRelativePath output) — an
            // un-normalized exact-string match against assetPaths would silently
            // treat every such reference as "missing" even when the real file is
            // present in the source, permanently dropping the attachment during
            // import rather than merely warning about it. Found against a real
            // LeafWiki export, not a hypothetical: every synthetic fixture this
            // adapter had been tested against only used already-relative asset
            // links, never source-root-absolute ones.
            var normalizedAssetLinks = parsed.AssetLinks
                .Select(link => (Original: link, Normalized: link.TrimStart('/')))
                .ToList();
            var referencedAssets = normalizedAssetLinks
                .Where(link => assetPaths.Contains(link.Normalized))
                .Select(link => link.Normalized)
                .ToList();
            foreach (var missing in normalizedAssetLinks.Where(link => !assetPaths.Contains(link.Normalized)))
            {
                warnings.Add($"{entry.RelativePath}: verwezen bijlage '{missing.Original}' niet gevonden in de bron.");
            }

            items.Add(new ImportPlanItem(
                SourceIdentity: entry.RelativePath,
                Kind: ImportSourceKind.Markdown,
                SourceSha256: entry.Sha256!,
                ProposedTitle: parsed.Title,
                ProposedParentSourceIdentity: parentIdentity,
                Markdown: parsed.Body,
                AttachmentSourcePaths: referencedAssets,
                Conflict: ImportConflictClassification.NoConflict,
                ConflictDetail: null));
        }

        var planHash = ComputePlanHash(items);
        return new ImportPlan(planHash, items, warnings);
    }

    private static string? ResolveParentIdentity(
        string directory,
        Dictionary<string, string> indexFileByDirectory,
        SortedSet<string> directoriesNeedingContainers)
    {
        if (directory.Length == 0)
        {
            return null;
        }

        if (indexFileByDirectory.TryGetValue(directory, out var indexPath))
        {
            return indexPath;
        }

        return directoriesNeedingContainers.Contains(directory) ? "dir:" + directory : null;
    }

    private static string PosixDirectoryName(string relativePath)
    {
        var index = relativePath.LastIndexOf('/');
        return index < 0 ? string.Empty : relativePath[..index];
    }

    internal sealed record ParsedMarkdown(string Title, string Body, IReadOnlyList<string> WikiLinkTargets, IReadOnlyList<string> AssetLinks);

    internal static ParsedMarkdown ParseMarkdown(string text, string fileNameForFallback)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var bodyStart = 0;
        string? frontmatterTitle = null;

        if (lines.Length > 0 && lines[0].Trim() == "---")
        {
            for (var i = 1; i < lines.Length; i++)
            {
                if (lines[i].Trim() == "---")
                {
                    bodyStart = i + 1;
                    break;
                }

                var match = FrontmatterTitleLine().Match(lines[i]);
                if (match.Success)
                {
                    frontmatterTitle = match.Groups["value"].Value.Trim().Trim('"', '\'');
                }
            }
        }

        var body = string.Join('\n', lines[bodyStart..]).TrimStart('\n');

        string? firstHeading = null;
        foreach (var line in lines[bodyStart..])
        {
            if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                firstHeading = line[2..].Trim();
                break;
            }
        }

        var title = frontmatterTitle
            ?? firstHeading
            ?? TitleFromSegment(Path.GetFileNameWithoutExtension(fileNameForFallback));

        var wikiLinks = InternalLinkExtractor.Extract(body).Select(link => link.TargetText).ToList();
        var assetLinks = AssetLinkPattern().Matches(body)
            .Select(match => match.Groups["target"].Value.Trim())
            .Where(target => target.Length > 0 && !target.Contains("://", StringComparison.Ordinal) && !target.StartsWith('#'))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return new ParsedMarkdown(title, body, wikiLinks, assetLinks);
    }

    private static string TitleFromSegment(string segment)
    {
        var spaced = segment.Replace('-', ' ').Replace('_', ' ');
        return System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(spaced);
    }

    private static string HashText(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static string ComputePlanHash(IReadOnlyList<ImportPlanItem> items)
    {
        var sb = new StringBuilder();
        foreach (var item in items.OrderBy(i => i.SourceIdentity, StringComparer.Ordinal))
        {
            sb.Append(item.SourceIdentity).Append('|').Append(item.SourceSha256).Append('|')
                .Append(item.ProposedParentSourceIdentity).Append('\n');
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).ToLowerInvariant();
    }

    [GeneratedRegex(@"^title\s*:\s*(?<value>.+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex FrontmatterTitleLine();

    [GeneratedRegex(@"!?\[[^\]]*\]\((?<target>[^)]+)\)", RegexOptions.Compiled)]
    private static partial Regex AssetLinkPattern();
}
