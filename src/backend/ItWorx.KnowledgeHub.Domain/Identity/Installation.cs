namespace ItWorx.KnowledgeHub.Domain.Identity;

/// <summary>
/// Exactly one row exists. Represents system-wide bootstrap/configuration state. The
/// owner bootstrap flow (first-run setup) can complete exactly once; after that,
/// <see cref="SetupCompletedAt"/> is set and the setup endpoints become permanently
/// unavailable.
/// </summary>
public sealed class Installation
{
    /// <summary>Fixed singleton identity — there is exactly one installation row.</summary>
    public static readonly Guid SingletonId = new("00000000-0000-0000-0000-000000000001");

    private Installation(
        Guid id,
        Guid instanceId,
        string productVersion,
        string schemaVersion,
        string primaryLocale,
        string timeZone,
        DateTimeOffset? setupCompletedAt)
    {
        Id = id;
        InstanceId = instanceId;
        ProductVersion = productVersion;
        SchemaVersion = schemaVersion;
        PrimaryLocale = primaryLocale;
        TimeZone = timeZone;
        SetupCompletedAt = setupCompletedAt;
    }

    public Guid Id { get; private set; }

    public Guid InstanceId { get; private set; }

    public string ProductVersion { get; private set; }

    public string SchemaVersion { get; private set; }

    public string PrimaryLocale { get; private set; }

    public string TimeZone { get; private set; }

    public DateTimeOffset? SetupCompletedAt { get; private set; }

    public bool IsSetupComplete => SetupCompletedAt is not null;

    public static Installation CreateUninitialized(
        string productVersion,
        string schemaVersion,
        string primaryLocale,
        string timeZone)
    {
        return new Installation(
            SingletonId,
            Guid.NewGuid(),
            productVersion,
            schemaVersion,
            primaryLocale,
            timeZone,
            setupCompletedAt: null);
    }

    /// <summary>
    /// Marks first-run setup complete. Throws if setup has already completed, so a
    /// concurrent double-submit cannot silently succeed twice.
    /// </summary>
    public void CompleteSetup(DateTimeOffset completedAt)
    {
        if (IsSetupComplete)
        {
            throw new InvalidOperationException("Installation setup has already completed.");
        }

        SetupCompletedAt = completedAt;
    }
}
