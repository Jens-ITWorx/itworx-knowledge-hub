using System.Text.Json;
using ItWorx.KnowledgeHub.Domain.Infrastructure;

namespace ItWorx.KnowledgeHub.Application.Infrastructure.Validation;

public enum ManualOverrideValueKind
{
    Text,
    Enum
}

/// <summary>One overridable field, per <see cref="InfrastructureObjectKind"/>
/// (docs/adr/ADR-025-v2-r1-data-integrity-remediation.md, audit finding H3). This is
/// the single place the set of overridable fields is defined — the frontend fetches
/// it from <c>GET /api/v1/infrastructure/overrides/catalog</c> instead of keeping its
/// own separate hardcoded list, so the two can never independently drift apart.
/// </summary>
public sealed record ManualOverrideFieldDefinition(
    string FieldName,
    string DisplayLabel,
    ManualOverrideValueKind ValueKind,
    int MaxStringLength,
    IReadOnlyList<string>? AllowedEnumValues);

/// <summary>
/// Enforces that a <see cref="Domain.Infrastructure.ManualOverride"/> can only ever
/// carry a field name, JSON type and size this catalog explicitly allows for its
/// target's kind — never an arbitrary field name or unbounded JSON (audit finding
/// H3: "ManualOverride accepteert willekeurige velden en onbeperkte JSON").
/// </summary>
public sealed class ManualOverrideCatalog
{
    public const int MaxSerializedValueBytes = 4000;
    public const int MaxReasonLength = 2000;

    private static readonly IReadOnlyList<string> BooleanValues = ["true", "false"];

    // Matches InfrastructureService's own scalar fields exactly (InfrastructureEntities.cs)
    // — the only fields ServiceOverrideManager.tsx has ever offered a user, and the
    // only ones SetOverrideAsync (InfrastructureEndpoints.cs) has ever accepted, since
    // that endpoint hardcodes InfrastructureObjectKind.Service.
    private static readonly IReadOnlyList<ManualOverrideFieldDefinition> ServiceFields =
    [
        new("detectedName", "Gedetecteerde naam", ManualOverrideValueKind.Text, 300, null),
        new("runtimeKind", "Runtimecategorie", ManualOverrideValueKind.Text, 100, null),
        new("runtimeStatus", "Runtimestatus", ManualOverrideValueKind.Text, 100, null),
        new("imageReference", "Imagereferentie", ManualOverrideValueKind.Text, 2000, null),
        new("health", "Healthstatus", ManualOverrideValueKind.Enum, 0, Enum.GetNames<HealthState>()),
        new("confidence", "Confidence", ManualOverrideValueKind.Enum, 0, Enum.GetNames<FactConfidence>())
    ];

    // V2-R5 (docs/adr/ADR-029-v2-r5-final-hardening.md, brief Phase 6): every other
    // InfrastructureObjectKind was previously left an explicit, deliberately empty
    // catalog — an honest "no field is overridable yet," not silently unsupported
    // (see V2_EVIDENCE.md's V2-R1 section). Filled in now that a real need (correcting
    // an automatically-detected fact for any object kind, not only Service) exists.
    // Each list matches that entity's own scalar fields exactly
    // (InfrastructureEntities.cs), the same convention ServiceFields already
    // established — never an invented field that does not correspond to a real
    // detected fact. `IInfrastructureRepository.TargetExistsAsync` and
    // `SetManualOverrideUseCase` were already fully generic across every
    // `InfrastructureObjectKind`; only the catalog and a reachable endpoint were
    // missing.
    private static readonly IReadOnlyList<ManualOverrideFieldDefinition> HostFields =
    [
        new("hostname", "Hostnaam", ManualOverrideValueKind.Text, 300, null),
        new("operatingSystem", "Besturingssysteem", ManualOverrideValueKind.Text, 200, null),
        new("kernelVersion", "Kernelversie", ManualOverrideValueKind.Text, 200, null),
        new("architecture", "Architectuur", ManualOverrideValueKind.Text, 100, null)
    ];

    private static readonly IReadOnlyList<ManualOverrideFieldDefinition> ComponentFields =
    [
        new("name", "Naam", ManualOverrideValueKind.Text, 300, null),
        new("kind", "Soort", ManualOverrideValueKind.Text, 100, null),
        new("status", "Status", ManualOverrideValueKind.Text, 100, null),
        new("imageReference", "Imagereferentie", ManualOverrideValueKind.Text, 2000, null)
    ];

    private static readonly IReadOnlyList<ManualOverrideFieldDefinition> EndpointFields =
    [
        new("scheme", "Schema", ManualOverrideValueKind.Text, 20, null),
        new("host", "Host", ManualOverrideValueKind.Text, 300, null),
        new("url", "URL", ManualOverrideValueKind.Text, 2000, null),
        new("isPublic", "Publiek bereikbaar", ManualOverrideValueKind.Enum, 0, BooleanValues)
    ];

    private static readonly IReadOnlyList<ManualOverrideFieldDefinition> NetworkFields =
    [
        new("name", "Naam", ManualOverrideValueKind.Text, 300, null),
        new("driver", "Driver", ManualOverrideValueKind.Text, 100, null),
        new("scope", "Bereik", ManualOverrideValueKind.Text, 100, null),
        new("internal", "Alleen intern", ManualOverrideValueKind.Enum, 0, BooleanValues)
    ];

