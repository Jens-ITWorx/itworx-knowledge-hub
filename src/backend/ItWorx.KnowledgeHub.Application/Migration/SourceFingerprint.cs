using ItWorx.KnowledgeHub.Domain.Migration;

namespace ItWorx.KnowledgeHub.Application.Migration;

/// <summary>One discovered source-tree entry, mirroring the shape
/// <c>tools/leafwiki-inspector/inspect.py</c> already produces for the neutral
/// first-inventory report (docs/17-leafwiki-migration.md — this is the same manifest
/// concept, reimplemented in C# because the transactional importer must run inside the
/// application, not as a separate Python process).</summary>
public sealed record DiscoveredSourceEntry(
    string RelativePath,
    ImportSourceKind Kind,
    long? ByteLength,
    string? Sha256,
    string? SymlinkTarget,
    bool? SymlinkTargetInsideRoot);

/// <summary>A deterministic manifest hash over every discovered entry, sorted
/// ordinally by path (docs/17-leafwiki-migration.md — "sort entries ordinally and hash
/// the manifest"). Comparing this value before and after an import proves the source
/// was never mutated (M4-A08).</summary>
public sealed record SourceFingerprint(string ManifestSha256, IReadOnlyList<DiscoveredSourceEntry> Entries);
