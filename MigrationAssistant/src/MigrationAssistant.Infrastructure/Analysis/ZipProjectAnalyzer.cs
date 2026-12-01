using System.IO.Compression;
using System.Xml.Linq;
using MigrationAssistant.Application.Abstractions;
using MigrationAssistant.Domain.Analysis;

namespace MigrationAssistant.Infrastructure.Analysis;

public sealed class ZipProjectAnalyzer : IProjectAnalyzer
{
    private const long MaxArchiveBytes = 50 * 1024 * 1024;
    private const int MaxEntries = 3000;
    private const long MaxExpandedBytes = 200 * 1024 * 1024;

    public async Task<AnalysisReport> AnalyzeAsync(Stream archiveStream, string fileName, CancellationToken ct)
    {
        if (!fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Only .zip archives are accepted.");

        var temp = new MemoryStream();
        await archiveStream.CopyToAsync(temp, ct);
        if (temp.Length > MaxArchiveBytes) throw new ArgumentException("Archive exceeds 50 MB limit.");
        temp.Position = 0;

        using var archive = new ZipArchive(temp, ZipArchiveMode.Read, leaveOpen: false);
        if (archive.Entries.Count > MaxEntries) throw new ArgumentException("Archive contains too many entries.");

        long expanded = 0;
        foreach (var entry in archive.Entries)
        {
            expanded += entry.Length;
            if (expanded > MaxExpandedBytes) throw new ArgumentException("Expanded archive exceeds 200 MB limit.");
            var normalized = entry.FullName.Replace('\\', '/');
            if (Path.IsPathRooted(normalized) || normalized.Split('/').Any(p => p == ".."))
                throw new ArgumentException("Archive contains an unsafe path.");
        }

        var projectFiles = new List<ProjectFileInfo>();
        var issues = new List<MigrationIssue>();
        var filesScanned = 0;

        foreach (var entry in archive.Entries.Where(e => e.FullName.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)))
        {
            ct.ThrowIfCancellationRequested();
            await using var stream = entry.Open();
            var xml = await XDocument.LoadAsync(stream, LoadOptions.None, ct);
            var propertyGroups = xml.Descendants().Where(x => x.Name.LocalName == "PropertyGroup").ToList();
            var tfms = propertyGroups.SelectMany(g => g.Elements())
                .Where(x => x.Name.LocalName is "TargetFramework" or "TargetFrameworks")
                .SelectMany(x => (x.Value ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            var packages = xml.Descendants().Where(x => x.Name.LocalName == "PackageReference")
                .Select(x => new PackageReference(
                    (string?)x.Attribute("Include") ?? (string?)x.Attribute("Update") ?? "Unknown",
                    (string?)x.Attribute("Version") ?? (string?)x.Elements().FirstOrDefault(e => e.Name.LocalName == "Version") ?? "Unspecified",
                    null)).ToList();

            var isSdk = (string?)xml.Root?.Attribute("Sdk") is not null ||
                        xml.Descendants().Any(x => x.Name.LocalName == "Project" && x.Attribute("Sdk") is not null);
            var output = propertyGroups.SelectMany(g => g.Elements())
                .FirstOrDefault(x => x.Name.LocalName == "OutputType")?.Value;

            projectFiles.Add(new ProjectFileInfo(
                entry.FullName, Path.GetFileNameWithoutExtension(entry.Name),
                tfms.FirstOrDefault(), tfms, packages, isSdk, output));
        }

        foreach (var entry in archive.Entries)
        {
            ct.ThrowIfCancellationRequested();
            if (entry.Length == 0 || entry.Length > 2_000_000) continue;
            var ext = Path.GetExtension(entry.Name);
            if (ext is not (".cs" or ".config" or ".json" or ".csproj" or ".props" or ".targets")) continue;
            filesScanned++;
            if (entry.FullName.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)) continue;

            await using var stream = entry.Open();
            using var reader = new StreamReader(stream);
            var content = await reader.ReadToEndAsync(ct);
            ScanText(entry.FullName, content, issues);
        }

        foreach (var project in projectFiles)
        {
            var framework = project.TargetFramework ?? "No identificado";
            if (framework.Contains("net4", StringComparison.OrdinalIgnoreCase) ||
                framework.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            {
                issues.Add(new MigrationIssue("FRAMEWORK_LEGACY", "Framework antiguo detectado",
                    $"El proyecto {project.ProjectName} declara {framework}. Revisar la estrategia de migración a .NET moderno.",
                    IssueSeverity.High, IssueCategory.Framework, project.RelativePath, Recommendation:
                    "Evaluar migración incremental a SDK-style y seleccionar un Target Framework soportado."));
            }
            if (!project.IsSdkStyle)
                issues.Add(new MigrationIssue("NON_SDK_PROJECT", "Proyecto no SDK-style",
                    "El archivo no parece utilizar el formato SDK-style moderno.",
                    IssueSeverity.Medium, IssueCategory.Compatibility, project.RelativePath,
                    Recommendation: "Evaluar conversión a formato SDK-style antes de migrar el target framework."));
            foreach (var package in project.Packages.Where(p => p.Version == "Unspecified"))
                issues.Add(new MigrationIssue("PACKAGE_VERSION_MISSING", $"Versión no explícita: {package.Id}",
                    "La versión no está declarada directamente en PackageReference; podría heredarse de central package management.",
                    IssueSeverity.Info, IssueCategory.Package, project.RelativePath,
                    Recommendation: "Comprobar Directory.Packages.props y la versión efectiva restaurada."));
        }

        var detected = string.Join(", ", projectFiles.SelectMany(p => p.TargetFrameworks).Distinct());
        if (string.IsNullOrWhiteSpace(detected)) detected = "No identificado";
        var projectName = projectFiles.FirstOrDefault()?.ProjectName ?? Path.GetFileNameWithoutExtension(fileName);
        var recommendation = "net10.0 (LTS)";
        issues = issues.DistinctBy(i => (i.Code, i.FilePath, i.Title)).ToList();

        return new AnalysisReport(Guid.NewGuid(), DateTimeOffset.UtcNow, projectName, detected,
            recommendation, filesScanned, projectFiles, issues,
            $"Se analizaron {projectFiles.Count} proyectos y {filesScanned} archivos. Se detectaron {issues.Count} observaciones. El análisis es estático y requiere validación manual.");
    }

    private static void ScanText(string path, string content, List<MigrationIssue> issues)
    {
        var rules = new (string Token, string Code, string Title, string Description, IssueSeverity Severity, string Recommendation)[]
        {
            ("WebRequest.Create", "API_WEBREQUEST", "Uso de WebRequest", "WebRequest pertenece a una API heredada y puede requerir modernización.", IssueSeverity.Medium, "Evaluar HttpClient y su gestión mediante IHttpClientFactory."),
            ("BinaryFormatter", "API_BINARYFORMATTER", "BinaryFormatter detectado", "BinaryFormatter es inseguro y no debe utilizarse para serialización de datos no confiables.", IssueSeverity.Critical, "Eliminar BinaryFormatter y adoptar un serializador seguro como System.Text.Json."),
            ("ConfigurationManager", "API_CONFIGURATIONMANAGER", "ConfigurationManager detectado", "Puede indicar dependencia de configuración heredada.", IssueSeverity.Medium, "Evaluar Microsoft.Extensions.Configuration y configuración por proveedores."),
            ("System.Web", "API_SYSTEM_WEB", "Referencia a System.Web", "System.Web no forma parte de ASP.NET Core moderno.", IssueSeverity.High, "Identificar la funcionalidad utilizada y reemplazarla por middleware/servicios de ASP.NET Core."),
            ("Thread.Abort", "API_THREAD_ABORT", "Thread.Abort detectado", "Thread.Abort no está soportado en .NET moderno.", IssueSeverity.High, "Usar CancellationToken y cancelación cooperativa.")
        };

        foreach (var rule in rules)
        {
            var index = content.IndexOf(rule.Token, StringComparison.Ordinal);
            if (index < 0) continue;
            var line = content[..index].Count(c => c == '\n') + 1;
            issues.Add(new MigrationIssue(rule.Code, rule.Title, rule.Description, rule.Severity,
                IssueCategory.DeprecatedApi, path, line, rule.Token, rule.Recommendation));
        }
    }
}
