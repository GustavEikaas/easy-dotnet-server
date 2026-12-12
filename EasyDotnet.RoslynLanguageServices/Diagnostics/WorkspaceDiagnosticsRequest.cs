using System.Text.Json.Serialization;

namespace EasyDotnet.RoslynLanguageServices.Diagnostics;

/// <param name="TargetPath">A project file to limit diagnostics to; any other path (e.g. a solution) means the whole workspace.</param>
/// <param name="MinimumSeverity">The least severe diagnostics to include, e.g. <see cref="WorkspaceDiagnosticSeverity.Warning"/> returns errors and warnings.</param>
public sealed record WorkspaceDiagnosticsRequest(
    [property: JsonPropertyName("targetPath")] string? TargetPath,
    [property: JsonPropertyName("minimumSeverity")] WorkspaceDiagnosticSeverity MinimumSeverity = WorkspaceDiagnosticSeverity.Error);