# Guía de desarrollo — Migration Assistant

Esta guía explica cómo está dividido el sistema y qué conviene implementar después. El README principal está en inglés para presentar el proyecto en GitHub; esta guía está en español para estudiar y defender las decisiones técnicas.

## 1. Flujo de una petición

1. El cliente envía un ZIP a `POST /api/v1/projects/analyze`.
2. Minimal API valida que el archivo no esté vacío y no supere el límite HTTP.
3. `AnalyzeProject` ejecuta el caso de uso.
4. `IProjectAnalyzer` desacopla el caso de uso de la implementación concreta.
5. `ZipProjectAnalyzer` valida el contenedor, lee los `.csproj` y analiza archivos permitidos.
6. Se crea un `AnalysisReport` con hallazgos y evidencia.
7. `IAnalysisRepository` persiste el reporte.
8. La API devuelve `201 Created` con el identificador del análisis.

## 2. Por qué Clean Architecture

La regla de dependencia es que las capas externas conocen a las internas, pero el dominio no conoce PostgreSQL, ASP.NET Core ni el proveedor de IA.

- Domain contiene conceptos del negocio: `MigrationIssue`, `AnalysisReport`, `MigrationPlan`.
- Application contiene casos de uso y contratos: `AnalyzeProject`, `IProjectAnalyzer`, `IAnalysisRepository`.
- Infrastructure implementa los contratos: análisis ZIP, asesor determinístico y EF Core.
- Api recibe HTTP, configura dependencias y devuelve respuestas.

Esto permite reemplazar PostgreSQL por otro almacenamiento o el analizador por Roslyn sin reescribir los casos de uso.

## 3. Qué es una interfaz en este diseño

`IProjectAnalyzer` expresa lo que la aplicación necesita, no cómo se hace.

```csharp
public interface IProjectAnalyzer
{
    Task<AnalysisReport> AnalyzeAsync(
        Stream archive,
        string fileName,
        CancellationToken cancellationToken);
}
```

El caso de uso depende de la interfaz. La implementación `ZipProjectAnalyzer` vive en Infrastructure. Esta inversión facilita pruebas con mocks o fakes.

## 4. Qué hace el analizador actual

- Abre el ZIP en memoria.
- Controla cantidad de entradas y tamaño expandido.
- Rechaza rutas absolutas y segmentos `..`.
- Lee los XML `.csproj`.
- Extrae `TargetFramework`, `TargetFrameworks`, `PackageReference` y `OutputType`.
- Inspecciona archivos de texto seleccionados buscando patrones conocidos.
- Genera hallazgos con código, severidad, categoría, archivo, línea y recomendación.

No compila el proyecto ni resuelve símbolos. Por eso puede producir falsos positivos o no detectar usos indirectos.

## 5. Qué hace el asesor de migración

`RuleBasedMigrationAdvisor` no utiliza IA. Toma el reporte y genera una secuencia de pasos reproducible. Es intencional: primero debemos contar con una base determinística y testeable.

La futura versión con LLM debe recibir:
- Framework detectado.
- Framework objetivo elegido.
- Proyectos y paquetes.
- Hallazgos con evidencia.
- Restricciones del usuario.

Y debe devolver un objeto estructurado, validado contra un esquema. No debe inventar archivos, líneas, paquetes ni resultados de compilación.

## 6. Próxima evolución técnica

Orden recomendado:

1. Agregar muestras reales de proyectos .NET Framework, .NET Core y SDK-style.
2. Escribir pruebas del analizador antes de ampliar las reglas.
3. Integrar Roslyn para análisis sintáctico y semántico.
4. Integrar MSBuild para evaluar propiedades y condiciones reales.
5. Incorporar datos de compatibilidad de NuGet.
6. Agregar proveedor LLM detrás de una interfaz.
7. Introducir Microsoft Agent Framework para tareas con planificación, herramientas y múltiples pasos.
8. Agregar evaluaciones automáticas para medir precisión y regresiones.

## 7. Cómo explicar el proyecto en una entrevista

“Desarrollé una API REST en ASP.NET Core que analiza soluciones .NET empaquetadas en ZIP. La solución utiliza Clean Architecture para separar el dominio, los casos de uso, la infraestructura y la capa HTTP. El analizador inspecciona archivos de proyecto y código fuente para detectar señales de deuda de modernización, registra los hallazgos en PostgreSQL y genera un plan de migración priorizado. La primera versión prioriza reglas determinísticas y evidencia verificable; la evolución prevista incorpora Roslyn, evaluación MSBuild y un agente de IA para enriquecer las recomendaciones, manteniendo aprobación humana antes de modificar código.”

## 8. Comandos útiles

```bash
dotnet restore
dotnet build
dotnet test
dotnet run --project src/MigrationAssistant.Api
docker compose up -d
docker compose down
```
