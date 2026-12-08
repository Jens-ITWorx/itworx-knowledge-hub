using ItWorx.KnowledgeHub.Application.Ingestion;
using ItWorx.KnowledgeHub.Application.Platform;
using ItWorx.KnowledgeHub.Domain.Platform;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Npgsql;

namespace ItWorx.KnowledgeHub.Infrastructure.Platform;

public sealed class PlatformSettingsRepository(
    KnowledgeHubDbContext db,
    IConfiguration configuration,
    IOptions<IngestionProposalOptions> ingestionOptions) : IPlatformSettingsRepository
{
    public Task<PlatformSettings?> FindPersistedAsync(CancellationToken cancellationToken) =>
        db.PlatformSettings.SingleOrDefaultAsync(settings => settings.Id == PlatformSettings.SingletonId, cancellationToken);

    public async Task<PlatformSettingsSnapshot> GetEffectiveAsync(CancellationToken cancellationToken)
    {
        var persisted = await db.PlatformSettings.AsNoTracking()
            .SingleOrDefaultAsync(settings => settings.Id == PlatformSettings.SingletonId, cancellationToken);
        return persisted is null
            ? new PlatformSettingsSnapshot(GetBootstrapValues(), 0, IsDefault: true, UpdatedAt: null)
            : new PlatformSettingsSnapshot(persisted.ToValues(), persisted.Version, IsDefault: false, persisted.UpdatedAt);
    }

    public PlatformSettingsValues GetBootstrapValues()
    {
        var ingestion = ingestionOptions.Value;
        return new PlatformSettingsValues(
            configuration["KnowledgeHub:DisplayName"] ?? "ItWorx Knowledge Hub",
            configuration["KnowledgeHub:PrimaryLocale"] ?? "nl-BE",
            configuration["KnowledgeHub:TimeZone"] ?? "Europe/Brussels",
            new IngestionProposalPolicyValues(
                ingestion.Enabled,
                ingestion.MaximumSourceCount,
                ingestion.MaximumSourceBytes,
                ingestion.FailedRetryLimit),
            new BackupPolicyExpectationValues(
                configuration.GetValue<int?>("PlatformDefaults:BackupExpectedIntervalHours") ?? 24,
                configuration["PlatformDefaults:BackupScheduleDescription"] ?? "Extern beheerd",
                configuration.GetValue<int?>("PlatformDefaults:BackupDailyRetentionCount") ?? 7,
                configuration.GetValue<int?>("PlatformDefaults:BackupWeeklyRetentionCount") ?? 4,
                configuration.GetValue<int?>("PlatformDefaults:BackupMonthlyRetentionCount") ?? 6,
                configuration.GetValue<int?>("PlatformDefaults:ProtectedBackupCount") ?? 1,
                configuration.GetValue<int?>("PlatformDefaults:RestoreVerificationMaxAgeDays") ?? 90),
            new InventoryFreshnessPolicyValues(
                configuration.GetValue<int?>("PlatformDefaults:InventoryWarningAfterHours") ?? 24));
    }

    public void Add(PlatformSettings settings) => db.PlatformSettings.Add(settings);

    public async Task<bool> SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return false;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // A version-zero save races the singleton row's first insertion.
            db.ChangeTracker.Clear();
            return false;
        }
    }
}
