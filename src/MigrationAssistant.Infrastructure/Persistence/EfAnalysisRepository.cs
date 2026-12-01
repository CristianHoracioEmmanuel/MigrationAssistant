using Microsoft.EntityFrameworkCore;
using MigrationAssistant.Application.Abstractions;
using MigrationAssistant.Domain.Analysis;

namespace MigrationAssistant.Infrastructure.Persistence;

public sealed class EfAnalysisRepository(AnalysisDbContext db) : IAnalysisRepository
{
    public async Task SaveAsync(AnalysisReport report, CancellationToken ct)
    {
        db.Analyses.Add(StoredAnalysis.From(report));
        await db.SaveChangesAsync(ct);
    }

    public async Task<AnalysisReport?> GetAsync(Guid id, CancellationToken ct)
    {
        var entity = await db.Analyses.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        return entity?.ToReport();
    }
}
