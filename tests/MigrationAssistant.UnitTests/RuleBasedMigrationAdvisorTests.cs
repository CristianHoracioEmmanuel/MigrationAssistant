using Xunit;
using MigrationAssistant.Domain.Analysis;
using MigrationAssistant.Infrastructure.AI;

namespace MigrationAssistant.UnitTests;

public sealed class RuleBasedMigrationAdvisorTests
{
    [Fact]
    public async Task Creates_plan_with_baseline_and_validation_steps()
    {
        var report = new AnalysisReport(Guid.NewGuid(), DateTimeOffset.UtcNow, "LegacyApp",
            ".NET Framework 4.8", "net10.0", 12, Array.Empty<ProjectFileInfo>(),
            new[] { new MigrationIssue("X", "Legacy API", "Needs replacement", IssueSeverity.High,
                IssueCategory.DeprecatedApi, "App.cs", 10, "System.Web", "Use ASP.NET Core middleware.") },
            "One issue found.");

        var plan = await new RuleBasedMigrationAdvisor().CreatePlanAsync(report, CancellationToken.None);

        Assert.Equal(report.AnalysisId, plan.AnalysisId);
        Assert.Equal("Alto", plan.OverallRisk);
        Assert.True(plan.Steps.Count >= 3);
        Assert.Contains(plan.Steps, s => s.Title == "Establecer línea base");
        Assert.Contains(plan.Steps, s => s.Title == "Actualizar target framework y validar");
    }
}
