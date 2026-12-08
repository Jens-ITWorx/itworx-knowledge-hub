using ItWorx.KnowledgeHub.Application.Operations.UseCases;

namespace ItWorx.KnowledgeHub.Api.BackgroundServices;

/// <summary>
/// Host loop for the internal backup planner (M10 L11). It only asks
/// <see cref="BackupScheduler"/> to queue the current interval's backup; deduplication,
/// authorization of the configured administrator and auditing live there, and the
/// backup itself runs through the existing durable job queue and its bounded retries.
/// Off by default (<c>KnowledgeHub:BackupSchedule:Enabled</c>).
/// </summary>
public sealed partial class BackupScheduleWorker(
    IServiceScopeFactory scopeFactory,
    BackupScheduleOptions options,
    TimeProvider timeProvider,
    ILogger<BackupScheduleWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled)
        {
            LogDisabled();
            return;
        }

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(15), timeProvider, stoppingToken);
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
                var scheduler = scope.ServiceProvider.GetRequiredService<BackupScheduler>();
                var result = await scheduler.RunDueAsync(timeProvider.GetUtcNow(), stoppingToken);
                if (result.Outcome is ScheduledBackupOutcome.Created)
                {
                    LogQueued(result.JobId);
                }
                else if (result.Outcome is not ScheduledBackupOutcome.AlreadyScheduled)
                {
                    LogNotQueued(result.Outcome.ToString(), result.State.ToString());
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
                await Task.Delay(TimeSpan.FromSeconds(options.PollSeconds), timeProvider, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Interne back-upplanning staat uit.")]
    private partial void LogDisabled();

    [LoggerMessage(Level = LogLevel.Information, Message = "Geplande back-uptaak {JobId} toegevoegd.")]
    private partial void LogQueued(Guid? jobId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Geplande back-up niet toegevoegd: {Outcome} ({State}).")]
    private partial void LogNotQueued(string outcome, string state);

    [LoggerMessage(Level = LogLevel.Error, Message = "Back-upplanning mislukt ({ExceptionType}).")]
    private partial void LogFailed(string exceptionType);
}
