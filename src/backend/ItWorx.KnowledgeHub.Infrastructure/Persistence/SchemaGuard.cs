using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence;

/// <summary>Thrown when the connected database has already applied a migration this
/// running application build does not know about — the database schema is "ahead of"
/// the code (e.g. a rollback to an older image against a newer database, or a
/// mismatched deployment). Applying <c>MigrateAsync</c> blindly in this situation
/// risks silently operating against a schema shape the code was never tested
/// against (docs/23-deployment-unraid.md "Rollback": "Do not simply start an old
/// image against a newer schema unless the release documentation explicitly supports
/// it").</summary>
public sealed class SchemaDriftException(string message) : Exception(message);

/// <summary>
/// The startup gate for M7-A02 ("Startup refuses unsafe schema drift and applies
/// migrations through a controlled documented path"). Forward migration (an older
/// database catching up to a newer application) remains the normal, expected,
/// already-exercised path (six consecutive in-place upgrades proved this across
/// M1-M6) — this guard only refuses the *unsafe* direction: a database that is
/// already ahead of what this build's migration assembly knows about.
/// </summary>
public static class SchemaGuard
{
    public static async Task EnsureCompatibleAsync(DatabaseFacade database, CancellationToken cancellationToken)
    {
        var known = new HashSet<string>(database.GetMigrations(), StringComparer.Ordinal);

        // Returns an empty collection (not an exception) when the migrations-history
        // table does not exist yet — a brand-new database, where nothing can be
        // "ahead"; the normal MigrateAsync call that follows creates it.
        var applied = (await database.GetAppliedMigrationsAsync(cancellationToken)).ToList();

        var unknown = applied.Where(migration => !known.Contains(migration)).ToList();
        if (unknown.Count > 0)
        {
            throw new SchemaDriftException(
                "De database heeft al migratie(s) toegepast die deze applicatieversie niet kent: "
                + string.Join(", ", unknown)
                + ". Dit duidt op een database die verder is dan deze build (bijvoorbeeld een terugzetting naar een "
                + "oudere image-versie tegen een nieuwere database). De opstart wordt geweigerd om schade te "
                + "voorkomen — zie docs/23-deployment-unraid.md \"Rollback\".");
        }
    }
}
