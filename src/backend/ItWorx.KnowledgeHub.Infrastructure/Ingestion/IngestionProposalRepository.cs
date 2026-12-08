using System.Globalization;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Application.Ingestion;
using ItWorx.KnowledgeHub.Domain.Ingestion;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItWorx.KnowledgeHub.Infrastructure.Ingestion;

public sealed class IngestionProposalRepository(KnowledgeHubDbContext db) : IIngestionProposalRepository, IIngestionSourceRetentionRepository
{
    public async Task<IReadOnlyList<IngestionSourceRetentionCandidate>> FindExpiredProposalSourcesAsync(
        DateTimeOffset createdOnOrBefore, int batchSize, CancellationToken cancellationToken)
    {
        var limit = Math.Clamp(batchSize, 1, 100);
        return await (
            from proposal in db.IngestionProposals.AsNoTracking()
            from source in db.Set<IngestionProposalSource>().AsNoTracking()
            join usage in db.AttachmentUsages.AsNoTracking()
                on new { ProposalId = (Guid?)proposal.Id, source.AttachmentReferenceId }
                equals new { ProposalId = usage.IngestionProposalId, usage.AttachmentReferenceId }
            where proposal.Status != IngestionProposalStatus.Published
                && EF.Property<Guid>(source, "IngestionProposalId") == proposal.Id
                && usage.CreatedAt <= createdOnOrBefore
            orderby usage.CreatedAt, proposal.Id, source.Id
            select new IngestionSourceRetentionCandidate(proposal.Id, source.Id, source.AttachmentReferenceId, usage.CreatedAt))
            .Take(limit)
            .ToListAsync(cancellationToken);
    }
    public async Task<IngestionProposalPage> ListAsync(IngestionProposalQuery query, CancellationToken cancellationToken)
    {
        RequireWorkspace(query.WorkspaceId);
        var page = Math.Clamp(query.Page, 1, 10_000);
        var pageSize = Math.Clamp(query.PageSize ?? query.Limit, 1, 100);

        // These attributes are not yet persisted by the ingestion aggregate. Returning
        // no match is intentionally safer than pretending an unavailable attribute
        // matches every proposal.
        if (query.ProjectId is not null || !string.IsNullOrWhiteSpace(query.Risk))
        {
            return new IngestionProposalPage([], null, page, pageSize, 0);
        }

        IQueryable<IngestionProposal> proposals = Query(asNoTracking: true)
            .Where(proposal => proposal.WorkspaceId == query.WorkspaceId);

        if (query.Status is { } status)
        {
            proposals = proposals.Where(proposal => proposal.Status == status);
        }

        if (query.PrivateStatusSubmitterId is { } privateStatusSubmitterId)
        {
            proposals = proposals.Where(proposal =>
                (proposal.Status != IngestionProposalStatus.Received
                    && proposal.Status != IngestionProposalStatus.ChangesRequested)
                || proposal.SubmittedByUserId == privateStatusSubmitterId);
        }

        if (query.SubmitterId is { } submitterId)
        {
            proposals = proposals.Where(proposal => proposal.SubmittedByUserId == submitterId);
        }

        if (!string.IsNullOrWhiteSpace(query.DocumentType))
        {
            proposals = proposals.Where(proposal => proposal.Publication != null && proposal.Publication.DocumentType == query.DocumentType);
        }

        if (query.MinAgeDays is { } minAgeDays)
        {
            var createdOnOrBefore = DateTimeOffset.UtcNow.AddDays(-Math.Clamp(minAgeDays, 0, 3650));
            proposals = proposals.Where(proposal => proposal.Revisions.Min(revision => revision.OccurredAt) <= createdOnOrBefore);
        }

        var total = await proposals.LongCountAsync(cancellationToken);

        // Reviewers need newly submitted work at the front of numbered queue pages.
        // IDs are random UUIDs, so sorting by ID made recent proposals disappear
        // behind the first page once the queue grew past its page size. Keep ID as
        // a descending tie-breaker so proposals with the same timestamp are stable.
        IQueryable<IngestionProposal> ordered = proposals
            .OrderByDescending(proposal => proposal.Revisions.Min(revision => revision.OccurredAt))
            .ThenByDescending(proposal => proposal.Id);

        if (query.Cursor is { } cursor)
        {
            var cursorCreatedAt = await db.IngestionProposals.AsNoTracking()
                .Where(proposal => proposal.WorkspaceId == query.WorkspaceId && proposal.Id == cursor)
                .Select(proposal => (DateTimeOffset?)proposal.Revisions.Min(revision => revision.OccurredAt))
                .FirstOrDefaultAsync(cancellationToken);

            if (cursorCreatedAt is { } createdAt)
            {
                // The cursor is the last proposal ID from the prior page. Its first
                // immutable revision supplies the other half of the stable ordering
                // key without changing the public Guid cursor contract.
                proposals = proposals.Where(proposal =>
                    proposal.Revisions.Min(revision => revision.OccurredAt) < createdAt
                    || (proposal.Revisions.Min(revision => revision.OccurredAt) == createdAt
                        && proposal.Id.CompareTo(cursor) < 0));
                ordered = proposals
                    .OrderByDescending(proposal => proposal.Revisions.Min(revision => revision.OccurredAt))
                    .ThenByDescending(proposal => proposal.Id);
            }
            else
            {
                // An unknown, deleted or foreign-workspace cursor has no stable
                // ordering key. Returning no continuation rows avoids mixing the
                // old ID order with the current timestamp/ID order.
                return new IngestionProposalPage([], null, page, pageSize, total);
            }
        }
        else
        {
            ordered = ordered.Skip((page - 1) * pageSize);
        }

        var results = await ordered
            .Take(pageSize + 1)
            .ToListAsync(cancellationToken);
        var hasMore = results.Count > pageSize;
        var items = hasMore ? results.Take(pageSize).ToArray() : results.ToArray();
        return new IngestionProposalPage(items, hasMore ? items[^1].Id : null, page, pageSize, total);
    }

