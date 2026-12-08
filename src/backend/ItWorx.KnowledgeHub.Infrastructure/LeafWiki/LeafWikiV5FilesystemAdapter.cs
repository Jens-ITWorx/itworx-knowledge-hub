using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ItWorx.KnowledgeHub.Application.Migration;
using ItWorx.KnowledgeHub.Domain.Migration;

namespace ItWorx.KnowledgeHub.Infrastructure.LeafWiki;

/// <summary>
/// A version-validated adapter for a real LeafWiki filesystem export (schema version 5:
/// <c>schema.json</c> <c>{"version": 5}</c>, one Markdown file per page with a
/// <c>leafwiki_id</c>/<c>leafwiki_title</c> YAML frontmatter block, one
/// <c>.order.json</c> per directory listing that directory's children in the author's
/// own order, and assets addressed source-root-absolutely as
/// <c>/assets/&lt;page-id&gt;/&lt;file&gt;</c>).
///
/// <para>
/// It exists because <see cref="FilesystemMarkdownAdapter"/> — the deliberately
/// generic, signature-free fallback — cannot read any of that: it looks for a plain
/// <c>title:</c> frontmatter key (LeafWiki writes <c>leafwiki_title</c>, sometimes as a
/// YAML double-quoted scalar with <c>\Uxxxxxxxx</c> escapes), so every page whose body
/// has no <c>#</c> heading would silently be titled after its filename, and it orders
/// siblings by ordinal path, discarding the author's curation entirely.
/// </para>
///
/// <para>
/// Per docs/17-leafwiki-migration.md a known adapter must validate its expected
/// signature before reading semantic fields: this one refuses to apply unless the
/// discovered source really looks like schema version 5, leaving the generic
/// filesystem adapter to handle anything else rather than guessing.
/// </para>
/// </summary>
public sealed partial class LeafWikiV5FilesystemAdapter(ILeafWikiSourceReader reader) : ILeafWikiAdapter
{
    private const string SchemaFileName = "schema.json";
    private const string OrderFileName = ".order.json";
    private const string IndexFileName = "index.md";
    private const int SupportedSchemaVersion = 5;

    /// <summary>
    /// How many Markdown files <see cref="AnalyzeAsync"/> opens to decide whether this
    /// really is a LeafWiki v5 export. Bounded so applicability detection stays cheap
    /// on a large source; deterministic because the fingerprint's entries are already
    /// ordinally sorted.
    /// </summary>
    private const int SignatureSampleSize = 25;

    public string Name => "leafwiki-filesystem-v5";

    public async Task<AdapterAnalysisResult> AnalyzeAsync(
        string sourceRootPath, SourceFingerprint fingerprint, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fingerprint);

        var markdownEntries = fingerprint.Entries
            .Where(entry => entry.Kind == ImportSourceKind.Markdown)
            .ToList();
        if (markdownEntries.Count == 0)
        {
            return AdapterAnalysisResult.NotApplicable("Geen Markdown-bestanden gevonden in de bron.");
        }

        var schemaEntry = fingerprint.Entries.FirstOrDefault(entry =>
            string.Equals(entry.RelativePath, SchemaFileName, StringComparison.Ordinal));
        if (schemaEntry is not null)
        {
            var declaredVersion = await ReadSchemaVersionAsync(sourceRootPath, cancellationToken);
            if (declaredVersion is null)
            {
                return AdapterAnalysisResult.NotApplicable(
                    "schema.json is aanwezig maar niet leesbaar als LeafWiki-schemaversie.");
            }

            if (declaredVersion != SupportedSchemaVersion)
            {
                // An unknown *declared* version is exactly the case the migration
                // document says must never be guessed at.
                return AdapterAnalysisResult.NotApplicable(
                    $"LeafWiki-schemaversie {declaredVersion} wordt niet ondersteund door deze adapter (verwacht {SupportedSchemaVersion}).");
            }
        }

