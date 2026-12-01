using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MigrationAssistant.Domain.Analysis;

namespace MigrationAssistant.Infrastructure.Persistence;

public sealed class AnalysisDbContext(DbContextOptions<AnalysisDbContext> options) : DbContext(options)
{
    public DbSet<StoredAnalysis> Analyses => Set<StoredAnalysis>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<StoredAnalysis>(b =>
        {
            b.HasKey(x => x.Id);
            b.Property(x => x.ProjectName).HasMaxLength(300);
            b.Property(x => x.Payload).HasColumnType("jsonb");
            b.HasIndex(x => x.CreatedAt);
        });
    }
}

public sealed class StoredAnalysis
{
    public Guid Id { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string ProjectName { get; set; } = "";
    public string Payload { get; set; } = "{}";

    public static StoredAnalysis From(AnalysisReport report) => new()
    {
        Id = report.AnalysisId,
        CreatedAt = report.CreatedAt,
        ProjectName = report.ProjectName,
        Payload = JsonSerializer.Serialize(report)
    };

    public AnalysisReport ToReport() =>
        JsonSerializer.Deserialize<AnalysisReport>(Payload)
        ?? throw new InvalidOperationException("Could not deserialize stored analysis.");
}