    public Task<IngestionProposal?> FindAsync(Guid workspaceId, Guid proposalId, CancellationToken cancellationToken)
    {
        RequireWorkspace(workspaceId);
        return Query().FirstOrDefaultAsync(
            proposal => proposal.WorkspaceId == workspaceId && proposal.Id == proposalId,
            cancellationToken);
    }

    public Task<IngestionProposal?> FindReadOnlyAsync(Guid workspaceId, Guid proposalId, CancellationToken cancellationToken)
    {
        RequireWorkspace(workspaceId);
        return Query(asNoTracking: true).FirstOrDefaultAsync(
            proposal => proposal.WorkspaceId == workspaceId && proposal.Id == proposalId,
            cancellationToken);
    }

    public Task<IngestionProposal?> FindByIdempotencyKeyAsync(Guid workspaceId, string idempotencyKey, CancellationToken cancellationToken)
    {
        RequireWorkspace(workspaceId);
        return Query().FirstOrDefaultAsync(
            proposal => proposal.WorkspaceId == workspaceId && proposal.IdempotencyKey == idempotencyKey,
            cancellationToken);
    }

    public async Task<string?> GetETagAsync(Guid workspaceId, Guid proposalId, CancellationToken cancellationToken)
    {
        RequireWorkspace(workspaceId);
        var xmin = await db.IngestionProposals.AsNoTracking()
            .Where(proposal => proposal.WorkspaceId == workspaceId && proposal.Id == proposalId)
            .Select(proposal => (uint?)EF.Property<uint>(proposal, "xmin"))
            .FirstOrDefaultAsync(cancellationToken);
        return xmin?.ToString(CultureInfo.InvariantCulture);
    }

    public async Task<IngestionProposal?> FindForUpdateAsync(
        Guid workspaceId,
        Guid proposalId,
        string expectedETag,
        CancellationToken cancellationToken)
    {
        RequireWorkspace(workspaceId);
        if (!uint.TryParse(expectedETag, NumberStyles.None, CultureInfo.InvariantCulture, out var expectedXmin))
        {
            return null;
        }

        var proposal = await Query().FirstOrDefaultAsync(
            row => row.WorkspaceId == workspaceId && row.Id == proposalId,
            cancellationToken);
        if (proposal is not null)
        {
            db.Entry(proposal).Property("xmin").OriginalValue = expectedXmin;
        }
        return proposal;
    }

    public void Add(IngestionProposal proposal) => db.IngestionProposals.Add(proposal);

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            db.ChangeTracker.Clear();
            var proposalId = ex.Entries.Count > 0 && ex.Entries[0].Entity is IngestionProposal proposal
                ? proposal.Id
                : Guid.Empty;
            throw new ConcurrencyConflictException(proposalId);
        }
    }

    private IQueryable<IngestionProposal> Query(bool asNoTracking = false)
    {
        IQueryable<IngestionProposal> proposals = db.IngestionProposals
            .Include(proposal => proposal.Revisions)
            .Include(proposal => proposal.Sources);
        return asNoTracking ? proposals.AsNoTracking() : proposals;
    }

    private static void RequireWorkspace(Guid workspaceId)
    {
        if (workspaceId == Guid.Empty)
        {
            throw new ArgumentException("Workspace is required.", nameof(workspaceId));
        }
    }
}
