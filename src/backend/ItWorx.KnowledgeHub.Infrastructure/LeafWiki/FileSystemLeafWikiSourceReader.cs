using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ItWorx.KnowledgeHub.Application.Migration;
using ItWorx.KnowledgeHub.Domain.Infrastructure;
using ItWorx.KnowledgeHub.Domain.Migration;

namespace ItWorx.KnowledgeHub.Infrastructure.LeafWiki;

/// <summary>
/// Read-only recursive discovery over a mounted source directory, mirroring
/// <c>tools/leafwiki-inspector/inspect.py</c>'s walk/classify/hash logic
/// (docs/17-leafwiki-migration.md). Never opens a file for write; never follows a
/// symlink outside the source root.
/// </summary>
public sealed class FileSystemLeafWikiSourceReader : ILeafWikiSourceReader
{
    private static readonly byte[] SqliteHeader = "SQLite format 3\0"u8.ToArray();
    private static readonly HashSet<string> MarkdownExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".md", ".markdown", ".mdown", ".mkd"
    };

    public Task<SourceFingerprint> DiscoverAndFingerprintAsync(string sourceRootPath, CancellationToken cancellationToken)
    {
        var root = ResolveSourceRoot(sourceRootPath);

        var entries = new List<DiscoveredSourceEntry>();
        Walk(root, root, entries, cancellationToken);

        entries.Sort((a, b) => string.CompareOrdinal(a.RelativePath, b.RelativePath));

        var manifestHash = ComputeManifestHash(entries);
        return Task.FromResult(new SourceFingerprint(manifestHash, entries));
    }

    public Task<Stream> OpenFileAsync(string sourceRootPath, string relativePath, CancellationToken cancellationToken)
    {
        var root = ResolveSourceRoot(sourceRootPath);
        var full = ResolveInsideRoot(root, relativePath);
        // FileShare.Read + no write access anywhere in this reader — this process
        // never opens a source file for anything but reading
        // (docs/17-leafwiki-migration.md safety contract).
        return Task.FromResult<Stream>(new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read));
    }

    private static string ResolveInsideRoot(string root, string relativePath)
    {
        var full = Path.GetFullPath(Path.Combine(root, relativePath));
        if (!FileSystemPathBoundary.Contains(root, full))
        {
            throw new InvalidOperationException($"Refusing to open a path outside the source root: {relativePath}");
        }

        var relative = Path.GetRelativePath(root, full);
        var current = root;
        if (relative != ".")
        {
            foreach (var segment in relative.Split(
                [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current, segment);
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                {
                    throw new InvalidOperationException($"Refusing to open a reparse point beneath the source root: {relativePath}");
                }
            }
        }

        return current;
    }

    private static string ResolveSourceRoot(string sourceRootPath)
    {
        var fullPath = Path.GetFullPath(sourceRootPath);
        if (!Directory.Exists(fullPath))
        {
            throw new DirectoryNotFoundException($"Source directory does not exist: {sourceRootPath}");
        }

        var volumeRoot = Path.GetPathRoot(fullPath);
        if (string.IsNullOrEmpty(volumeRoot) || !Directory.Exists(volumeRoot))
        {
            throw new DirectoryNotFoundException($"Source directory does not exist: {sourceRootPath}");
        }

        var current = volumeRoot;
        foreach (var segment in fullPath[volumeRoot.Length..].Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            var info = new DirectoryInfo(current);
            if (!info.Exists)
            {
                throw new DirectoryNotFoundException($"Source directory does not exist: {sourceRootPath}");
            }

            if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidOperationException($"Refusing a source root that contains a reparse point: {sourceRootPath}");
            }
        }

        var canonicalRoot = Path.GetFullPath(current);
        if (!FileSystemPathBoundary.Contains(canonicalRoot, fullPath))
        {
            throw new InvalidOperationException($"Refusing a source root outside its canonical boundary: {sourceRootPath}");
        }

        return canonicalRoot;
    }

    private void Walk(string root, string currentDirectory, List<DiscoveredSourceEntry> entries, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        IEnumerable<string> directories;
        IEnumerable<string> files;
        try
        {
            directories = Directory.EnumerateDirectories(currentDirectory).OrderBy(path => path, StringComparer.Ordinal);
            files = Directory.EnumerateFiles(currentDirectory).OrderBy(path => path, StringComparer.Ordinal);
        }
        catch (UnauthorizedAccessException)
        {
            return;
        }

        foreach (var directory in directories)
        {
            var info = new DirectoryInfo(directory);
            if (info.LinkTarget is not null || (info.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                RecordSymlink(root, directory, info.LinkTarget, entries);
                continue; // never follow a directory symlink, inside or outside root
            }

            Walk(root, directory, entries, cancellationToken);
        }

        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var info = new FileInfo(file);
            if (info.LinkTarget is not null || (info.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                RecordSymlink(root, file, info.LinkTarget, entries);
                continue; // recorded but not read
            }

            entries.Add(ClassifyAndHash(root, file));
        }
    }

    private static void RecordSymlink(string root, string path, string? linkTarget, List<DiscoveredSourceEntry> entries)
    {
        var relative = RelativePosix(root, path);
        if (linkTarget is null)
        {
            entries.Add(new DiscoveredSourceEntry(relative, ImportSourceKind.Unsupported, null, null, "unresolved reparse point", false));
            return;
        }

        var resolvedTarget = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, linkTarget));
        var insideRoot = FileSystemPathBoundary.Contains(root, resolvedTarget);

        entries.Add(new DiscoveredSourceEntry(relative, ImportSourceKind.Unsupported, null, null, linkTarget, insideRoot));
    }

    private DiscoveredSourceEntry ClassifyAndHash(string root, string path)
    {
        var relative = RelativePosix(root, path);
        path = ResolveInsideRoot(root, relative);
        var length = new FileInfo(path).Length;

        Span<byte> prefix = stackalloc byte[16];
        int read;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            read = stream.Read(prefix);
        }

        var kind = ClassifyKind(path, prefix[..read]);
        var hash = HashFile(path);

        return new DiscoveredSourceEntry(relative, kind, length, hash, null, null);
    }

    private static ImportSourceKind ClassifyKind(string path, ReadOnlySpan<byte> prefix)
    {
        if (prefix.Length >= SqliteHeader.Length && prefix[..SqliteHeader.Length].SequenceEqual(SqliteHeader))
        {
            return ImportSourceKind.SqliteRow; // "row" is a misnomer here — reused to mean "SQLite database file" at discovery time
        }

        var extension = Path.GetExtension(path);
        if (MarkdownExtensions.Contains(extension))
        {
            return ImportSourceKind.Markdown;
        }

        return ImportSourceKind.Asset;
    }

    private static string HashFile(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var hash = SHA256.HashData(stream);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string RelativePosix(string root, string path) =>
        Path.GetRelativePath(root, path).Replace('\\', '/');

    private static string ComputeManifestHash(List<DiscoveredSourceEntry> entries)
    {
        // Deterministic, field-ordered JSON so the same source tree always produces
        // the same manifest hash regardless of filesystem enumeration order
        // (docs/17-leafwiki-migration.md — "sort entries ordinally and hash the
        // manifest").
        var sb = new StringBuilder();
        sb.Append('[');
        for (var i = 0; i < entries.Count; i++)
        {
            if (i > 0)
            {
                sb.Append(',');
            }

            var entry = entries[i];
            sb.Append('{');
            sb.Append("\"path\":").Append(JsonSerializer.Serialize(entry.RelativePath));
            sb.Append(",\"kind\":").Append(JsonSerializer.Serialize(entry.Kind.ToString()));
            sb.Append(",\"size\":").Append(entry.ByteLength.HasValue
                ? entry.ByteLength.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)
                : "null");
            sb.Append(",\"sha256\":").Append(entry.Sha256 is null ? "null" : JsonSerializer.Serialize(entry.Sha256));
            sb.Append(",\"linkTarget\":").Append(entry.SymlinkTarget is null ? "null" : JsonSerializer.Serialize(entry.SymlinkTarget));
            sb.Append('}');
        }

        sb.Append(']');

        var bytes = Encoding.UTF8.GetBytes(sb.ToString());
        return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }
}
