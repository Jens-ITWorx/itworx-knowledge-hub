using ItWorx.KnowledgeHub.Application.Sources;
using ItWorx.KnowledgeHub.Application.Sources.UseCases;

namespace ItWorx.KnowledgeHub.Api.BackgroundServices;

/// <summary>
/// Queues one sync per interval for every enabled Gitea document source (M13, ADR-045).
/// The sync itself runs in the durable job queue. Does nothing while Gitea is not
/// configured or the interval is 0.
/// </summary>
public sealed partial class GitDocumentSyncWorker(
    IServiceScopeFactory scopeFactory,
    GitDocumentSyncOptions options,
    TimeProvider timeProvider,
    ILogger<GitDocumentSyncWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (options.IntervalHours <= 0)
        {
            LogDisabled();
            return;
        }

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(30), timeProvider, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                if (scope.ServiceProvider.GetRequiredService<IGitRepositoryReader>().IsConfigured)
                {
                    var queued = await scope.ServiceProvider.GetRequiredService<GitDocumentSyncScheduler>()
                        .RunDueAsync(timeProvider.GetUtcNow(), stoppingToken);
                    if (queued > 0)
                    {
                        LogQueued(queued);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                LogFailed(exception.GetType().Name);
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(options.PollSeconds, 30, 3600)), timeProvider, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Geplande Gitea-synchronisatie staat uit.")]
    private partial void LogDisabled();

    [LoggerMessage(Level = LogLevel.Information, Message = "{Count} Gitea-synchronisaties toegevoegd aan de wachtrij.")]
    private partial void LogQueued(int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Gitea-synchronisatieplanning mislukt ({ExceptionType}).")]
    private partial void LogFailed(string exceptionType);
}
