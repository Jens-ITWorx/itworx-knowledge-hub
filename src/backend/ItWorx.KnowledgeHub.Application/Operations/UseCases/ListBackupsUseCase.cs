namespace ItWorx.KnowledgeHub.Application.Operations.UseCases;

public sealed class ListBackupsUseCase(IBackupService backups)
{
    public Task<IReadOnlyList<BackupSummary>> ExecuteAsync(CancellationToken cancellationToken) =>
        backups.ListBackupsAsync(cancellationToken);
}
