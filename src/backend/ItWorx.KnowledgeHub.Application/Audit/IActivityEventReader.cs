namespace ItWorx.KnowledgeHub.Application.Audit;

public sealed record OperationalActivityPage(IReadOnlyList<AuditEventView> Items, long? NextCursor);

public interface IActivityEventReader
{
    Task<OperationalActivityPage> ListAsync(int limit, long? before, CancellationToken cancellationToken);
}
