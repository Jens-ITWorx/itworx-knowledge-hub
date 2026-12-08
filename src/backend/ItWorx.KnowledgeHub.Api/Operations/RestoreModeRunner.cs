using ItWorx.KnowledgeHub.Application.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace ItWorx.KnowledgeHub.Api.Operations;

/// <summary>
/// Restore runs the same deployable image in a distinct maintenance-mode invocation
/// (<c>dotnet ItWorx.KnowledgeHub.Api.dll --restore ...</c>), never as an HTTP endpoint
/// on the live, traffic-serving application (docs/18-backup-restore.md: "Restore is
/// deliberately separate from normal application startup"; ADR-016 decision 4). The
/// core logic here takes no direct dependency on <c>Environment.Exit</c>/process
/// termination so it stays directly unit-testable; only Program.cs's thin top-level
/// wrapper turns the returned exit code into an actual process exit.
/// </summary>
public static class RestoreModeRunner
{
    public const string Flag = "--restore";

    public static bool IsRestoreMode(string[] args) => args.Contains(Flag, StringComparer.Ordinal);

    public static async Task<int> RunAsync(string[] args, IServiceProvider services, TextWriter output, CancellationToken cancellationToken)
    {
        var backupId = GetArgValue(args, "--backup-id");
        var targetConnectionFile = GetArgValue(args, "--target-connection-file");
        var targetAttachments = GetArgValue(args, "--target-attachments");

        if (HasArg(args, "--target-connection") || backupId is null || targetConnectionFile is null || targetAttachments is null)
        {
            await output.WriteLineAsync(
                "Gebruik: --restore --backup-id=<id> --target-connection-file=<beveiligd-pad> --target-attachments=<pad>");
            return 2;
        }

        string targetConnection;
        try
        {
            targetConnection = await ReadTargetConnectionAsync(targetConnectionFile, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await output.WriteLineAsync("Herstel niet gestart: de doelconnectie kon niet veilig worden gelezen.");
            return 2;
        }

        var restoreService = services.GetRequiredService<IRestoreService>();
        RestoreReport report;
        try
        {
            report = await restoreService.RestoreAsync(
                backupId, new RestoreTarget(targetConnection, targetAttachments), cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Provider messages may include the target connection string. Do not
            // print exception text in this maintenance command's output.
            await output.WriteLineAsync("Herstel mislukt; gevoelige foutdetails zijn niet weergegeven.");
            return 1;
        }

        await output.WriteLineAsync($"Herstel van back-up '{report.BackupId}': {(report.Success ? "GESLAAGD" : "MISLUKT")}");
        foreach (var table in report.Tables)
        {
            await output.WriteLineAsync(
                $"  {table.TableName}: {table.RestoredRowCount}/{table.ExpectedRowCount} rijen{(table.Matches ? string.Empty : " (AFWIJKING)")}");
        }

        await output.WriteLineAsync($"  bijlagen: {report.AttachmentsRestored}/{report.AttachmentsExpected}");
        foreach (var warning in report.Warnings)
        {
            await output.WriteLineAsync($"  WAARSCHUWING: {warning}");
        }

        return report.Success ? 0 : 1;
    }

    private static string? GetArgValue(string[] args, string name)
    {
        var prefix = name + "=";
        var matches = args.Where(argument => argument.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        return matches.Length == 1 && matches[0].Length > prefix.Length
            ? matches[0][prefix.Length..]
            : null;
    }

    private static bool HasArg(string[] args, string name) =>
        args.Any(argument => argument.Equals(name, StringComparison.Ordinal)
            || argument.StartsWith(name + "=", StringComparison.Ordinal));

    private static async Task<string> ReadTargetConnectionAsync(string path, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new IOException("Missing connection file.");
        var fullPath = Path.GetFullPath(path);
        var attributes = File.GetAttributes(fullPath);
        if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            throw new IOException("Connection file must be a regular file.");

        if (!OperatingSystem.IsWindows())
        {
            var mode = File.GetUnixFileMode(fullPath);
            const UnixFileMode groupOrOtherAccess = UnixFileMode.GroupRead | UnixFileMode.GroupWrite
                | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;
            if ((mode & groupOrOtherAccess) != 0 || (mode & UnixFileMode.UserRead) == 0)
                throw new IOException("Connection file permissions are too broad.");
        }

        await using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is <= 0 or > 16_384) throw new IOException("Connection file is empty or too large.");
        var bytes = new byte[checked((int)stream.Length)];
        await stream.ReadExactlyAsync(bytes, cancellationToken);
        var extra = new byte[1];
        if (await stream.ReadAsync(extra, cancellationToken) != 0)
            throw new IOException("Connection file changed while being read.");

        var connectionString = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true)
            .GetString(bytes)
            .TrimStart('\uFEFF')
            .TrimEnd('\r', '\n');
        if (string.IsNullOrWhiteSpace(connectionString) || connectionString.Contains('\r') || connectionString.Contains('\n'))
            throw new IOException("Connection file contents are invalid.");
        return connectionString;
    }
}
