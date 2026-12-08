using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Application.Projects;

namespace ItWorx.KnowledgeHub.Application.Infrastructure.Validation;

/// <summary>
/// Centralized server-side validation for
/// <see cref="Domain.Infrastructure.EditorialProfile"/> writes
/// (docs/adr/ADR-025-v2-r1-data-integrity-remediation.md, audit finding H2).
/// Database column max-lengths (see
/// <c>EditorialKnowledgeConfigurations.EditorialProfileConfiguration</c>) remain
/// defense in depth — this is the primary validator, run *before* anything reaches
/// EF Core, so invalid input always comes back as a specific RFC 7807 422, never a
/// database exception. Kept as its own small class (not inlined into the use case) so
/// its every-field-and-boundary shape has one obvious place to extend when a new
/// editorial field is added.
/// </summary>
public sealed class EditorialProfileValidator(
    IWorkspaceMembershipRepository memberships, IProjectRepository projects)
{
    // English tokens, matching this codebase's established enum-as-string convention
    // (DocumentStatus, RunbookStatus, ...): the frontend's <select> options carry
    // these values and translate them to Dutch labels centrally via
    // statusLabels.ts — see V2_EVIDENCE.md's V2-R1 section for the chosen vocabulary.
    public static readonly IReadOnlyList<string> AllowedCategories =
        ["Infrastructure", "Networking", "Storage", "Security", "Monitoring", "Automation", "Knowledge", "Media", "Productivity", "Development", "Backup", "Other"];

    public static readonly IReadOnlyList<string> AllowedBackupStatuses =
        ["Unknown", "None", "Manual", "Automated", "AutomatedTested"];

    public const int DisplayNameMaxLength = 300;
    public const int SummaryMaxLength = 4000;
    public const int PurposeMaxLength = 4000;
    public const int UrlMaxLength = 2000;
    public const int LongTextMaxLength = 20000;
    public const int MaxTagCount = 25;
    public const int MaxTagLength = 64;

    public async Task<IReadOnlyList<string>> ValidateAsync(
        Guid workspaceId,
        string? displayName,
        string? summary,
        string? category,
        string? purpose,
        Guid? ownerId,
        Guid? projectId,
        string? repositoryUrl,
        string? liveUrl,
        string? backupStatus,
        string? monitoringUrl,
        string? maintenanceNotes,
        string? knownRisks,
        string? updateProcedure,
        string? rollbackProcedure,
        IReadOnlyList<string>? tags,
        CancellationToken cancellationToken)
    {
        var errors = new List<string>();

        AddLengthError(errors, displayName, "Menselijke naam", DisplayNameMaxLength);
        AddLengthError(errors, summary, "Samenvatting", SummaryMaxLength);
        AddLengthError(errors, purpose, "Doel", PurposeMaxLength);
        AddLengthError(errors, maintenanceNotes, "Onderhoudsnotities", LongTextMaxLength);
        AddLengthError(errors, knownRisks, "Bekende risico's", LongTextMaxLength);
        AddLengthError(errors, updateProcedure, "Updateprocedure", LongTextMaxLength);
        AddLengthError(errors, rollbackProcedure, "Rollbackprocedure", LongTextMaxLength);

        if (!string.IsNullOrWhiteSpace(category) && !AllowedCategories.Contains(category, StringComparer.Ordinal))
        {
            errors.Add($"Categorie moet een van de volgende zijn: {string.Join(", ", AllowedCategories)}.");
        }

        if (!string.IsNullOrWhiteSpace(backupStatus) && !AllowedBackupStatuses.Contains(backupStatus, StringComparer.Ordinal))
        {
            errors.Add($"Back-upstatus moet een van de volgende zijn: {string.Join(", ", AllowedBackupStatuses)}.");
        }

        AddIfNotNull(errors, SafeUrlValidator.Validate(repositoryUrl, "Repository-URL", UrlMaxLength));
        AddIfNotNull(errors, SafeUrlValidator.Validate(liveUrl, "Live-URL", UrlMaxLength));
        AddIfNotNull(errors, SafeUrlValidator.Validate(monitoringUrl, "Monitoring-URL", UrlMaxLength));

        ValidateTags(errors, tags);

        if (ownerId is { } owner)
        {
            var role = await memberships.GetRoleAsync(workspaceId, owner, cancellationToken);
            if (role is null)
            {
                errors.Add("Eigenaar is geen lid van deze workspace.");
            }
        }

        if (projectId is { } project)
        {
            var found = await projects.FindAsync(project, cancellationToken);
            if (found is null || found.WorkspaceId != workspaceId)
            {
                errors.Add("Gekoppeld project bestaat niet binnen deze workspace.");
            }
        }

        return errors;
    }

    private static void ValidateTags(List<string> errors, IReadOnlyList<string>? tags)
    {
        if (tags is null || tags.Count == 0)
        {
            return;
        }

        var trimmed = tags.Select(tag => tag.Trim()).Where(tag => tag.Length > 0).ToList();
        if (trimmed.Count > MaxTagCount)
        {
            errors.Add($"Maximaal {MaxTagCount} labels toegestaan.");
        }

        if (trimmed.Any(tag => tag.Length > MaxTagLength))
        {
            errors.Add($"Elk label mag maximaal {MaxTagLength} tekens bevatten.");
        }

        var duplicate = trimmed
            .GroupBy(tag => tag, StringComparer.OrdinalIgnoreCase)
            .Any(group => group.Count() > 1);
        if (duplicate)
        {
            errors.Add("Labels mogen niet dubbel voorkomen.");
        }
    }

    private static void AddLengthError(List<string> errors, string? value, string fieldLabel, int maxLength)
    {
        if (!string.IsNullOrEmpty(value) && value.Length > maxLength)
        {
            errors.Add($"{fieldLabel} mag maximaal {maxLength} tekens bevatten.");
        }
    }

    private static void AddIfNotNull(List<string> errors, string? error)
    {
        if (error is not null)
        {
            errors.Add(error);
        }
    }
}
