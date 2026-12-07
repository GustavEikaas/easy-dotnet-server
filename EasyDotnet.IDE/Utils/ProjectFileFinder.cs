using EasyDotnet.BuildServer.Contracts;

namespace EasyDotnet.IDE.Utils;

public static class ProjectFileFinder
{
  public static IEnumerable<string> EnumerateProjectFiles(string rootDir, int maxDepth = 3) =>
      Directory
          .EnumerateFiles(rootDir, "*.*proj", new EnumerationOptions
          {
            MaxRecursionDepth = maxDepth,
            RecurseSubdirectories = true,
            MatchCasing = MatchCasing.CaseInsensitive,
          })
          .Where(DotnetFileTypes.IsAnyProjectFile);

  /// <summary>
  /// Walks parent directories from <paramref name="filePath"/> up to <paramref name="rootDir"/>,
  /// returning the closest matching .NET project file (.csproj or .fsproj), or null if none exists.
  /// </summary>
  public static string? FindEnclosingProjectFile(string filePath, string rootDir)
  {
    var preferredExtension = DotnetFileTypes.IsFsSourceFile(filePath)
        ? DotnetFileTypes.FsProjectExtension
        : DotnetFileTypes.IsCsSourceFile(filePath)
            ? DotnetFileTypes.CsProjectExtension
            : null;

    var dir = Path.GetDirectoryName(filePath);
    while (dir is not null)
    {
      var candidates = Directory
          .EnumerateFiles(dir, "*.*proj", new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive })
          .Where(DotnetFileTypes.IsAnyProjectFile)
          .ToList();

      if (candidates.Count > 0)
      {
        return (preferredExtension is not null
            ? candidates.FirstOrDefault(p => string.Equals(Path.GetExtension(p), preferredExtension, StringComparison.OrdinalIgnoreCase))
            : null) ?? candidates[0];
      }

      if (string.Equals(dir, rootDir, StringComparison.OrdinalIgnoreCase))
      {
        break;
      }

      dir = Path.GetDirectoryName(dir);
    }

    return null;
  }
}
