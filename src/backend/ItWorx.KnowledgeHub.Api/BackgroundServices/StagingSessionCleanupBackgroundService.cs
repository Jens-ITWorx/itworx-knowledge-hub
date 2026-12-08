using ItWorx.KnowledgeHub.Application.Knowledge;
using ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

namespace ItWorx.KnowledgeHub.Api.BackgroundServices;

/// <summary>
/// Periodically reclaims expired, abandoned page-creation staging sessions
/// (docs/adr/ADR-029-v2-r5-final-hardening.md). A thin host-lifetime loop only — every
/// actual safety property (bounded batch, atomic per-session claim, lock-serialized
/// blob garbage collection, per-session error isolation) lives in
/// <see cref="CleanupExpiredPageCreationSessionsUseCase"/>, shared with the admin
/// "run now" action, so the two paths can never diverge in behavior.
/// </summary>
public sealed partial class StagingSessionCleanupBackgroundService(
    IServiceScopeFactory scopeFactory,
    StagingSessionCleanupOptions options,
    StagingCleanupStatusTracker statusTracker,
    TimeProvider timeProvider,
    ILogger<StagingSessionCleanupBackgroundService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled)
        {
            LogDisabled();
            return;
        }

        // A short initial delay lets the host finish starting (migrations, health
        // checks) before the first pass, rather than racing application startup.
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(10), timeProvider, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            await RunOnceAsync("scheduled", stoppingToken);

            try
            {
                await Task.Delay(options.Interval, timeProvider, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task RunOnceAsync(string trigger, CancellationToken cancellationToken)
    {
        var startedAt = timeProvider.GetUtcNow();
        statusTracker.RecordStart(startedAt, trigger);

        try
        {
            using var scope = scopeFactory.CreateScope();
            var useCase = scope.ServiceProvider.GetRequiredService<CleanupExpiredPageCreationSessionsUseCase>();
            var result = await useCase.ExecuteAsync(options.BatchSize, cancellationToken);

            statusTracker.RecordCompletion(timeProvider.GetUtcNow(), result);

            if (result.SessionsClaimed > 0 || result.Errors.Count > 0)
            {
                LogRunSummary(result.SessionsClaimed, result.AttachmentReferencesRemoved, result.BlobsRemoved, result.Errors.Count);

                foreach (var error in result.Errors)
                {
                    LogSessionError(error);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            statusTracker.RecordCompletion(timeProvider.GetUtcNow(), StagingCleanupRunResult.Empty);
        }
        catch (Exception ex)
        {
            // A whole-run failure (e.g. the database is briefly unreachable) never
            // crashes the host — it is logged and the next scheduled tick simply tries
            // again; every session-level error is already caught and reported inside
            // the use case itself.
            statusTracker.RecordCompletion(
                timeProvider.GetUtcNow(),
                new StagingCleanupRunResult(0, 0, 0, 0, 0, [$"Volledige cleanup-run mislukt: {ex.Message}"]));
            LogRunFailed(ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Staging-cleanup-achtergrondtaak is uitgeschakeld via configuratie.")]
    private partial void LogDisabled();

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Staging-cleanup: {Claimed} sessie(s) opgeruimd, {References} bijlage(n), {Blobs} blob(s), {Errors} fout(en).")]
    private partial void LogRunSummary(int claimed, int references, int blobs, int errors);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Staging-cleanup fout: {Error}")]
    private partial void LogSessionError(string error);

    [LoggerMessage(Level = LogLevel.Error, Message = "Staging-cleanup-run mislukt.")]
    private partial void LogRunFailed(Exception exception);
}
