using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItWorx.KnowledgeHub.Infrastructure.Identity;

public sealed class InstallationRepository(KnowledgeHubDbContext db, InstallationDefaults defaults)
    : IInstallationRepository
{
    public async Task<bool> IsSetupCompleteAsync(CancellationToken cancellationToken)
    {
        var installation = await EnsureInstallationAsync(cancellationToken);
        return installation.IsSetupComplete;
    }

    public async Task CompleteSetupAsync(DateTimeOffset completedAt, CancellationToken cancellationToken)
    {
        var installation = await EnsureInstallationAsync(cancellationToken);
        installation.CompleteSetup(completedAt);
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<Installation> EnsureInstallationAsync(CancellationToken cancellationToken)
    {
        var installation = await db.Installations
            .FirstOrDefaultAsync(row => row.Id == Installation.SingletonId, cancellationToken);

        if (installation is not null)
        {
            return installation;
        }

        installation = Installation.CreateUninitialized(
            defaults.ProductVersion,
            defaults.SchemaVersion,
            defaults.PrimaryLocale,
            defaults.TimeZone);

        db.Installations.Add(installation);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return installation;
        }
        catch (DbUpdateException)
        {
            // Another concurrent request created the singleton row first. Detach our
            // failed insert and read the row that won the race instead of surfacing a
            // spurious error to the caller.
            db.Entry(installation).State = EntityState.Detached;
            return await db.Installations
                .FirstAsync(row => row.Id == Installation.SingletonId, cancellationToken);
        }
    }
}
