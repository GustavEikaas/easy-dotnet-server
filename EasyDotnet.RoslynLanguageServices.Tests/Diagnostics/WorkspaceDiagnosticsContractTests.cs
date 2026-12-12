using System.Text.Json;
using EasyDotnet.RoslynLanguageServices.Diagnostics;

namespace EasyDotnet.RoslynLanguageServices.Tests.Diagnostics;

// Roslyn (de)serializes extension messages with JsonSerializer's default options, so the
// camelCase wire names rely entirely on [JsonPropertyName] on every DTO property.
public sealed class WorkspaceDiagnosticsContractTests
{
  [Test]
  public async Task Request_DeserializesFromCamelCase()
  {
    var request = JsonSerializer.Deserialize<WorkspaceDiagnosticsRequest>("""{"targetPath":"/src/App/App.csproj","minimumSeverity":3}""");

    await Assert.That(request).IsEqualTo(new WorkspaceDiagnosticsRequest("/src/App/App.csproj", WorkspaceDiagnosticSeverity.Information));
  }

  [Test]
  public async Task Request_WithoutMinimumSeverity_DefaultsToErrors()
  {
    var request = JsonSerializer.Deserialize<WorkspaceDiagnosticsRequest>("""{"targetPath":"/src/App/App.csproj"}""");

    await Assert.That(request!.MinimumSeverity).IsEqualTo(WorkspaceDiagnosticSeverity.Error);
  }

  [Test]
  public async Task Response_SerializesToCamelCase()
  {
    var response = new WorkspaceDiagnosticsResponse(1, [
      new WorkspaceDiagnostic(
        "/src/App/Broken.cs",
        new WorkspaceDiagnosticRange(new WorkspaceDiagnosticPosition(3, 22), new WorkspaceDiagnosticPosition(3, 29)),
        WorkspaceDiagnosticSeverity.Error,
        "message",
        "CS0103",
        "roslyn",
        "Compiler",
        "App")
    ], ["Lib"]);

    var json = JsonSerializer.Serialize(response);

    await Assert.That(json).IsEqualTo(
      """{"projectCount":1,"diagnostics":[{"filePath":"/src/App/Broken.cs","range":{"start":{"line":3,"character":22},"end":{"line":3,"character":29}},"severity":1,"message":"message","code":"CS0103","source":"roslyn","category":"Compiler","project":"App"}],"failedProjects":["Lib"]}""");
  }
}