    private static readonly IReadOnlyList<ManualOverrideFieldDefinition> VolumeFields =
    [
        new("name", "Naam", ManualOverrideValueKind.Text, 300, null),
        new("mountPath", "Mountpad", ManualOverrideValueKind.Text, 1000, null),
        new("storageClass", "Opslagklasse", ManualOverrideValueKind.Text, 200, null),
        new("readOnly", "Alleen-lezen", ManualOverrideValueKind.Enum, 0, BooleanValues)
    ];

    private static readonly IReadOnlyList<ManualOverrideFieldDefinition> DatabaseFields =
    [
        new("name", "Naam", ManualOverrideValueKind.Text, 300, null),
        new("engine", "Database-engine", ManualOverrideValueKind.Text, 100, null),
        new("version", "Versie", ManualOverrideValueKind.Text, 100, null),
        new("host", "Host", ManualOverrideValueKind.Text, 300, null)
    ];

    private static readonly IReadOnlyList<ManualOverrideFieldDefinition> DeploymentFields =
    [
        new("repositoryUrl", "Repository-URL", ManualOverrideValueKind.Text, 2000, null),
        new("commit", "Commit", ManualOverrideValueKind.Text, 100, null),
        new("imageReference", "Imagereferentie", ManualOverrideValueKind.Text, 2000, null),
        new("imageDigest", "Image-digest", ManualOverrideValueKind.Text, 200, null)
    ];

    private static readonly IReadOnlyList<ManualOverrideFieldDefinition> BackupFields =
    [
        new("method", "Methode", ManualOverrideValueKind.Text, 200, null),
        new("schedule", "Schema", ManualOverrideValueKind.Text, 200, null),
        new("restoreTested", "Restore getest", ManualOverrideValueKind.Enum, 0, BooleanValues)
    ];

    private static readonly Dictionary<InfrastructureObjectKind, IReadOnlyList<ManualOverrideFieldDefinition>> Catalog =
        new()
        {
            [InfrastructureObjectKind.Service] = ServiceFields,
            [InfrastructureObjectKind.Host] = HostFields,
            [InfrastructureObjectKind.Component] = ComponentFields,
            [InfrastructureObjectKind.Endpoint] = EndpointFields,
            [InfrastructureObjectKind.Network] = NetworkFields,
            [InfrastructureObjectKind.Volume] = VolumeFields,
            [InfrastructureObjectKind.Database] = DatabaseFields,
            [InfrastructureObjectKind.Deployment] = DeploymentFields,
            [InfrastructureObjectKind.Backup] = BackupFields
        };

    public static IReadOnlyList<ManualOverrideFieldDefinition> FieldsFor(InfrastructureObjectKind targetKind) =>
        Catalog.TryGetValue(targetKind, out var fields) ? fields : [];

    /// <summary>Validates a proposed override against the catalog. Returns an empty
    /// list when valid.</summary>
    public static IReadOnlyList<string> Validate(
        InfrastructureObjectKind targetKind, string fieldName, JsonElement value, string? reason)
    {
        var errors = new List<string>();

        if (!string.IsNullOrEmpty(reason) && reason.Length > MaxReasonLength)
        {
            errors.Add($"Reden mag maximaal {MaxReasonLength} tekens bevatten.");
        }

        var definition = FieldsFor(targetKind).FirstOrDefault(field =>
            string.Equals(field.FieldName, fieldName, StringComparison.Ordinal));
        if (definition is null)
        {
            errors.Add($"Veld '{fieldName}' is niet overrideable voor dit objecttype.");
            return errors;
        }

        var rawText = value.GetRawText();
        if (System.Text.Encoding.UTF8.GetByteCount(rawText) > MaxSerializedValueBytes)
        {
            errors.Add($"Overridewaarde is groter dan de toegestane {MaxSerializedValueBytes} bytes.");
            return errors;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            errors.Add($"Overridewaarde voor '{definition.DisplayLabel}' moet een tekstwaarde zijn.");
            return errors;
        }

        var text = value.GetString() ?? string.Empty;

        switch (definition.ValueKind)
        {
            case ManualOverrideValueKind.Text:
                if (text.Length == 0)
                {
                    errors.Add($"Overridewaarde voor '{definition.DisplayLabel}' mag niet leeg zijn.");
                }
                else if (text.Length > definition.MaxStringLength)
                {
                    errors.Add($"Overridewaarde voor '{definition.DisplayLabel}' mag maximaal {definition.MaxStringLength} tekens bevatten.");
                }

                break;
            case ManualOverrideValueKind.Enum:
                if (definition.AllowedEnumValues is null
                    || !definition.AllowedEnumValues.Contains(text, StringComparer.Ordinal))
                {
                    errors.Add(
                        $"Overridewaarde voor '{definition.DisplayLabel}' moet een van de volgende zijn: {string.Join(", ", definition.AllowedEnumValues ?? [])}.");
                }

                break;
        }

        return errors;
    }
}
