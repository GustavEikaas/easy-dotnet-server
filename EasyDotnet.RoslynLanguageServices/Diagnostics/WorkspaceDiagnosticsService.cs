using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;

namespace EasyDotnet.RoslynLanguageServices.Diagnostics;

public static class WorkspaceDiagnosticsService
{
  private static readonly StringComparison PathComparison = OperatingSystem.IsWindows()
      ? StringComparison.OrdinalIgnoreCase
      : StringComparison.Ordinal;

  private static readonly string[] SolutionExtensions = [".sln", ".slnx", ".slnf"];

  // Runs inside the Roslyn language server, and each compilation already binds in parallel,
  // so leave cores for completion, hover and the server's own diagnostics
  private static readonly int MaxParallelProjects = Math.Max(1, Environment.ProcessorCount / 2);

  public static async Task<WorkspaceDiagnosticsResponse> GetDiagnosticsAsync(
      Solution solution,
      string? targetPath,
      WorkspaceDiagnosticSeverity minimumSeverity,
      CancellationToken cancellationToken)
  {
    var projects = SelectProjects(solution, targetPath);
    var results = new ConcurrentBag<ProjectResult>();

    await Parallel.ForEachAsync(
        projects,
        new ParallelOptions { MaxDegreeOfParallelism = MaxParallelProjects, CancellationToken = cancellationToken },
        async (project, token) => results.Add(await TryGetProjectDiagnosticsAsync(project, minimumSeverity, token)));

    // Multi-targeted projects compile the same file once per target framework
    var diagnostics = results
        .SelectMany(static result => result.Diagnostics ?? [])
        .DistinctBy(static d => (d.FilePath, d.Range, d.Code, d.Message))
        .OrderBy(static d => d.FilePath, StringComparer.Ordinal)
        .ThenBy(static d => d.Range.Start.Line)
        .ThenBy(static d => d.Range.Start.Character)
        .ToList();

    var failedProjects = results
        .Where(static result => result.Diagnostics is null)
        .Select(static result => result.ProjectName)
        .Order(StringComparer.Ordinal)
        .ToList();

    return new WorkspaceDiagnosticsResponse(projects.Count, diagnostics, failedProjects);
  }

  private static List<Project> SelectProjects(Solution solution, string? targetPath)
  {
    var projects = solution.Projects.Where(static project => project.SupportsCompilation);

    if (string.IsNullOrWhiteSpace(targetPath) || IsSolutionFile(targetPath))
    {
      return [.. projects];
    }

    // Anything else is a project: one the workspace did not load (e.g. an .fsproj) matches nothing
    var fullTargetPath = Path.GetFullPath(targetPath);
    return [.. projects.Where(project =>
        project.FilePath is { Length: > 0 } projectPath &&
        string.Equals(Path.GetFullPath(projectPath), fullTargetPath, PathComparison))];
  }

  private static async Task<ProjectResult> TryGetProjectDiagnosticsAsync(
      Project project,
      WorkspaceDiagnosticSeverity minimumSeverity,
      CancellationToken cancellationToken)
  {
    try
    {
      var diagnostics = await GetProjectDiagnosticsAsync(project, minimumSeverity, cancellationToken);
      return new ProjectResult(project.Name, await GetProjectDiagnosticsAsync(project, minimumSeverity, cancellationToken));
    }
    catch (Exception) when (!cancellationToken.IsCancellationRequested)
    {
      // One broken project must not hide the diagnostics of the others
      return new ProjectResult(project.Name, null);
    }
  }

  private static async Task<List<WorkspaceDiagnostic>> GetProjectDiagnosticsAsync(
      Project project,
      WorkspaceDiagnosticSeverity minimumSeverity,
      CancellationToken cancellationToken)
  {
    var compilation = await project.GetCompilationAsync(cancellationToken);

    return compilation is null
      ? []
      : [.. compilation.GetDiagnostics(cancellationToken)
        .Where(diagnostic => IsReportable(diagnostic, project))
        .Select(diagnostic => ToWorkspaceDiagnostic(diagnostic, project.Name))
        .Where(diagnostic => diagnostic.Severity <= minimumSeverity)];
  }

  // Only diagnostics in the project's own files: source-generated files have virtual paths
  // that do not exist on disk, and diagnostics without a source location have no file at all
  private static bool IsReportable(Diagnostic diagnostic, Project project) =>
    !diagnostic.IsSuppressed &&
    project.GetDocument(diagnostic.Location.SourceTree) is { FilePath.Length: > 0 } and not SourceGeneratedDocument;

  private static WorkspaceDiagnostic ToWorkspaceDiagnostic(Diagnostic diagnostic, string projectName)
  {
    var lineSpan = diagnostic.Location.GetLineSpan();
    return new WorkspaceDiagnostic(
        FilePath: diagnostic.Location.SourceTree!.FilePath,
        Range: new WorkspaceDiagnosticRange(
            new WorkspaceDiagnosticPosition(lineSpan.StartLinePosition.Line, lineSpan.StartLinePosition.Character),
            new WorkspaceDiagnosticPosition(lineSpan.EndLinePosition.Line, lineSpan.EndLinePosition.Character)),
        Severity: ToSeverity(diagnostic.Severity),
        Message: diagnostic.GetMessage(),
        Code: diagnostic.Id,
        Source: "roslyn",
        Category: diagnostic.Descriptor.Category,
        Project: projectName);
  }

  // Hidden maps to Hint, as in Roslyn's own LSP diagnostics
  private static WorkspaceDiagnosticSeverity ToSeverity(DiagnosticSeverity severity) => severity switch
  {
    DiagnosticSeverity.Error => WorkspaceDiagnosticSeverity.Error,
    DiagnosticSeverity.Warning => WorkspaceDiagnosticSeverity.Warning,
    DiagnosticSeverity.Info => WorkspaceDiagnosticSeverity.Information,
    _ => WorkspaceDiagnosticSeverity.Hint,
  };

  private static bool IsSolutionFile(string path) =>
    SolutionExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

  // Diagnostics is null when the project failed to compile
  private sealed record ProjectResult(string ProjectName, List<WorkspaceDiagnostic>? Diagnostics);
}