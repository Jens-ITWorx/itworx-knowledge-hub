namespace ItWorx.KnowledgeHub.Application.Migration;

/// <summary>
/// The narrow, import-rollback-only capability to permanently remove pages an import
/// job itself created — deliberately separate from <c>IPageRepository</c> (which has
/// no hard-delete method at all outside the unrelated, retention-gated trash-purge
/// path) so this destructive capability cannot be reached from any ordinary page
/// use case.
/// </summary>
public interface IPageRollbackRepository
{
    /// <summary>Removes every page in <paramref name="pageIds"/> that is still exactly
    /// at revision 1 and still attributed to <paramref name="importActorId"/> — i.e.
    /// never edited since the import created it. A page that has since been edited is
    /// left untouched. Returns (removed count, preserved count).</summary>
    Task<(int Removed, int Preserved)> RemoveUneditedImportedPagesAsync(
        IReadOnlyList<Guid> pageIds, Guid importActorId, CancellationToken cancellationToken);

    /// <summary>Removes attachment references created by the import that have no
    /// remaining usage (their owning page was itself removed above). Blob bytes are
    /// untouched — orphan blob cleanup follows the normal retention path.</summary>
    Task<int> RemoveOrphanedImportedAttachmentsAsync(IReadOnlyList<Guid> attachmentReferenceIds, CancellationToken cancellationToken);
}
