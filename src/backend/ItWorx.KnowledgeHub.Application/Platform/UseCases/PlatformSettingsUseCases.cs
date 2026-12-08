using System.Text.RegularExpressions;
using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Domain.Platform;

namespace ItWorx.KnowledgeHub.Application.Platform.UseCases;

public sealed class GetPlatformSettingsUseCase(IPlatformSettingsReader settings)
{
    public Task<PlatformSettingsSnapshot> ExecuteAsync(CancellationToken cancellationToken) =>
        settings.GetEffectiveAsync(cancellationToken);
}

public sealed record UpdatePlatformSettingsCommand(
    int ExpectedVersion,
    Guid ActorId,
    string? CorrelationId,
    PlatformSettingsValues Values);

public enum UpdatePlatformSettingsStatus { Success, PreconditionFailed, ValidationFailed }

public sealed record UpdatePlatformSettingsResult(
    UpdatePlatformSettingsStatus Status,
    PlatformSettingsSnapshot? Snapshot,
    IReadOnlyList<string> Errors)
{
    public static UpdatePlatformSettingsResult Failure(UpdatePlatformSettingsStatus status, params string[] errors) =>
        new(status, null, errors);
}

/// <summary>Validates and persists versioned operator policy. Backup values are
/// expectations only because their scheduler and retention executor are external.</summary>
public sealed class UpdatePlatformSettingsUseCase(
    IPlatformSettingsRepository settings,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    private const long MaximumIntakeBytes = 104_857_600;
    private const int MaximumIntakeSources = 20;

    public async Task<UpdatePlatformSettingsResult> ExecuteAsync(
        UpdatePlatformSettingsCommand command,
        CancellationToken cancellationToken)
    {
        var errors = Validate(command.Values);
        if (errors.Count > 0)
        {
            return new(UpdatePlatformSettingsStatus.ValidationFailed, null, errors);
        }

        var current = await settings.FindPersistedAsync(cancellationToken);
        if (current is null)
        {
            if (command.ExpectedVersion != 0)
            {
                return UpdatePlatformSettingsResult.Failure(UpdatePlatformSettingsStatus.PreconditionFailed);
            }

            current = PlatformSettings.Create(command.Values, timeProvider.GetUtcNow());
            settings.Add(current);
        }
        else
        {
            if (current.Version != command.ExpectedVersion)
            {
                return UpdatePlatformSettingsResult.Failure(UpdatePlatformSettingsStatus.PreconditionFailed);
            }

            current.Replace(command.Values, timeProvider.GetUtcNow());
        }

        auditEvents.Add(new AuditEventRecord(
            AuditActorKind.User,
            command.ActorId,
            "web",
            "platform.settings.updated",
            "PlatformSettings",
            PlatformSettings.SingletonId.ToString(),
            "Operator platform settings updated.",
            command.CorrelationId,
            timeProvider.GetUtcNow()));

        if (!await settings.SaveChangesAsync(cancellationToken))
        {
            return UpdatePlatformSettingsResult.Failure(UpdatePlatformSettingsStatus.PreconditionFailed);
        }

        return new(
            UpdatePlatformSettingsStatus.Success,
            new PlatformSettingsSnapshot(current.ToValues(), current.Version, IsDefault: false, current.UpdatedAt),
            []);
    }

    private static List<string> Validate(PlatformSettingsValues? values)
    {
        var errors = new List<string>();
        if (values is null)
        {
            errors.Add("Platforminstellingen ontbreken.");
            return errors;
        }

        var displayName = values.DisplayName?.Trim();
        if (string.IsNullOrWhiteSpace(displayName) || displayName.Length > 100 || displayName.Any(char.IsControl))
        {
            errors.Add("De sitenaam moet 1 tot 100 tekens bevatten.");
        }
        if (values.PrimaryLocale is not "nl-BE") errors.Add("Alleen nl-BE is momenteel beschikbaar.");
        if (!IsKnownTimeZone(values.TimeZone)) errors.Add("De tijdzone moet een bekende IANA-tijdzone zijn.");

        if (values.IngestionProposals is null
            || values.IngestionProposals.MaximumSourceCount is < 1 or > MaximumIntakeSources
            || values.IngestionProposals.MaximumSourceBytes is < 1 or > MaximumIntakeBytes
            || values.IngestionProposals.FailedRetryLimit is < 1 or > 3)
        {
            errors.Add("De intake-instellingen overschrijden de vaste veiligheidslimieten.");
        }

        var backup = values.BackupPolicyExpectation;
        if (backup is null
            || backup.ExpectedIntervalHours is < 1 or > 8760
            || string.IsNullOrWhiteSpace(backup.ScheduleDescription)
            || backup.ScheduleDescription.Length > 200
            || backup.ScheduleDescription.Any(char.IsControl)
            || backup.DailyRetentionCount is < 1 or > 365
            || backup.WeeklyRetentionCount is < 1 or > 104
            || backup.MonthlyRetentionCount is < 1 or > 120
            || backup.ProtectedBackupCount is < 1 or > 100
            || backup.RestoreVerificationMaxAgeDays is < 1 or > 365)
        {
            errors.Add("De externe back-upverwachting bevat waarden buiten de toegestane grenzen.");
        }

        if (values.InventoryFreshnessPolicy is null || values.InventoryFreshnessPolicy.WarningAfterHours is < 1 or > 8760)
        {
            errors.Add("De inventariswaarschuwing moet tussen 1 en 8760 uur liggen.");
        }

        return errors;
    }

    private static bool IsKnownTimeZone(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 100 || !Regex.IsMatch(value, "^[A-Za-z0-9_+./-]+$", RegexOptions.CultureInvariant))
        {
            return false;
        }

        try
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(value);
            return true;
        }
        catch (TimeZoneNotFoundException)
        {
            return false;
        }
        catch (InvalidTimeZoneException)
        {
            return false;
        }
    }
}
