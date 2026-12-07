using EasyDotnet.IDE.Utils;

namespace EasyDotnet.IDE.Tests.Utils;

public sealed class ProjectFileFinderTests
{
  [Test]
  public async Task EnumerateProjectFiles_FindsCsprojAndFsprojOnly()
  {
    var root = CreateTempDir();
    try
    {
      var csproj = Path.Combine(root, "App", "App.csproj");
      var fsproj = Path.Combine(root, "FsApp", "FsApp.fsproj");
      var deepFsproj = Path.Combine(root, "a", "b", "c", "d", "TooDeep.fsproj");
      var ignored = Path.Combine(root, "Other", "Notes.txt");

      WriteEmptyFile(csproj);
      WriteEmptyFile(fsproj);
      WriteEmptyFile(deepFsproj);
      WriteEmptyFile(ignored);

      var found = ProjectFileFinder.EnumerateProjectFiles(root, maxDepth: 3).ToList();

      await Assert.That(found).Contains(csproj);
      await Assert.That(found).Contains(fsproj);
      await Assert.That(found.Count).IsEqualTo(2);
    }
    finally
    {
      Directory.Delete(root, recursive: true);
    }
  }

  [Test]
  public async Task FindEnclosingProjectFile_WalksUpToFsprojAndStopsAtRoot()
  {
    var outer = CreateTempDir();
    try
    {
      var outerProj = Path.Combine(outer, "Outer.fsproj");
      WriteEmptyFile(outerProj);

      var root = Path.Combine(outer, "workspace");
      var fsproj = Path.Combine(root, "FsApp", "FsApp.fsproj");
      var nestedFs = Path.Combine(root, "FsApp", "Domain", "Model.fs");
      var outsideFs = Path.Combine(root, "Standalone", "Script.fs");

      WriteEmptyFile(fsproj);
      WriteEmptyFile(nestedFs);
      WriteEmptyFile(outsideFs);

      var resolved = ProjectFileFinder.FindEnclosingProjectFile(nestedFs, root);
      var notFound = ProjectFileFinder.FindEnclosingProjectFile(outsideFs, root);

      await Assert.That(resolved).IsEqualTo(fsproj);
      await Assert.That(notFound).IsNull();
    }
    finally
    {
      Directory.Delete(outer, recursive: true);
    }
  }

  [Test]
  public async Task FindEnclosingProjectFile_PrefersMatchingLanguageProjectInSameDirectory()
  {
    var root = CreateTempDir();
    try
    {
      var csproj = Path.Combine(root, "Mixed.csproj");
      var fsproj = Path.Combine(root, "Mixed.fsproj");
      var csFile = Path.Combine(root, "Program.cs");
      var fsFile = Path.Combine(root, "Program.fs");

      WriteEmptyFile(csproj);
      WriteEmptyFile(fsproj);
      WriteEmptyFile(csFile);
      WriteEmptyFile(fsFile);

      await Assert.That(ProjectFileFinder.FindEnclosingProjectFile(fsFile, root)).IsEqualTo(fsproj);
      await Assert.That(ProjectFileFinder.FindEnclosingProjectFile(csFile, root)).IsEqualTo(csproj);
    }
    finally
    {
      Directory.Delete(root, recursive: true);
    }
  }

  private static string CreateTempDir()
  {
    var path = Path.Combine(Path.GetTempPath(), $"easy-dotnet-pff-{Guid.NewGuid():N}");
    Directory.CreateDirectory(path);
    return path;
  }

  private static void WriteEmptyFile(string path)
  {
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, "");
  }
}
