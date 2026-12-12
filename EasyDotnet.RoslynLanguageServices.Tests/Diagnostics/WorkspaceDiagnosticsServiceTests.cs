using System.Collections.Immutable;
using EasyDotnet.RoslynLanguageServices.Diagnostics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace EasyDotnet.RoslynLanguageServices.Tests.Diagnostics;

public sealed class WorkspaceDiagnosticsServiceTests
{
  private const string BrokenSource = "namespace App;\npublic class Broken\n{\n  public int Value => Missing;\n}\n";
  private const string WarningSource = "namespace App;\npublic class Warn\n{\n  public void M() { int unused; }\n}\n";

  [Test]
  public async Task CompilerError_IsReportedWithLocation()
  {
    using var workspace = new AdhocWorkspace();
    var solution = AddProject(workspace.CurrentSolution, "App", "/src/App/App.csproj", ("/src/App/Broken.cs", BrokenSource));

    var response = await WorkspaceDiagnosticsService.GetDiagnosticsAsync(solution, null, WorkspaceDiagnosticSeverity.Error, CancellationToken.None);

    var diagnostic = await Assert.That(response.Diagnostics).HasSingleItem();
    await Assert.That(diagnostic!.Code).IsEqualTo("CS0103");
    await Assert.That(diagnostic.FilePath).IsEqualTo("/src/App/Broken.cs");
    await Assert.That(diagnostic.Severity).IsEqualTo(WorkspaceDiagnosticSeverity.Error);
    await Assert.That(diagnostic.Project).IsEqualTo("App");
    await Assert.That(diagnostic.Range.Start).IsEqualTo(new WorkspaceDiagnosticPosition(3, 22));
    await Assert.That(diagnostic.Range.End).IsEqualTo(new WorkspaceDiagnosticPosition(3, 29));
    await Assert.That(diagnostic.Message).Contains("'Missing'");
    await Assert.That(diagnostic.Category).IsEqualTo("Compiler");
    await Assert.That(response.ProjectCount).IsEqualTo(1);
  }

  [Test]
  public async Task DiagnosticWithoutSourceLocation_IsExcluded()
  {
    // A console app without Main reports CS5001 with Location.None
    using var workspace = new AdhocWorkspace();
    var solution = AddProject(workspace.CurrentSolution, "App", "/src/App/App.csproj", ("/src/App/Ok.cs", "namespace App;\npublic class Ok { }\n"));
    solution = UpdateCompilationOptions(solution, static options => options.WithOutputKind(OutputKind.ConsoleApplication));

    var response = await WorkspaceDiagnosticsService.GetDiagnosticsAsync(solution, null, WorkspaceDiagnosticSeverity.Warning, CancellationToken.None);

    await Assert.That(response.Diagnostics).IsEmpty();
  }

  [Test]
  public async Task Diagnostics_AreOrderedByFileThenPosition()
  {
    using var workspace = new AdhocWorkspace();
    const string twoErrors = "namespace App;\npublic class Broken\n{\n  public int B => MissingB;\n  public int A => MissingA;\n}\n";
    var solution = AddProject(workspace.CurrentSolution, "Lib", "/src/Lib/Lib.csproj", ("/src/Lib/Broken.cs", twoErrors));
    solution = AddProject(solution, "App", "/src/App/App.csproj", ("/src/App/Broken.cs", BrokenSource));

    var response = await WorkspaceDiagnosticsService.GetDiagnosticsAsync(solution, null, WorkspaceDiagnosticSeverity.Error, CancellationToken.None);

    var order = response.Diagnostics.Select(static d => $"{d.FilePath}:{d.Range.Start.Line}");
    await Assert.That(string.Join(", ", order)).IsEqualTo("/src/App/Broken.cs:3, /src/Lib/Broken.cs:3, /src/Lib/Broken.cs:4");
  }

  [Test]
  [Arguments(WorkspaceDiagnosticSeverity.Error, "CS0103:Error")]
  [Arguments(WorkspaceDiagnosticSeverity.Warning, "CS0103:Error, CS0219:Warning")]
  [Arguments(WorkspaceDiagnosticSeverity.Information, "CS0103:Error, CS0168:Information, CS0219:Warning")]
  [Arguments(WorkspaceDiagnosticSeverity.Hint, "CS0103:Error, CS0168:Information, CS0219:Warning, CS8019:Hint")]
  public async Task MinimumSeverity_IncludesThatSeverityAndAbove(WorkspaceDiagnosticSeverity minimumSeverity, string expected)
  {
    // One diagnostic per Roslyn severity: error, warning, warning raised to info, hidden unused using
    const string source = "using System.Text;\nnamespace App;\npublic class Mixed\n{\n  public int Value => Missing;\n  public void M() { int declared; int assigned = 1; }\n}\n";
    using var workspace = new AdhocWorkspace();
    var solution = AddProject(workspace.CurrentSolution, "App", "/src/App/App.csproj", ("/src/App/Mixed.cs", source));
    solution = UpdateCompilationOptions(solution, static options =>
        options.WithSpecificDiagnosticOptions([new("CS0168", ReportDiagnostic.Info), new("CS1591", ReportDiagnostic.Suppress)]));
    // The compiler reports unused usings (CS8019) only when it parses documentation comments,
    // which also enables missing-XML-comment warnings (CS1591, suppressed above)
    var projectId = solution.ProjectIds.Single();
    solution = solution.WithProjectParseOptions(projectId, solution.GetProject(projectId)!.ParseOptions!.WithDocumentationMode(DocumentationMode.Diagnose));

    var response = await WorkspaceDiagnosticsService.GetDiagnosticsAsync(solution, null, minimumSeverity, CancellationToken.None);

    var actual = response.Diagnostics.Select(static d => $"{d.Code}:{d.Severity}").Order(StringComparer.Ordinal);
    await Assert.That(string.Join(", ", actual)).IsEqualTo(expected);
  }

