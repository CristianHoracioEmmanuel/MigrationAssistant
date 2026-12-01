namespace MigrationAssistant.Domain.Analysis;

public enum IssueSeverity { Info, Low, Medium, High, Critical }
public enum IssueCategory { Framework, Package, DeprecatedApi, Configuration, Compatibility, Security, Unknown }

public sealed record MigrationIssue(
    string Code,
    string Title,
    string Description,
    IssueSeverity Severity,
    IssueCategory Category,
    string? FilePath = null,
    int? Line = null,
    string? Evidence = null,
    string? Recommendation = null);

public sealed record PackageReference(string Id, string Version, string? TargetFramework);
public sealed record ProjectFileInfo(
    string RelativePath,
    string ProjectName,
    string? TargetFramework,
    IReadOnlyList<string> TargetFrameworks,
    IReadOnlyList<PackageReference> Packages,
    bool IsSdkStyle,
    string? OutputType);

public sealed record AnalysisReport(
    Guid AnalysisId,
    DateTimeOffset CreatedAt,
    string ProjectName,
    string DetectedFramework,
    string RecommendedTargetFramework,
    int FilesScanned,
    IReadOnlyList<ProjectFileInfo> Projects,
    IReadOnlyList<MigrationIssue> Issues,
    string Summary);

public sealed record MigrationPlan(
    Guid AnalysisId,
    string SourceFramework,
    string TargetFramework,
    IReadOnlyList<MigrationStep> Steps,
    string OverallRisk,
    string Disclaimer);

public sealed record MigrationStep(
    int Order,
    string Title,
    string Description,
    IssueSeverity Risk,
    IReadOnlyList<string> AffectedFiles,
    string? SuggestedChange);
