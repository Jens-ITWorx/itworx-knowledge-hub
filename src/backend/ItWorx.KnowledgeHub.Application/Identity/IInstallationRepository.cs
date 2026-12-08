namespace ItWorx.KnowledgeHub.Application.Identity;

public interface IInstallationRepository
{
    Task<bool> IsSetupCompleteAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Marks setup complete. Throws <see cref="InvalidOperationException"/> if it was
    /// already complete — callers must treat that as "setup already ran", never as a
    /// silent success, to guarantee the first-run flow is genuinely single-use even
    /// under a concurrent double submit.
    /// </summary>
    Task CompleteSetupAsync(DateTimeOffset completedAt, CancellationToken cancellationToken);
}
