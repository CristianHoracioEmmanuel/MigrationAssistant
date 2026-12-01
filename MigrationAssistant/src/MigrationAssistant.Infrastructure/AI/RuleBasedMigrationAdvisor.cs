using MigrationAssistant.Application.Abstractions;
using MigrationAssistant.Domain.Analysis;

namespace MigrationAssistant.Infrastructure.AI;

// Deterministic fallback: the API remains useful without an LLM key.
public sealed class RuleBasedMigrationAdvisor : IMigrationAdvisor
{
    public Task<MigrationPlan> CreatePlanAsync(AnalysisReport report, CancellationToken ct)
    {
        var steps = new List<MigrationStep>();
        var order = 1;

        steps.Add(new MigrationStep(order++, "Establecer línea base",
            "Crear una rama de migración, restaurar dependencias y registrar el resultado actual de build y tests.",
            IssueSeverity.Medium, report.Projects.Select(p => p.RelativePath).ToArray(),
            "Ejecutar dotnet restore, dotnet build y la suite de tests antes de modificar el proyecto."));

        if (report.Issues.Any(i => i.Code == "NON_SDK_PROJECT"))
            steps.Add(new MigrationStep(order++, "Evaluar conversión SDK-style",
                "Convertir los archivos de proyecto antiguos a formato SDK-style, conservando referencias, recursos y condiciones.",
                IssueSeverity.High, report.Issues.Where(i => i.Code == "NON_SDK_PROJECT").Select(i => i.FilePath ?? "").Distinct().ToArray(),
                "Realizar la conversión en una rama aislada y comparar el resultado de compilación."));

        foreach (var issue in report.Issues.Where(i => i.Severity is IssueSeverity.Critical or IssueSeverity.High))
            steps.Add(new MigrationStep(order++, issue.Title, issue.Description,
                issue.Severity, issue.FilePath is null ? Array.Empty<string>() : new[] { issue.FilePath },
                issue.Recommendation));

        steps.Add(new MigrationStep(order, "Actualizar target framework y validar",
            $"Configurar el target framework objetivo ({report.RecommendedTargetFramework}) solo después de resolver incompatibilidades y revisar dependencias.",
            IssueSeverity.High, report.Projects.Select(p => p.RelativePath).ToArray(),
            "Actualizar TargetFramework, restaurar paquetes, compilar y ejecutar pruebas unitarias y de integración."));

        var risk = report.Issues.Any(i => i.Severity == IssueSeverity.Critical) ? "Crítico" :
            report.Issues.Any(i => i.Severity == IssueSeverity.High) ? "Alto" :
            report.Issues.Any(i => i.Severity == IssueSeverity.Medium) ? "Medio" : "Bajo";

        return Task.FromResult(new MigrationPlan(report.AnalysisId,
            report.DetectedFramework, report.RecommendedTargetFramework, steps, risk,
            "Este plan es una asistencia técnica basada en análisis estático. No garantiza compatibilidad ni reemplaza build, tests, revisión de seguridad y validación de un desarrollador."));
    }
}
