using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Domain.Sources;

namespace ItWorx.KnowledgeHub.Application.Sources;

public interface IDataSourceRepository
{
    Task<IReadOnlyList<DataSource>> ListAsync(Guid workspaceId, Guid? afterId, int limit, CancellationToken cancellationToken);
    Task<DataSource?> FindAsync(Guid workspaceId, Guid id, CancellationToken cancellationToken);
    Task<DataSource?> FindByKeyAsync(Guid workspaceId, string sourceKey, CancellationToken cancellationToken);
    void Add(DataSource source);
    Task<bool> SaveAsync(AuditEventRecord? auditEvent, CancellationToken cancellationToken);
}