  [Test]
  public async Task PragmaSuppressedWarning_IsExcluded()
  {
    using var workspace = new AdhocWorkspace();
    var source = "#pragma warning disable CS0168\n" + WarningSource;
    var solution = AddProject(workspace.CurrentSolution, "App", "/src/App/App.csproj", ("/src/App/Warn.cs", source));
    // Compilations drop suppressed diagnostics unless asked to report them, which would leave the filter untested
    solution = UpdateCompilationOptions(solution, static options => options.WithReportSuppressedDiagnostics(true));

    var response = await WorkspaceDiagnosticsService.GetDiagnosticsAsync(solution, null, WorkspaceDiagnosticSeverity.Warning, CancellationToken.None);

    await Assert.That(response.Diagnostics).IsEmpty();
  }

  [Test]
  public async Task ProjectTarget_OnlyAnalyzesThatProject()
  {
    using var workspace = new AdhocWorkspace();
    var solution = AddProject(workspace.CurrentSolution, "App", "/src/App/App.csproj", ("/src/App/Broken.cs", BrokenSource));
    solution = AddProject(solution, "Lib", "/src/Lib/Lib.csproj", ("/src/Lib/Broken.cs", BrokenSource));

    var response = await WorkspaceDiagnosticsService.GetDiagnosticsAsync(solution, "/src/Lib/Lib.csproj", WorkspaceDiagnosticSeverity.Error, CancellationToken.None);

    var diagnostic = await Assert.That(response.Diagnostics).HasSingleItem();
    await Assert.That(diagnostic!.FilePath).IsEqualTo("/src/Lib/Broken.cs");
    await Assert.That(response.ProjectCount).IsEqualTo(1);
  }

  [Test]
  [Arguments(null)]
  [Arguments("/src/App.sln")]
  [Arguments("/src/App.slnx")]
  [Arguments("/src/App.slnf")]
  public async Task SolutionTarget_AnalyzesAllProjects(string? target)
  {
    using var workspace = new AdhocWorkspace();
    var solution = AddProject(workspace.CurrentSolution, "App", "/src/App/App.csproj", ("/src/App/Broken.cs", BrokenSource));
    solution = AddProject(solution, "Lib", "/src/Lib/Lib.csproj", ("/src/Lib/Broken.cs", BrokenSource));

    var response = await WorkspaceDiagnosticsService.GetDiagnosticsAsync(solution, target, WorkspaceDiagnosticSeverity.Error, CancellationToken.None);

    await Assert.That(response.Diagnostics.Select(static d => d.FilePath)).IsEquivalentTo(["/src/App/Broken.cs", "/src/Lib/Broken.cs"]);
    await Assert.That(response.ProjectCount).IsEqualTo(2);
  }

  [Test]
  [Arguments("/src/Other/Other.csproj")]
  [Arguments("/src/Fs/Fs.fsproj")] // Roslyn does not load F# projects
  [Arguments("/src/App")]
  public async Task TargetNotInWorkspace_ReportsNoProjects(string target)
  {
    using var workspace = new AdhocWorkspace();
    var solution = AddProject(workspace.CurrentSolution, "App", "/src/App/App.csproj", ("/src/App/Broken.cs", BrokenSource));

    var response = await WorkspaceDiagnosticsService.GetDiagnosticsAsync(solution, target, WorkspaceDiagnosticSeverity.Error, CancellationToken.None);

    await Assert.That(response.ProjectCount).IsEqualTo(0);
    await Assert.That(response.Diagnostics).IsEmpty();
  }

  [Test]
  public async Task MultiTargetedProject_ReportsSharedFileOnce()
  {
    using var workspace = new AdhocWorkspace();
    var solution = AddProject(workspace.CurrentSolution, "App(net8.0)", "/src/App/App.csproj", ("/src/App/Broken.cs", BrokenSource));
    solution = AddProject(solution, "App(net9.0)", "/src/App/App.csproj", ("/src/App/Broken.cs", BrokenSource));

    var response = await WorkspaceDiagnosticsService.GetDiagnosticsAsync(solution, "/src/App/App.csproj", WorkspaceDiagnosticSeverity.Error, CancellationToken.None);

    await Assert.That(response.Diagnostics).HasSingleItem();
    await Assert.That(response.ProjectCount).IsEqualTo(2);
  }

