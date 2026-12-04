# Migration Assistant

> An API-first .NET modernization assistant that inspects legacy .NET projects, identifies migration risks, and produces an actionable migration plan.

![.NET](https://img.shields.io/badge/.NET-10.0-512BD4)
![C#](https://img.shields.io/badge/C%23-13-239120)
![Architecture](https://img.shields.io/badge/Architecture-Clean%20Architecture-blue)
![Status](https://img.shields.io/badge/Status-Portfolio%20MVP-orange)

## Try the included legacy project

Use the files in [`samples/LegacySample`](samples/LegacySample) to run the same analysis and migration-planning workflow locally. From the repository root, complete [local setup](#6-run-locally), then start the API on a fixed port:

```powershell
dotnet run --project src/MigrationAssistant.Api --no-launch-profile -- --urls http://localhost:5000
```

In a second PowerShell window at the repository root:

```powershell
$api = 'http://localhost:5000'
$zip = Join-Path ([System.IO.Path]::GetTempPath()) ('legacy-sample-' + [guid]::NewGuid() + '.zip')
Compress-Archive -Path samples/LegacySample/* -DestinationPath $zip
try {
    $analysis = curl.exe --fail-with-body --silent --show-error -F "file=@$zip" "$api/api/v1/projects/analyze"
    if ($LASTEXITCODE -ne 0) { throw ($analysis -join "`n") }
    $report = $analysis | ConvertFrom-Json
    $report.issues | Format-Table code, filePath, line, evidence
    curl.exe --fail-with-body --silent --show-error -X POST "$api/api/v1/analyses/$($report.analysisId)/migration-plan"
    if ($LASTEXITCODE -ne 0) { throw "Could not generate the migration plan." }
} finally {
    Remove-Item -LiteralPath $zip
}
```

The first request uploads the sample and prints its findings. The second uses the returned analysis ID to generate an ordered migration plan.

## 1. Overview

Migration Assistant is a backend service designed to help developers understand the work involved in modernizing an existing .NET codebase.

A client uploads a ZIP archive containing one or more `.NET` projects. The API inspects project files and selected source/configuration files, identifies migration signals, persists the analysis, and creates a prioritized migration plan.

The project is intentionally **read-only**: it does not rewrite or overwrite the uploaded source code.

### Main capabilities in this version

- Accepts `.zip` project archives through an ASP.NET Core REST API.
- Applies upload size, entry-count, expanded-size, and archive-path checks.
- Reads `.csproj` files and extracts target frameworks and package references.
- Detects a small, explicit set of legacy API patterns.
- Flags non-SDK-style project files and package references without a local version.
- Produces a deterministic migration plan with risk levels.
- Persists analysis reports as JSONB in PostgreSQL.
- Exposes OpenAPI and health-check endpoints.
- Includes a unit test for migration-plan generation.

> **Important:** this is a portfolio MVP and a starting point for a production-grade modernization platform. Static pattern detection is not a complete compatibility assessment. Package support, API compatibility, buildability, runtime behavior, and security must be validated separately.

## 2. Why this project?

Legacy modernization is rarely just changing `<TargetFramework>`. A real migration can involve:

1. Understanding the current framework and project format.
2. Identifying dependencies and unsupported packages.
3. Finding APIs that have no direct replacement.
4. Replacing configuration, hosting, serialization, and networking patterns.
5. Updating tests and build pipelines.
6. Validating behavior and performance after the change.

This project turns the initial discovery phase into a repeatable API workflow and creates a foundation for AI-assisted recommendations.

## 3. Architecture

The solution follows Clean Architecture and dependency inversion.

```text
                   HTTP Client
                       |
                       v
             MigrationAssistant.Api
             - REST endpoints
             - validation
             - OpenAPI
                       |
                       v
          MigrationAssistant.Application
          - use cases
          - service abstractions
                       |
             +---------+---------+
             |                   |
             v                   v
 MigrationAssistant.Domain   MigrationAssistant.Infrastructure
 - analysis models           - ZIP/project analyzer
 - issues and severity       - migration advisor
 - migration plan            - EF Core repository
                             - PostgreSQL persistence
```

### Projects

| Project | Responsibility |
|---|---|
| `MigrationAssistant.Api` | HTTP boundary, dependency injection, OpenAPI and health checks |
| `MigrationAssistant.Application` | Use cases and ports/interfaces |
| `MigrationAssistant.Domain` | Core models and business concepts |
| `MigrationAssistant.Infrastructure` | ZIP inspection, static analysis and persistence |
| `MigrationAssistant.UnitTests` | Unit tests for application/domain behavior |

### Key design decisions

- **Domain does not depend on infrastructure.** The core analysis models remain independent of PostgreSQL, HTTP, and AI providers.
- **Application defines interfaces.** Infrastructure implements those interfaces.
- **The API is thin.** It validates transport concerns and delegates work to use cases.
- **Analysis is read-only.** The uploaded archive is inspected in memory and never extracted to an arbitrary filesystem path.
- **Deterministic checks come first.** Findings that can be verified with code are not delegated to an LLM.
- **AI should explain evidence, not invent it.** A future LLM layer should receive structured findings and return recommendations tied to those findings.

## 4. Technology stack

| Technology | Purpose |
|---|---|
| C# | Main language |
| .NET 10 LTS | Runtime and SDK target |
| ASP.NET Core Minimal APIs | REST API |
| Entity Framework Core 10 | Data access |
| PostgreSQL | Persistent analysis storage |
| Npgsql | PostgreSQL provider |
| OpenAPI | API contract |
| xUnit | Automated tests |
| Docker Compose | Local PostgreSQL environment |
| GitHub Actions (planned) | CI pipeline |

.NET 10 is selected as the current LTS target for this repository. Re-check Microsoft's support policy before upgrading the target framework or pinning production runtime versions.

## 5. Requirements

- .NET 10 SDK
- Docker Desktop or Docker Engine
- Git
- An IDE such as Visual Studio, Rider, or VS Code

Check the SDK:

```bash
dotnet --info
```

## 6. Run locally

### Step 1 — Clone

```bash
git clone https://github.com/CristianHoracioEmmanuel/MigrationAssistant.git
cd MigrationAssistant
```

### Step 2 — Start PostgreSQL

```bash
docker compose up -d
```

The compose file creates a local database:

- Database: `migrationassistant`
- User: `migrationassistant`
- Password: `local_dev_password_change_me`
- Port: `5432`

These credentials are for local development only. Never reuse them in a deployed environment.

### Step 3 — Configure the connection string

Use .NET User Secrets rather than committing credentials:

```bash
dotnet user-secrets init --project src/MigrationAssistant.Api
dotnet user-secrets set "ConnectionStrings:Postgres" "Host=localhost;Port=5432;Database=migrationassistant;Username=migrationassistant;Password=local_dev_password_change_me" --project src/MigrationAssistant.Api
```

### Step 4 — Create the database schema

The first version includes the EF Core model. Create and apply the initial migration:

```bash
dotnet tool install --global dotnet-ef
dotnet ef migrations add InitialCreate \
  --project src/MigrationAssistant.Infrastructure \
  --startup-project src/MigrationAssistant.Api \
  --output-dir Persistence/Migrations

dotnet ef database update \
  --project src/MigrationAssistant.Infrastructure \
  --startup-project src/MigrationAssistant.Api
```

If `dotnet-ef` is already installed, update it instead of installing it again.

### Step 5 — Restore, build, and test

```bash
dotnet restore
dotnet build
dotnet test
```

### Step 6 — Run the API

```bash
dotnet run --project src/MigrationAssistant.Api
```

The terminal prints the local HTTP/HTTPS addresses. The OpenAPI document is exposed at:

```text
/openapi/v1.json
```

Health check:

```text
/health
```

## 7. API reference

### Analyze a project

`POST /api/v1/projects/analyze`

Content type: `multipart/form-data`

Form field: `file`

The uploaded file must be a ZIP archive containing one or more `.csproj` files.

Example:

```bash
curl -X POST "http://localhost:5000/api/v1/projects/analyze" \
  -F "file=@./samples/LegacySample.zip"
```

Successful response: `201 Created`

The response includes:

- `analysisId`
- `createdAt`
- `projectName`
- `detectedFramework`
- `recommendedTargetFramework`
- `filesScanned`
- `projects`
- `issues`
- `summary`

### Retrieve an analysis

`GET /api/v1/analyses/{id}`

```bash
curl "http://localhost:5000/api/v1/analyses/YOUR_ANALYSIS_ID"
```

### Retrieve findings

`GET /api/v1/analyses/{id}/issues`

Returns the findings identified during static inspection.

### Generate a migration plan

`POST /api/v1/analyses/{id}/migration-plan`

```bash
curl -X POST "http://localhost:5000/api/v1/analyses/YOUR_ANALYSIS_ID/migration-plan"
```

The response contains ordered steps, risk labels, affected files, and suggested changes.

## 8. Example finding

A source file containing:

```csharp
var request = WebRequest.Create("https://example.com");
```

can produce a finding similar to:

```json
{
  "code": "API_WEBREQUEST",
  "title": "Uso de WebRequest",
  "description": "WebRequest pertenece a una API heredada y puede requerir modernización.",
  "severity": "Medium",
  "category": "DeprecatedApi",
  "filePath": "src/LegacyClient.cs",
  "line": 12,
  "evidence": "WebRequest.Create",
  "recommendation": "Evaluar HttpClient y su gestión mediante IHttpClientFactory."
}
```

This is a **pattern-based signal**, not proof that the whole application is incompatible. A production analyzer should use Roslyn semantic analysis and SDK/MSBuild evaluation to reduce false positives.

## 9. Current analysis rules

| Rule | Signal | Initial recommendation |
|---|---|---|
| `FRAMEWORK_LEGACY` | Legacy target framework | Assess a staged migration path |
| `NON_SDK_PROJECT` | Project does not appear SDK-style | Assess SDK-style conversion |
| `API_WEBREQUEST` | `WebRequest.Create` occurrence | Evaluate `HttpClient` |
| `API_BINARYFORMATTER` | `BinaryFormatter` occurrence | Replace unsafe serialization |
| `API_CONFIGURATIONMANAGER` | `ConfigurationManager` occurrence | Assess modern configuration providers |
| `API_SYSTEM_WEB` | `System.Web` occurrence | Map usage to ASP.NET Core equivalents |
| `API_THREAD_ABORT` | `Thread.Abort` occurrence | Use cooperative cancellation |
| `PACKAGE_VERSION_MISSING` | Version not directly declared | Check central package management |

The current rules are deliberately visible and easy to test. They are not a complete list of obsolete APIs.

## 10. Security considerations

This service processes source-code archives, which must be treated as untrusted input.

Implemented safeguards:

- ZIP-only upload.
- 50 MB compressed archive limit.
- Maximum number of ZIP entries.
- Maximum expanded archive size.
- Rejection of rooted paths and `..` path traversal entries.
- No automatic extraction to disk.
- No execution of uploaded code.
- No automatic source-code modification.

Additional controls required before production:

- Authentication and authorization.
- Per-user quotas and rate limiting.
- Malware scanning where appropriate.
- Request timeouts and cancellation.
- Isolated worker processes for expensive analysis.
- Retention and deletion policies.
- Audit logs.
- Secret management.
- Network egress restrictions.
- Avoid sending proprietary source code to an external AI provider without explicit authorization.

## 11. Testing strategy

The unit-test project currently verifies that the deterministic advisor creates an ordered plan and calculates the expected risk label.

Recommended next test layers:

1. **Domain tests:** severity ranking, issue identity, report invariants.
2. **Analyzer tests:** sample `.csproj` files, malformed XML, multi-target projects, legacy APIs, empty archives.
3. **Application tests:** use-case orchestration and repository failures.
4. **API integration tests:** upload validation, status codes, persistence, and retrieval.
5. **Security tests:** path traversal ZIP entries, ZIP bombs, oversized files, malformed archives.
6. **AI evaluation tests:** factuality, evidence grounding, consistency, cost, and latency.

## 12. Roadmap

### Phase 1 — Core analyzer
- [x] ASP.NET Core REST API foundation
- [x] Clean Architecture project separation
- [x] ZIP inspection and basic safety checks
- [x] `.csproj` metadata extraction
- [x] Initial static migration rules
- [x] PostgreSQL repository
- [x] Deterministic migration-plan generator
- [x] Initial unit test

### Phase 2 — Deeper .NET analysis
- [ ] Roslyn-based syntax and semantic analysis
- [ ] MSBuild project evaluation
- [ ] Central Package Management support
- [ ] NuGet vulnerability and compatibility checks
- [ ] Multi-target framework analysis
- [ ] ASP.NET Framework to ASP.NET Core migration signals
- [ ] Solution-level dependency graph

### Phase 3 — AI migration agent
- [ ] Provider abstraction (`IChatClient` / Microsoft.Extensions.AI)
- [ ] Microsoft Agent Framework orchestration
- [ ] Evidence-grounded recommendations
- [ ] Tool calls for reading project metadata and findings
- [ ] Structured JSON output and schema validation
- [ ] Human approval for proposed changes
- [ ] AI evaluation dataset and regression tests

### Phase 4 — Safe modernization workflow
- [ ] Generate patch files instead of editing originals
- [ ] Show unified diffs
- [ ] Approve/reject each suggested change
- [ ] Run `dotnet restore`, `dotnet build`, and tests in an isolated worker
- [ ] Compare before/after results
- [ ] Export Markdown and JSON reports

### Phase 5 — Production readiness
- [ ] Authentication and authorization
- [ ] Background jobs for large projects
- [ ] Object storage for uploaded archives (with retention controls)
- [ ] Observability and distributed tracing
- [ ] Rate limiting and quotas
- [ ] CI/CD and container deployment

## 13. Important engineering principles

### Static analysis before AI

A compiler, parser, package metadata, and deterministic rules should identify verifiable facts. The LLM should interpret findings and help plan work, not replace deterministic tools.

### Evidence-backed recommendations

Every recommendation should refer to a finding, source file, line, package, or project property. If the analyzer cannot establish evidence, the response should say that the item needs manual review.

### Human approval

The agent must not automatically change source code, upgrade packages, or run arbitrary project scripts. A future patch workflow should create diffs and require explicit approval.

### Reproducibility

Store analyzer version, rule-set version, model/provider details, prompt version, and timestamps with each report in future iterations. This makes analyses explainable and comparable.

## 14. Known limitations

- The initial analyzer uses text-pattern matching for selected APIs; it is not Roslyn semantic analysis.
- It does not compile or execute uploaded projects.
- It does not query NuGet feeds for package compatibility or vulnerabilities yet.
- It does not guarantee that `net10.0` is the correct target for every application. The target must be selected based on platform, dependencies, hosting, and support requirements.
- The migration advisor in this MVP is deterministic; the full LLM agent integration is a roadmap item.
- The initial API does not include authentication and is intended for local development.

## 15. Contributing

1. Fork the repository.
2. Create a feature branch.
3. Add or update tests.
4. Run `dotnet build` and `dotnet test`.
5. Open a pull request describing the motivation, design, and test evidence.

## 16. License

Choose a license before publishing the repository (MIT is a common choice for portfolio projects). Add the corresponding `LICENSE` file if you select it.

## 17. References

- [.NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core)
- [ASP.NET Core documentation](https://learn.microsoft.com/aspnet/core/)
- [Entity Framework Core](https://learn.microsoft.com/ef/core/)
- [Microsoft.Extensions.AI](https://learn.microsoft.com/dotnet/ai/microsoft-extensions-ai)
- [Microsoft Agent Framework](https://learn.microsoft.com/agent-framework/overview)
- [MSBuild and project evaluation](https://learn.microsoft.com/visualstudio/msbuild/)

---

**Built with C#, ASP.NET Core, PostgreSQL, and a focus on practical .NET modernization.**
