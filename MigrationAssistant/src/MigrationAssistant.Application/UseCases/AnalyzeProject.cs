using MigrationAssistant.Application.Abstractions;
using MigrationAssistant.Domain.Analysis;

namespace MigrationAssistant.Application.UseCases;

public sealed class AnalyzeProject(IProjectAnalyzer analyzer, IAnalysisRepository repository)
{
    public async Task<AnalysisReport> ExecuteAsync(Stream archive, string fileName, CancellationToken ct)
    {
        var report = await analyzer.AnalyzeAsync(archive, fileName, ct);
        await repository.SaveAsync(report, ct);
        return report;
    }
}

public sealed class GetAnalysis(IAnalysisRepository repository)
{
    public Task<AnalysisReport?> ExecuteAsync(Guid id, CancellationToken ct) =>
        repository.GetAsync(id, ct);
}

public sealed class CreateMigrationPlan(IMigrationAdvisor advisor, IAnalysisRepository repository)
{
    public async Task<MigrationPlan?> ExecuteAsync(Guid id, CancellationToken ct)
    {
        var report = await repository.GetAsync(id, ct);
        return report is null ? null : await advisor.CreatePlanAsync(report, ct);
    }
}