  [Test]
  public async Task SourceGeneratedFile_IsExcluded()
  {
    using var workspace = new AdhocWorkspace();
    var solution = AddProject(workspace.CurrentSolution, "App", "/src/App/App.csproj", ("/src/App/Broken.cs", BrokenSource));
    var projectId = solution.ProjectIds.Single();
    solution = solution.AddAnalyzerReference(projectId, new GeneratorReference(new BrokenCodeGenerator()));

    var response = await WorkspaceDiagnosticsService.GetDiagnosticsAsync(solution, null, WorkspaceDiagnosticSeverity.Error, CancellationToken.None);

    var diagnostic = await Assert.That(response.Diagnostics).HasSingleItem();
    await Assert.That(diagnostic!.FilePath).IsEqualTo("/src/App/Broken.cs");
  }

  [Test]
  public async Task FailingProject_IsReportedWithoutHidingOtherProjects()
  {
    using var workspace = new AdhocWorkspace();
    var solution = AddProject(workspace.CurrentSolution, "App", "/src/App/App.csproj", ("/src/App/Broken.cs", BrokenSource));
    solution = AddProject(solution, "Lib", "/src/Lib/Lib.csproj");
    solution = AddDocument(solution, "Lib", "/src/Lib/Unreadable.cs", new ThrowingLoader(() => new InvalidOperationException("Cannot read")));

    var response = await WorkspaceDiagnosticsService.GetDiagnosticsAsync(solution, null, WorkspaceDiagnosticSeverity.Error, CancellationToken.None);

    var diagnostic = await Assert.That(response.Diagnostics).HasSingleItem();
    await Assert.That(diagnostic!.Project).IsEqualTo("App");
    await Assert.That(response.FailedProjects).IsEquivalentTo(["Lib"]);
    await Assert.That(response.ProjectCount).IsEqualTo(2);
  }

  [Test]
  public async Task CancellationDuringCompilation_CancelsTheRequest()
  {
    using var cancellation = new CancellationTokenSource();
    using var workspace = new AdhocWorkspace();
    var solution = AddProject(workspace.CurrentSolution, "App", "/src/App/App.csproj");
    solution = AddDocument(solution, "App", "/src/App/Slow.cs", new ThrowingLoader(() =>
    {
      cancellation.Cancel();
      return new OperationCanceledException(cancellation.Token);
    }));

    await Assert.That(async () => await WorkspaceDiagnosticsService.GetDiagnosticsAsync(solution, null, WorkspaceDiagnosticSeverity.Error, cancellation.Token))
      .Throws<OperationCanceledException>();
  }

  private static Solution AddDocument(Solution solution, string projectName, string path, TextLoader loader)
  {
    var projectId = solution.Projects.Single(project => project.Name == projectName).Id;
    return solution.AddDocument(DocumentInfo.Create(DocumentId.CreateNewId(projectId), Path.GetFileName(path), loader: loader, filePath: path));
  }

  private static Solution AddProject(Solution solution, string name, string filePath, params (string Path, string Source)[] documents)
  {
    var projectId = ProjectId.CreateNewId();
    solution = solution.AddProject(ProjectInfo.Create(
        projectId,
        VersionStamp.Create(),
        name,
        name,
        LanguageNames.CSharp,
        filePath: filePath,
        compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary),
        parseOptions: CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview),
        metadataReferences: [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)]));

    foreach (var (path, source) in documents)
    {
      solution = solution.AddDocument(DocumentId.CreateNewId(projectId), Path.GetFileName(path), SourceText.From(source), filePath: path);
    }

    return solution;
  }

  private static Solution UpdateCompilationOptions(Solution solution, Func<CompilationOptions, CompilationOptions> update)
    => solution.Projects.Aggregate(solution, (current, project) =>
        current.WithProjectCompilationOptions(project.Id, update(project.CompilationOptions!)));

  private sealed class ThrowingLoader(Func<Exception> createException) : TextLoader
  {
    public override Task<TextAndVersion> LoadTextAndVersionAsync(LoadTextOptions options, CancellationToken cancellationToken)
      => Task.FromException<TextAndVersion>(createException());
  }

  private sealed class BrokenCodeGenerator : IIncrementalGenerator
  {
    public void Initialize(IncrementalGeneratorInitializationContext context)
      => context.RegisterPostInitializationOutput(static output =>
          output.AddSource("Generated.g.cs", "namespace App;\npublic class Generated\n{\n  public int Value => MissingInGenerated;\n}\n"));
  }

  private sealed class GeneratorReference(IIncrementalGenerator generator) : AnalyzerReference
  {
    public override string? FullPath => null;
    public override object Id => this;
    public override ImmutableArray<DiagnosticAnalyzer> GetAnalyzersForAllLanguages() => [];
    public override ImmutableArray<DiagnosticAnalyzer> GetAnalyzers(string language) => [];
    public override ImmutableArray<ISourceGenerator> GetGenerators(string language) => [generator.AsSourceGenerator()];
    public override ImmutableArray<ISourceGenerator> GetGeneratorsForAllLanguages() => [generator.AsSourceGenerator()];
  }
}