        var sampled = 0;
        var withLeafWikiFrontmatter = 0;
        foreach (var entry in markdownEntries.Take(SignatureSampleSize))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var frontmatter = (await ReadPageAsync(sourceRootPath, entry.RelativePath, cancellationToken)).Frontmatter;
            sampled++;
            if (frontmatter.ContainsKey("leafwiki_id"))
            {
                withLeafWikiFrontmatter++;
            }
        }

        if (withLeafWikiFrontmatter == 0)
        {
            return AdapterAnalysisResult.NotApplicable(
                "Geen LeafWiki-frontmatter (leafwiki_id) aangetroffen; dit is geen LeafWiki v5-export.");
        }

        var warnings = new List<string>();
        if (withLeafWikiFrontmatter < sampled)
        {
            warnings.Add(
                $"{sampled - withLeafWikiFrontmatter} van de {sampled} bemonsterde Markdown-bestanden hebben geen leafwiki_id; "
                + "die pagina's krijgen een titel uit hun kop of bestandsnaam.");
        }

        if (schemaEntry is null)
        {
            warnings.Add("Geen schema.json in de bron: versie is afgeleid uit de frontmatter, niet expliciet bevestigd.");
        }

        warnings.Add("Labels, revisiegeschiedenis en auteurs uit de LeafWiki-databases worden niet meegenomen; alleen Markdown, hiërarchie, volgorde en bijlagen.");
        return AdapterAnalysisResult.Applicable(warnings);
    }

    public async Task<ImportPlan> BuildPlanAsync(
        string sourceRootPath, SourceFingerprint fingerprint, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fingerprint);

        var warnings = new List<string>();
        var assetPaths = fingerprint.Entries
            .Where(entry => entry.Kind == ImportSourceKind.Asset)
            .Select(entry => entry.RelativePath)
            .ToHashSet(StringComparer.Ordinal);

        var markdownEntries = fingerprint.Entries
            .Where(entry => entry.Kind == ImportSourceKind.Markdown)
            .OrderBy(entry => entry.RelativePath, StringComparer.Ordinal)
            .ToList();

        var pages = new Dictionary<string, SourcePage>(StringComparer.Ordinal);
        foreach (var entry in markdownEntries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var parsed = await ReadPageAsync(sourceRootPath, entry.RelativePath, cancellationToken);
            pages[entry.RelativePath] = parsed with { Sha256 = entry.Sha256! };
        }

        // Directory → the Markdown file that represents that directory as a page.
        var indexByDirectory = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var relativePath in pages.Keys)
        {
            var directory = PosixDirectoryName(relativePath);
            if (string.Equals(FileName(relativePath), IndexFileName, StringComparison.OrdinalIgnoreCase))
            {
                indexByDirectory[directory] = relativePath;
            }
        }

        // Every directory that (transitively) holds Markdown must exist as a page, so
        // a directory without its own index.md still gets a synthetic container rather
        // than having its children flattened upward.
        var allDirectories = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var relativePath in pages.Keys)
        {
            for (var d = PosixDirectoryName(relativePath); d.Length > 0; d = PosixDirectoryName(d))
            {
                allDirectories.Add(d);
            }
        }

        var childDirectories = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var directory in allDirectories)
        {
            var parent = PosixDirectoryName(directory);
            if (!childDirectories.TryGetValue(parent, out var siblings))
            {
                siblings = [];
                childDirectories[parent] = siblings;
            }

            siblings.Add(directory);
        }

        var orderByDirectory = await ReadOrderFilesAsync(sourceRootPath, fingerprint, cancellationToken);
        var identityByLeafWikiId = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (relativePath, page) in pages)
        {
            if (page.LeafWikiId is { Length: > 0 } id && !identityByLeafWikiId.TryAdd(id, relativePath))
            {
                warnings.Add($"Dubbele leafwiki_id '{id}': zowel '{identityByLeafWikiId[id]}' als '{relativePath}'.");
            }
        }

        var items = new List<ImportPlanItem>();
        AppendDirectory(
            directory: string.Empty,
            parentIdentity: null,
            pages, indexByDirectory, childDirectories, orderByDirectory, identityByLeafWikiId,
            assetPaths, items, warnings, cancellationToken);

        // Anything the depth-first walk did not reach (only possible if the source has
        // an unexpected shape) must still be imported rather than silently dropped.
        var emitted = items.Select(item => item.SourceIdentity).ToHashSet(StringComparer.Ordinal);
        foreach (var (relativePath, page) in pages.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (emitted.Contains(relativePath))
            {
                continue;
            }

            warnings.Add($"'{relativePath}' viel buiten de mapstructuur en is als hoofdpagina gepland.");
            items.Add(BuildPageItem(relativePath, page, parentIdentity: null, assetPaths, warnings));
        }

        return new ImportPlan(ComputePlanHash(items), items, warnings);
    }

    private static void AppendDirectory(
        string directory,
        string? parentIdentity,
        Dictionary<string, SourcePage> pages,
        Dictionary<string, string> indexByDirectory,
        Dictionary<string, List<string>> childDirectories,
        Dictionary<string, IReadOnlyList<string>> orderByDirectory,
        Dictionary<string, string> identityByLeafWikiId,
        HashSet<string> assetPaths,
        List<ImportPlanItem> items,
        List<string> warnings,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ownIdentity = parentIdentity;
        if (directory.Length > 0)
        {
            if (indexByDirectory.TryGetValue(directory, out var indexPath))
            {
                items.Add(BuildPageItem(indexPath, pages[indexPath], parentIdentity, assetPaths, warnings));
                ownIdentity = indexPath;
            }
            else
            {
                ownIdentity = "dir:" + directory;
                items.Add(new ImportPlanItem(
                    SourceIdentity: ownIdentity,
                    Kind: ImportSourceKind.Markdown,
                    SourceSha256: HashText(directory),
                    ProposedTitle: TitleFromSegment(directory.Split('/')[^1]),
                    ProposedParentSourceIdentity: parentIdentity,
                    Markdown: string.Empty,
                    AttachmentSourcePaths: [],
                    Conflict: ImportConflictClassification.NoConflict,
                    ConflictDetail: null));
            }
        }

        // Children of this directory: its non-index Markdown files, plus each
        // subdirectory (represented by that subdirectory's own index page).
        var childFiles = pages.Keys
            .Where(path => string.Equals(PosixDirectoryName(path), directory, StringComparison.Ordinal))
            .Where(path => !string.Equals(indexByDirectory.GetValueOrDefault(directory), path, StringComparison.Ordinal))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToList();
        var subdirectories = childDirectories.GetValueOrDefault(directory, [])
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToList();

        // A child is addressed by the LeafWiki id of the page representing it, which
        // for a subdirectory is that subdirectory's index page.
        var childKeys = new List<ChildKey>();
        childKeys.AddRange(childFiles.Select(path => new ChildKey(path, IsDirectory: false)));
        childKeys.AddRange(subdirectories.Select(path => new ChildKey(path, IsDirectory: true)));

        var ordered = OrderChildren(directory, childKeys, pages, indexByDirectory, orderByDirectory, identityByLeafWikiId, warnings);

        foreach (var child in ordered)
        {
            if (child.IsDirectory)
            {
                AppendDirectory(child.Path, ownIdentity, pages, indexByDirectory, childDirectories,
                    orderByDirectory, identityByLeafWikiId, assetPaths, items, warnings, cancellationToken);
            }
            else
            {
                items.Add(BuildPageItem(child.Path, pages[child.Path], ownIdentity, assetPaths, warnings));
            }
        }
    }

    /// <summary>
    /// Applies the directory's <c>.order.json</c>: children it lists come first, in
    /// exactly that order; anything it does not list keeps a deterministic ordinal
    /// position after them (never dropped).
    /// </summary>
    private static List<ChildKey> OrderChildren(
        string directory,
        List<ChildKey> children,
        Dictionary<string, SourcePage> pages,
        Dictionary<string, string> indexByDirectory,
        Dictionary<string, IReadOnlyList<string>> orderByDirectory,
        Dictionary<string, string> identityByLeafWikiId,
        List<string> warnings)
    {
        if (!orderByDirectory.TryGetValue(directory, out var orderedIds) || orderedIds.Count == 0)
        {
            return children;
        }

        string? RepresentingPath(ChildKey child) => child.IsDirectory
            ? indexByDirectory.GetValueOrDefault(child.Path)
            : child.Path;

        var byLeafWikiId = new Dictionary<string, ChildKey>(StringComparer.Ordinal);
        foreach (var child in children)
        {
            var representing = RepresentingPath(child);
            if (representing is not null
                && pages.TryGetValue(representing, out var page)
                && page.LeafWikiId is { Length: > 0 } id)
            {
                byLeafWikiId[id] = child;
            }
        }

        var result = new List<ChildKey>(children.Count);
        var placed = new HashSet<ChildKey>();
        foreach (var id in orderedIds)
        {
            if (!byLeafWikiId.TryGetValue(id, out var child))
            {
                warnings.Add($"{(directory.Length == 0 ? "<hoofdmap>" : directory)}/{OrderFileName}: id '{id}' hoort bij geen enkele gevonden pagina.");
                continue;
            }

            if (placed.Add(child))
            {
                result.Add(child);
            }
        }

        foreach (var child in children.Where(child => !placed.Contains(child)))
        {
            result.Add(child);
        }

        return result;
    }

    private static ImportPlanItem BuildPageItem(
        string relativePath,
        SourcePage page,
        string? parentIdentity,
        HashSet<string> assetPaths,
        List<string> warnings)
    {
        var referencedAssets = new List<string>();
        foreach (var link in page.AssetLinks)
        {
            var normalized = link.TrimStart('/');
            if (assetPaths.Contains(normalized))
            {
                if (!referencedAssets.Contains(normalized, StringComparer.Ordinal))
                {
                    referencedAssets.Add(normalized);
                }
            }
            else
            {
                warnings.Add($"{relativePath}: verwezen bijlage '{link}' niet gevonden in de bron.");
            }
        }

        return new ImportPlanItem(
            SourceIdentity: relativePath,
            Kind: ImportSourceKind.Markdown,
            SourceSha256: page.Sha256,
            ProposedTitle: page.Title,
            ProposedParentSourceIdentity: parentIdentity,
            Markdown: page.Body,
            AttachmentSourcePaths: referencedAssets,
            Conflict: ImportConflictClassification.NoConflict,
            ConflictDetail: null);
    }

    private async Task<Dictionary<string, IReadOnlyList<string>>> ReadOrderFilesAsync(
        string sourceRootPath, SourceFingerprint fingerprint, CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var entry in fingerprint.Entries)
        {
            if (!string.Equals(FileName(entry.RelativePath), OrderFileName, StringComparison.Ordinal))
            {
                continue;
            }

            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await using var stream = await reader.OpenFileAsync(sourceRootPath, entry.RelativePath, cancellationToken);
                using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
                if (document.RootElement.TryGetProperty("ordered_ids", out var ids) && ids.ValueKind == JsonValueKind.Array)
                {
                    result[PosixDirectoryName(entry.RelativePath)] = ids
                        .EnumerateArray()
                        .Where(id => id.ValueKind == JsonValueKind.String)
                        .Select(id => id.GetString()!)
                        .ToList();
                }
            }
            catch (JsonException)
            {
                // An unreadable order file degrades to ordinal ordering; never a
                // reason to refuse the whole import.
            }
        }

        return result;
    }

    private async Task<int?> ReadSchemaVersionAsync(string sourceRootPath, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = await reader.OpenFileAsync(sourceRootPath, SchemaFileName, cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            return document.RootElement.TryGetProperty("version", out var version) && version.TryGetInt32(out var value)
                ? value
                : null;
        }
        catch (Exception exception) when (exception is JsonException or IOException)
        {
            return null;
        }
    }

    private async Task<SourcePage> ReadPageAsync(string sourceRootPath, string relativePath, CancellationToken cancellationToken)
    {
        await using var stream = await reader.OpenFileAsync(sourceRootPath, relativePath, cancellationToken);
        using var streamReader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var text = await streamReader.ReadToEndAsync(cancellationToken);
        return ParsePage(text, relativePath);
    }

    internal static SourcePage ParsePage(string text, string relativePath)
    {
        ArgumentNullException.ThrowIfNull(text);

        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var frontmatter = new Dictionary<string, string>(StringComparer.Ordinal);
        var bodyStart = 0;

        if (lines.Length > 0 && lines[0].Trim() == "---")
        {
            for (var i = 1; i < lines.Length; i++)
            {
                if (lines[i].Trim() == "---")
                {
                    bodyStart = i + 1;
                    break;
                }

                var match = FrontmatterLine().Match(lines[i]);
                if (match.Success)
                {
                    frontmatter[match.Groups["key"].Value] = match.Groups["value"].Value.Trim();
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

        // LeafWiki's own stored title wins over the body's heading: they legitimately
        // differ (a page titled "Quick Commands" whose body opens with
        // "# ROUTER – QUICK COMMANDS"), and the stored title is what the author sees
        // in LeafWiki's navigation.
        var title = DecodeScalar(frontmatter.GetValueOrDefault("leafwiki_title"))
            ?? DecodeScalar(frontmatter.GetValueOrDefault("title"))
            ?? firstHeading
            ?? TitleFromSegment(Path.GetFileNameWithoutExtension(FileName(relativePath)));

        body = RemoveRedundantTitleHeading(body, title);

        var assetLinks = AssetLinkPattern().Matches(body)
            .Select(match => match.Groups["target"].Value.Trim())
            .Where(target => target.Length > 0
                && !target.Contains("://", StringComparison.Ordinal)
                && !target.StartsWith('#'))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return new SourcePage(
            LeafWikiId: DecodeScalar(frontmatter.GetValueOrDefault("leafwiki_id")),
            Title: title,
            Body: body,
            AssetLinks: assetLinks,
            Frontmatter: frontmatter,
            Sha256: string.Empty);
    }

    /// <summary>
    /// Drops a leading level-1 heading that only repeats the page's own title.
    ///
    /// <para>
    /// In LeafWiki that heading *is* the visible title — the reader sees the body and
    /// nothing else. This application renders the stored title as the page's heading
    /// and the Markdown below it, so importing such a body verbatim shows the very same
    /// title twice on every single imported page, and puts two <c>h1</c> elements in one
    /// document. Only an exact match (after trimming) is removed, so a body heading that
    /// genuinely says something different from the title — LeafWiki really does contain
    /// pages titled "Quick Commands" opening with "# ROUTER – QUICK COMMANDS" — is
    /// content and is kept untouched. Nothing is lost either way: the removed text is
    /// exactly the title that is now displayed above it, and the source file itself is
    /// never modified.
    /// </para>
    /// </summary>
    internal static string RemoveRedundantTitleHeading(string body, string title)
    {
        var lines = body.Split('\n');
        var first = 0;
        while (first < lines.Length && lines[first].Trim().Length == 0)
        {
            first++;
        }

        if (first >= lines.Length
            || !lines[first].StartsWith("# ", StringComparison.Ordinal)
            || !string.Equals(lines[first][2..].Trim(), title.Trim(), StringComparison.Ordinal))
        {
            return body;
        }

        var remaining = lines[(first + 1)..];
        var keepFrom = 0;
        while (keepFrom < remaining.Length && remaining[keepFrom].Trim().Length == 0)
        {
            keepFrom++;
        }

        return string.Join('\n', remaining[keepFrom..]);
    }

    /// <summary>
    /// Decodes a YAML scalar as LeafWiki writes it: a plain scalar, a single-quoted
    /// scalar, or — for any title containing non-ASCII text, which is most of a real
    /// Dutch/emoji-annotated wiki — a double-quoted scalar with <c>\Uxxxxxxxx</c>,
    /// <c>\uxxxx</c> and <c>\xxx</c> escapes. Taking the raw text instead would publish
    /// literal <c>"\U0001F539 Port Roles"</c> as a page title.
    /// </summary>
    internal static string? DecodeScalar(string? raw)
    {
        if (raw is null)
        {
            return null;
        }

        var value = raw.Trim();
        if (value.Length == 0)
        {
            return null;
        }

        if (value.Length >= 2 && value[0] == '\'' && value[^1] == '\'')
        {
            return Unwrap(value[1..^1].Replace("''", "'", StringComparison.Ordinal));
        }

        if (value.Length < 2 || value[0] != '"' || value[^1] != '"')
        {
            return Unwrap(value);
        }

        var inner = value[1..^1];
        var builder = new StringBuilder(inner.Length);
        for (var i = 0; i < inner.Length; i++)
        {
            if (inner[i] != '\\' || i + 1 >= inner.Length)
            {
                builder.Append(inner[i]);
                continue;
            }

            var escape = inner[i + 1];
            switch (escape)
            {
                case 'U' when TryAppendCodePoint(builder, inner, i + 2, 8):
                    i += 9;
                    break;
                case 'u' when TryAppendCodePoint(builder, inner, i + 2, 4):
                    i += 5;
                    break;
                case 'x' when TryAppendCodePoint(builder, inner, i + 2, 2):
                    i += 3;
                    break;
                case 'n':
                    builder.Append('\n');
                    i++;
                    break;
                case 't':
                    builder.Append('\t');
                    i++;
                    break;
                case 'r':
                    builder.Append('\r');
                    i++;
                    break;
                case '0':
                    builder.Append('\0');
                    i++;
                    break;
                default:
                    // Covers \" \\ \/ and anything unrecognized, which YAML treats as
                    // the escaped character itself.
                    builder.Append(escape);
                    i++;
                    break;
            }
        }

        return Unwrap(builder.ToString());

        static string? Unwrap(string candidate)
        {
            var trimmed = candidate.Trim();
            return trimmed.Length == 0 ? null : trimmed;
        }
    }

    private static bool TryAppendCodePoint(StringBuilder builder, string inner, int start, int length)
    {
        if (start + length > inner.Length)
        {
            return false;
        }

        var span = inner.AsSpan(start, length);
        if (!int.TryParse(span, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var codePoint))
        {
            return false;
        }

        if (codePoint < 0 || codePoint > 0x10FFFF || (codePoint >= 0xD800 && codePoint <= 0xDFFF))
        {
            return false;
        }

        builder.Append(char.ConvertFromUtf32(codePoint));
        return true;
    }

    private static string FileName(string relativePath)
    {
        var index = relativePath.LastIndexOf('/');
        return index < 0 ? relativePath : relativePath[(index + 1)..];
    }

    private static string PosixDirectoryName(string relativePath)
    {
        var index = relativePath.LastIndexOf('/');
        return index < 0 ? string.Empty : relativePath[..index];
    }

    private static string TitleFromSegment(string segment)
    {
        var spaced = segment.Replace('-', ' ').Replace('_', ' ');
        return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(spaced);
    }

    private static string HashText(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static string ComputePlanHash(IReadOnlyList<ImportPlanItem> items)
    {
        var builder = new StringBuilder();
        foreach (var item in items.OrderBy(item => item.SourceIdentity, StringComparer.Ordinal))
        {
            builder.Append(item.SourceIdentity).Append('|')
                .Append(item.SourceSha256).Append('|')
                .Append(item.ProposedParentSourceIdentity).Append('\n');
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString()))).ToLowerInvariant();
    }

    internal sealed record SourcePage(
        string? LeafWikiId,
        string Title,
        string Body,
        IReadOnlyList<string> AssetLinks,
        IReadOnlyDictionary<string, string> Frontmatter,
        string Sha256);

    private sealed record ChildKey(string Path, bool IsDirectory);

    [GeneratedRegex(@"^(?<key>[A-Za-z0-9_]+)\s*:\s*(?<value>.*)$", RegexOptions.Compiled)]
    private static partial Regex FrontmatterLine();

    [GeneratedRegex(@"!?\[[^\]]*\]\((?<target>[^)]+)\)", RegexOptions.Compiled)]
    private static partial Regex AssetLinkPattern();
}
