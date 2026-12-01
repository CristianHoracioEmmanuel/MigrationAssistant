using MigrationAssistant.Domain.Analysis;

namespace MigrationAssistant.Application.Abstractions;

public interface IProjectAnalyzer
{
    Task<AnalysisReport> AnalyzeAsync(Stream archive, string fileName, CancellationToken cancellationToken);
}

public interface IAnalysisRepository
{
    Task SaveAsync(AnalysisReport report, CancellationToken cancellationToken);
    Task<AnalysisReport?> GetAsync(Guid id, CancellationToken cancellationToken);
}

public interface IMigrationAdvisor
{
    Task<MigrationPlan> CreatePlanAsync(AnalysisReport report, CancellationToken cancellationToken);
}
