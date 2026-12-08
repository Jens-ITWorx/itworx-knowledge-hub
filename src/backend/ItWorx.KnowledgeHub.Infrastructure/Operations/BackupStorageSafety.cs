namespace ItWorx.KnowledgeHub.Infrastructure.Operations;

internal static class BackupStorageSafety
{
    private static readonly UnixFileMode OwnerOnlyDirectory =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private static readonly UnixFileMode OwnerOnlyFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    internal static bool SafeId(string? id) => id is { Length: > 0 and <= 100 }
        && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    internal static void EnsurePrivateDirectory(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var pathRoot = Path.GetPathRoot(fullPath)!;
        if (fullPath.TrimEnd(Path.DirectorySeparatorChar) == pathRoot.TrimEnd(Path.DirectorySeparatorChar)
            || !IsSafePath(path, path))
            throw new InvalidOperationException("Onveilige back-upopslag.");

        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(path);
            return;
        }

        try
        {
            Directory.CreateDirectory(path, OwnerOnlyDirectory);
            File.SetUnixFileMode(path, OwnerOnlyDirectory);
            if (File.GetUnixFileMode(path) != OwnerOnlyDirectory)
                throw new IOException("Unix directory permissions did not match the requested private mode.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw new IOException("De back-upmap kan niet tot Unix-modus 0700 worden beperkt.", exception);
        }
    }

    internal static FileStream CreatePrivateFile(
        string path,
        FileMode mode = FileMode.CreateNew,
        FileAccess access = FileAccess.Write,
        FileOptions options = FileOptions.None)
    {
        var streamOptions = new FileStreamOptions
        {
            Mode = mode,
            Access = access,
            Share = FileShare.None,
            Options = options
        };
        if (!OperatingSystem.IsWindows())
            streamOptions.UnixCreateMode = OwnerOnlyFile;

        FileStream? stream = null;
        try
        {
            stream = new FileStream(path, streamOptions);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(path, OwnerOnlyFile);
                if (File.GetUnixFileMode(path) != OwnerOnlyFile)
                    throw new IOException("Unix file permissions did not match the requested private mode.");
            }
            return stream;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            stream?.Dispose();
            throw new IOException("Het back-upbestand kan niet tot Unix-modus 0600 worden beperkt.", exception);
        }
    }

    // Lexical containment alone does not stop a symlink or Windows junction.
    internal static bool IsSafePath(string root, string candidate)
    {
        var fullRoot = Path.GetFullPath(root);
        var fullCandidate = Path.GetFullPath(candidate);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!fullCandidate.Equals(fullRoot, comparison)
            && !fullCandidate.StartsWith(fullRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, comparison))
            return false;
        for (var current = fullCandidate; current is not null; current = Path.GetDirectoryName(current))
        {
            if ((File.Exists(current) || Directory.Exists(current))
                && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return false;
        }
        return true;
    }

    internal static FileStream AcquireLease(string root)
    {
        EnsurePrivateDirectory(root);
        var path = Path.Combine(root, ".backup.lock");
        if (!IsSafePath(root, path)) throw new InvalidOperationException("Onveilige back-upopslag.");
        // Do not unlink the lock: another process could otherwise acquire the old
        // inode and a third process a new inode. Closing releases the OS lease.
        return CreatePrivateFile(path, FileMode.OpenOrCreate, FileAccess.ReadWrite);
    }
}
