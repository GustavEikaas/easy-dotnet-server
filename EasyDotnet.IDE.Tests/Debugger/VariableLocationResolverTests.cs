using EasyDotnet.IDE.Dap;
using EasyDotnet.IDE.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace EasyDotnet.IDE.Tests.Debugger;

public sealed class VariableLocationResolverTests
{
  [Test]
  public async Task Resolve_ReturnsEmptyForFSharpFile()
  {
    var dir = CreateTempDir();
    try
    {
      var fsPath = Path.Combine(dir, "Program.fs");
      File.WriteAllText(fsPath, """
        let compute x =
            let numbers = [1; 2; 3]
            let opt = Some 42
            printfn "%A" numbers
            (numbers, opt, x)
        """);

      var resolver = new VariableLocationResolver();
      var locations = resolver.Resolve(fsPath, 4);

      await Assert.That(locations.Count).IsEqualTo(0);
    }
    finally
    {
      Directory.Delete(dir, recursive: true);
    }
  }

  [Test]
  public async Task Resolve_ReturnsLocationsForCSharpFile()
  {
    var dir = CreateTempDir();
    try
    {
      var csPath = Path.Combine(dir, "Program.cs");
      File.WriteAllText(csPath, """
        class Program
        {
          static void Run(int input)
          {
            var total = input + 1;
            System.Console.WriteLine(total);
          }
        }
        """);

      var resolver = new VariableLocationResolver();
      var locations = resolver.Resolve(csPath, 6);

      await Assert.That(locations.ContainsKey("input")).IsTrue();
      await Assert.That(locations.ContainsKey("total")).IsTrue();
      await Assert.That(locations["total"].Line).IsEqualTo(5);
    }
    finally
    {
      Directory.Delete(dir, recursive: true);
    }
  }

  [Test]
  public async Task RoslynService_AnalyzeAsync_ReturnsEmptyForFSharpFile()
  {
    var service = new RoslynService(NullLogger<RoslynService>.Instance);
    var result = await service.AnalyzeAsync("/nonexistent/FsApp/Program.fs", 10);

    await Assert.That(result.Count).IsEqualTo(0);
  }

  private static string CreateTempDir()
  {
    var path = Path.Combine(Path.GetTempPath(), $"easy-dotnet-vlr-{Guid.NewGuid():N}");
    Directory.CreateDirectory(path);
    return path;
  }
}
