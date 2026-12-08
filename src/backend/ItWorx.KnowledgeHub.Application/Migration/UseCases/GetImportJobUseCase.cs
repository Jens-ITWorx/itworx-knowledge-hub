using ItWorx.KnowledgeHub.Domain.Migration;

namespace ItWorx.KnowledgeHub.Application.Migration.UseCases;

public sealed class GetImportJobUseCase(IImportRepository imports)
{
    public Task<ImportJob?> ExecuteAsync(Guid jobId, CancellationToken cancellationToken) =>
        imports.FindJobAsync(jobId, cancellationToken);
}
