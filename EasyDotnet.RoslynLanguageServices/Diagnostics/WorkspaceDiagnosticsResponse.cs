using System.Text.Json.Serialization;

namespace EasyDotnet.RoslynLanguageServices.Diagnostics;

/// <param name="ProjectCount">The number of workspace projects the target matched, one per target framework.</param>
/// <param name="Diagnostics">The diagnostics of every project that compiled.</param>
/// <param name="FailedProjects">The projects whose compilation threw, so their diagnostics are missing.</param>
public sealed record WorkspaceDiagnosticsResponse(
    [property: JsonPropertyName("projectCount")] int ProjectCount,
    [property: JsonPropertyName("diagnostics")] IReadOnlyList<WorkspaceDiagnostic> Diagnostics,
    [property: JsonPropertyName("failedProjects")] IReadOnlyList<string> FailedProjects);

public sealed record WorkspaceDiagnostic(
    [property: JsonPropertyName("filePath")] string FilePath,
    [property: JsonPropertyName("range")] WorkspaceDiagnosticRange Range,
    [property: JsonPropertyName("severity")] WorkspaceDiagnosticSeverity Severity,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("project")] string Project);

public sealed record WorkspaceDiagnosticRange(
    [property: JsonPropertyName("start")] WorkspaceDiagnosticPosition Start,
    [property: JsonPropertyName("end")] WorkspaceDiagnosticPosition End);

public sealed record WorkspaceDiagnosticPosition(
    [property: JsonPropertyName("line")] int Line,
    [property: JsonPropertyName("character")] int Character);