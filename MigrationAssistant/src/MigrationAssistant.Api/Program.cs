using Microsoft.EntityFrameworkCore;
using MigrationAssistant.Application.Abstractions;
using MigrationAssistant.Application.UseCases;
using MigrationAssistant.Infrastructure.AI;
using MigrationAssistant.Infrastructure.Analysis;
using MigrationAssistant.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddScoped<AnalyzeProject>();
builder.Services.AddScoped<GetAnalysis>();
builder.Services.AddScoped<CreateMigrationPlan>();
builder.Services.AddScoped<IProjectAnalyzer, ZipProjectAnalyzer>();
builder.Services.AddScoped<IMigrationAdvisor, RuleBasedMigrationAdvisor>();

var connectionString = builder.Configuration.GetConnectionString("Postgres");
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("ConnectionStrings:Postgres is required. Configure it using user-secrets or environment variables.");

builder.Services.AddDbContext<AnalysisDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddScoped<IAnalysisRepository, EfAnalysisRepository>();

builder.Services.AddHealthChecks().AddDbContextCheck<AnalysisDbContext>();

var app = builder.Build();
app.UseExceptionHandler();
app.MapOpenApi();
app.MapHealthChecks("/health");

app.MapPost("/api/v1/projects/analyze", async (
    IFormFile file, AnalyzeProject useCase, CancellationToken ct) =>
{
    if (file.Length == 0) return Results.BadRequest(new { error = "The uploaded file is empty." });
    if (file.Length > 50 * 1024 * 1024) return Results.BadRequest(new { error = "Maximum upload size is 50 MB." });

    await using var stream = file.OpenReadStream();
    try
    {
        var report = await useCase.ExecuteAsync(stream, file.FileName, ct);
        return Results.Created($"/api/v1/analyses/{report.AnalysisId}", report);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
})
.DisableAntiforgery()
.WithName("AnalyzeProject")
.WithSummary("Analyze a .NET project ZIP archive")
.Produces(201)
.Produces(400);

app.MapGet("/api/v1/analyses/{id:guid}", async (Guid id, GetAnalysis useCase, CancellationToken ct) =>
{
    var report = await useCase.ExecuteAsync(id, ct);
    return report is null ? Results.NotFound() : Results.Ok(report);
}).WithName("GetAnalysis");

app.MapGet("/api/v1/analyses/{id:guid}/issues", async (Guid id, GetAnalysis useCase, CancellationToken ct) =>
{
    var report = await useCase.ExecuteAsync(id, ct);
    return report is null ? Results.NotFound() : Results.Ok(report.Issues);
}).WithName("GetAnalysisIssues");

app.MapPost("/api/v1/analyses/{id:guid}/migration-plan", async (Guid id, CreateMigrationPlan useCase, CancellationToken ct) =>
{
    var plan = await useCase.ExecuteAsync(id, ct);
    return plan is null ? Results.NotFound() : Results.Ok(plan);
}).WithName("CreateMigrationPlan");

app.Run();

public partial class Program;
