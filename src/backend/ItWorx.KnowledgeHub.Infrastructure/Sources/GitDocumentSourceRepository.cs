using ItWorx.KnowledgeHub.Application.Sources;
using ItWorx.KnowledgeHub.Domain.Sources;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItWorx.KnowledgeHub.Infrastructure.Sources;

public sealed class GitDocumentSourceRepository(KnowledgeHubDbContext db) : IGitDocumentSourceRepository
{
    private static readonly GitDocumentLinkState[] IssueStates = [GitDocumentLinkState.Conflict, GitDocumentLinkState.AcceptSource];

    public async Task<IReadOnlyList<GitDocumentSource>> ListAsync(Guid workspaceId, CancellationToken cancellationToken) =>
        await db.GitDocumentSources.AsNoTracking()
            .Where(source => source.WorkspaceId == workspaceId)
            .OrderBy(source => source.Repository)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<GitDocumentSource>> ListEnabledAsync(CancellationToken cancellationToken) =>
        await db.GitDocumentSources.AsNoTracking().Where(source => source.Enabled).ToListAsync(cancellationToken);

    public Task<GitDocumentSource?> FindAsync(Guid workspaceId, Guid sourceId, CancellationToken cancellationToken) =>
        db.GitDocumentSources.SingleOrDefaultAsync(source => source.WorkspaceId == workspaceId && source.Id == sourceId, cancellationToken);

    /// <summary>Gitea repository names are case-insensitive; a workspace has only a handful
    /// of sources, so the comparison happens in memory.</summary>
    public async Task<bool> RepositoryExistsAsync(Guid workspaceId, string repository, CancellationToken cancellationToken) =>
        (await db.GitDocumentSources.AsNoTracking()
            .Where(source => source.WorkspaceId == workspaceId)
            .Select(source => source.Repository)
            .ToListAsync(cancellationToken))
        .Contains(repository, StringComparer.OrdinalIgnoreCase);

    public void Add(GitDocumentSource source) => db.GitDocumentSources.Add(source);

    public Task<List<GitDocumentLink>> GetLinksAsync(Guid sourceId, CancellationToken cancellationToken) =>
        db.GitDocumentLinks.Where(link => link.SourceId == sourceId).ToListAsync(cancellationToken);

    public Task<GitDocumentLink?> FindLinkAsync(Guid sourceId, Guid pageId, CancellationToken cancellationToken) =>
        db.GitDocumentLinks.SingleOrDefaultAsync(link => link.SourceId == sourceId && link.PageId == pageId, cancellationToken);

    public Task<GitPageOrigin?> FindOriginAsync(Guid pageId, CancellationToken cancellationToken) =>
        (from link in db.GitDocumentLinks.AsNoTracking()
         join source in db.GitDocumentSources.AsNoTracking() on link.SourceId equals source.Id
         where link.PageId == pageId && link.State != GitDocumentLinkState.Removed
         select new GitPageOrigin(source.Id, source.Repository, link.Path, link.CommitSha, link.State))
        .FirstOrDefaultAsync(cancellationToken);

    public void AddLink(GitDocumentLink link) => db.GitDocumentLinks.Add(link);

    public void RemoveLink(GitDocumentLink link) => db.GitDocumentLinks.Remove(link);

    public async Task<IReadOnlyList<GitDocumentIssue>> ListIssuesAsync(Guid sourceId, CancellationToken cancellationToken) =>
        await (from link in db.GitDocumentLinks.AsNoTracking()
               join page in db.Pages.AsNoTracking() on link.PageId equals page.Id
               where link.SourceId == sourceId && IssueStates.Contains(link.State)
               orderby link.Path
               select new GitDocumentIssue(page.Id, page.TitleValue, link.Path, link.State, link.UpdatedAt))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, int>> CountIssuesAsync(IReadOnlyCollection<Guid> sourceIds, CancellationToken cancellationToken) =>
        await db.GitDocumentLinks.AsNoTracking()
            .Where(link => sourceIds.Contains(link.SourceId) && IssueStates.Contains(link.State))
            .GroupBy(link => link.SourceId)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.Key, item => item.Count, cancellationToken);

    public async Task<bool> SaveAsync(CancellationToken cancellationToken)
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
    }
}
