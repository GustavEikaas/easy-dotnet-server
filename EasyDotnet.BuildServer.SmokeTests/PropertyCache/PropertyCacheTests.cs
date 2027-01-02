using System.Security.Cryptography;
using System.Text;
using EasyDotnet.BuildServer.Contracts;

namespace EasyDotnet.BuildServer.SmokeTests.PropertyCache;

public sealed class PropertyCacheTests
{
  public static IEnumerable<object[]> Targets() => PropertyCacheHarness.Targets();

  [Test]
  [MethodDataSource(nameof(Targets))]
  public async Task Cold_Call_Evaluates_And_Writes_Cache_File(string tfm, string exe, string[] leadingArgs)
  {
    _ = tfm;
    await using var h = await PropertyCacheHarness.StartAsync(exe, leadingArgs);
    var csproj = h.CreateSingleTfmProject();

    var results = await h.EvaluateAsync(csproj);
    await Assert.That(results).All(r => r.Error == null);

    var stats = await h.GetStatsAsync();
    await Assert.That(stats.Evaluations).IsEqualTo(1);
    await Assert.That(stats.MemoryHits).IsEqualTo(0);

    var files = Directory.GetFiles(h.CacheDir);
    await Assert.That(files).HasSingleItem();
    await Assert.That(files[0]).EndsWith(".props.json");
  }

  [Test]
  [MethodDataSource(nameof(Targets))]
  public async Task Second_Call_Hits_Memory(string tfm, string exe, string[] leadingArgs)
  {
    _ = tfm;
    await using var h = await PropertyCacheHarness.StartAsync(exe, leadingArgs);
    var csproj = h.CreateSingleTfmProject();

    var r1 = await h.EvaluateAsync(csproj);
    var r2 = await h.EvaluateAsync(csproj);

    await Assert.That(r1.Concat(r2)).All(r => r.Error == null);
    await Assert.That(r2[0].Project!.AssemblyName).IsEqualTo(r1[0].Project!.AssemblyName);
    await Assert.That(r2[0].Project!.TargetPath).IsEqualTo(r1[0].Project!.TargetPath);

    var stats = await h.GetStatsAsync();
    await Assert.That(stats.Evaluations).IsEqualTo(1);
    await Assert.That(stats.MemoryHits >= 1).IsTrue().Because($"expected memory hits >= 1, got {stats.MemoryHits}");
  }

  [Test]
  [MethodDataSource(nameof(Targets))]
  public async Task Touching_Csproj_Invalidates(string tfm, string exe, string[] leadingArgs)
  {
    _ = tfm;
    await using var h = await PropertyCacheHarness.StartAsync(exe, leadingArgs);
    var csproj = h.CreateSingleTfmProject();

    await h.EvaluateAsync(csproj);
    File.SetLastWriteTimeUtc(csproj, DateTime.UtcNow.AddMinutes(1));
    await h.EvaluateAsync(csproj);

    var stats = await h.GetStatsAsync();
    await Assert.That(stats.Evaluations).IsEqualTo(2);
  }

  [Test]
  [MethodDataSource(nameof(Targets))]
  public async Task Touching_Directory_Build_Props_Invalidates(string tfm, string exe, string[] leadingArgs)
  {
    _ = tfm;
    await using var h = await PropertyCacheHarness.StartAsync(exe, leadingArgs);
    var csproj = h.CreateSingleTfmProject();
    var projDir = Path.GetDirectoryName(csproj)!;
    var dirBuildProps = Path.Combine(projDir, "Directory.Build.props");
    File.WriteAllText(dirBuildProps, "<Project><PropertyGroup><CustomMarker>v1</CustomMarker></PropertyGroup></Project>");

    await h.EvaluateAsync(csproj);
    File.SetLastWriteTimeUtc(dirBuildProps, DateTime.UtcNow.AddMinutes(1));
    await h.EvaluateAsync(csproj);

    var stats = await h.GetStatsAsync();
    await Assert.That(stats.Evaluations).IsEqualTo(2);
  }

  [Test]
  [MethodDataSource(nameof(Targets))]
  public async Task Adding_New_Cs_File_Under_Glob_Invalidates(string tfm, string exe, string[] leadingArgs)
  {
    _ = tfm;
    await using var h = await PropertyCacheHarness.StartAsync(exe, leadingArgs);
    var csproj = h.CreateSingleTfmProject();
    var projDir = Path.GetDirectoryName(csproj)!;

    await h.EvaluateAsync(csproj);
    File.WriteAllText(Path.Combine(projDir, "Extra.cs"), "namespace App; public class Extra { }");
    await h.EvaluateAsync(csproj);

    var stats = await h.GetStatsAsync();
    await Assert.That(stats.Evaluations).IsEqualTo(2);
  }

  [Test]
  [MethodDataSource(nameof(Targets))]
  public async Task Restore_After_Cold_Evaluation_Invalidates(string tfm, string exe, string[] leadingArgs)
  {
    _ = tfm;
    await using var h = await PropertyCacheHarness.StartAsync(exe, leadingArgs);
    var csproj = h.CreateUnrestoredTestSdkProject();

    var cold = await h.EvaluateAsync(csproj);
    await Assert.That(cold[0].Project!.Raw.IsTestProject).IsFalse();

    await PropertyCacheHarness.RestoreAsync(csproj);

    var warm = await h.EvaluateAsync(csproj);
    await Assert.That(warm[0].Project!.Raw.IsTestProject).IsTrue().Because("restore generated obj/*.nuget.g.props, so IsTestProject must be re-evaluated instead of served from cache");

    var stats = await h.GetStatsAsync();
    await Assert.That(stats.Evaluations).IsEqualTo(2);
  }

  [Test]
  [MethodDataSource(nameof(Targets))]
  public async Task Restore_After_Cold_Evaluation_Invalidates_Disk_Cache(string tfm, string exe, string[] leadingArgs)
  {
    _ = tfm;
    await using var h = await PropertyCacheHarness.StartAsync(exe, leadingArgs);
    var csproj = h.CreateUnrestoredTestSdkProject();

    await h.EvaluateAsync(csproj);
    await PropertyCacheHarness.RestoreAsync(csproj);
    await h.RestartServerAsync();

    var warm = await h.EvaluateAsync(csproj);
    await Assert.That(warm[0].Project!.Raw.IsTestProject).IsTrue();

    var stats = await h.GetStatsAsync();
    await Assert.That(stats.Evaluations).IsEqualTo(1);
    await Assert.That(stats.DiskHits).IsEqualTo(0);
  }

  [Test]
  [MethodDataSource(nameof(Targets))]
  public async Task No_Op_Restore_Does_Not_Invalidate(string tfm, string exe, string[] leadingArgs)
  {
    _ = tfm;
    await using var h = await PropertyCacheHarness.StartAsync(exe, leadingArgs);
    var csproj = h.CreateUnrestoredTestSdkProject();

    await PropertyCacheHarness.RestoreAsync(csproj);
    await h.EvaluateAsync(csproj);
    await PropertyCacheHarness.RestoreAsync(csproj);
    await h.EvaluateAsync(csproj);

    var stats = await h.GetStatsAsync();
    await Assert.That(stats.Evaluations).IsEqualTo(1);
  }

  [Test]
  [MethodDataSource(nameof(Targets))]
  public async Task Configuration_Produces_Separate_Entry(string tfm, string exe, string[] leadingArgs)
  {
    _ = tfm;
    await using var h = await PropertyCacheHarness.StartAsync(exe, leadingArgs);
    var csproj = h.CreateSingleTfmProject();

    await h.EvaluateAsync(csproj, "Debug");
    await h.EvaluateAsync(csproj, "Release");

    var stats = await h.GetStatsAsync();
    await Assert.That(stats.Evaluations).IsEqualTo(2);
    await Assert.That(Directory.GetFiles(h.CacheDir).Length).IsEqualTo(2);
  }

  [Test]
  [MethodDataSource(nameof(Targets))]
  public async Task Platform_Produces_Separate_Entry(string tfm, string exe, string[] leadingArgs)
  {
    _ = tfm;
    await using var h = await PropertyCacheHarness.StartAsync(exe, leadingArgs);
    var csproj = h.CreateSingleTfmProject(
        extraPropertyGroupXml: """
    <PlatformTarget Condition="'$(Platform)' == 'x64'">x64</PlatformTarget>
    <PlatformTarget Condition="'$(Platform)' == 'AnyCPU'">AnyCPU</PlatformTarget>
""");

    await h.EvaluateAsync(csproj, platform: "AnyCPU");
    await h.EvaluateAsync(csproj, platform: "x64");

    var stats = await h.GetStatsAsync();
    await Assert.That(stats.Evaluations).IsEqualTo(2);
    await Assert.That(Directory.GetFiles(h.CacheDir).Length).IsEqualTo(2);
  }

  [Test]
  [MethodDataSource(nameof(Targets))]
  public async Task MultiTfm_Each_Tfm_Independent(string tfm, string exe, string[] leadingArgs)
  {
    _ = tfm;
    await using var h = await PropertyCacheHarness.StartAsync(exe, leadingArgs);
    var csproj = h.CreateMultiTfmProject(tfms: "net8.0;net9.0");

    var first = await h.EvaluateAsync(csproj);
    await Assert.That(first.Count).IsEqualTo(2);
    var successCount = first.Count(r => r.Success);
    await Assert.That(successCount >= 2).IsTrue().Because(
        "expected both TFMs to evaluate successfully; got: " +
        string.Join(", ", first.Select(r => $"{r.TargetFramework}={(r.Success ? "OK" : r.Error?.Message)}")));

    var stats1 = await h.GetStatsAsync();
    await Assert.That(stats1.Evaluations).IsEqualTo(successCount);

    await h.EvaluateAsync(csproj);
    var stats2 = await h.GetStatsAsync();
    await Assert.That(stats2.Evaluations).IsEqualTo(successCount);
    await Assert.That(stats2.MemoryHits >= successCount).IsTrue();
  }

  [Test]
  [MethodDataSource(nameof(Targets))]
  public async Task Parallel_Same_Project_Single_Evaluation(string tfm, string exe, string[] leadingArgs)
  {
    _ = tfm;
    await using var h = await PropertyCacheHarness.StartAsync(exe, leadingArgs);
    var csproj = h.CreateSingleTfmProject();

    var tasks = Enumerable.Range(0, 10).Select(_ => h.EvaluateAsync(csproj)).ToArray();
    var results = await Task.WhenAll(tasks);
    foreach (var r in results)
      await Assert.That(r).All(x => x.Error == null);

    var stats = await h.GetStatsAsync();
    await Assert.That(stats.Evaluations).IsEqualTo(1);
  }

  [Test]
  [MethodDataSource(nameof(Targets))]
  public async Task Disk_Cache_Survives_Restart(string tfm, string exe, string[] leadingArgs)
  {
    _ = tfm;
    await using var h = await PropertyCacheHarness.StartAsync(exe, leadingArgs);
    var csproj = h.CreateSingleTfmProject();

    await h.EvaluateAsync(csproj);

    await h.RestartServerAsync();

    await h.EvaluateAsync(csproj);
    var stats = await h.GetStatsAsync();
    await Assert.That(stats.Evaluations).IsEqualTo(0);
    await Assert.That(stats.DiskHits >= 1).IsTrue().Because($"expected disk hits >= 1, got {stats.DiskHits}");
  }

  [Test]
  [MethodDataSource(nameof(Targets))]
  public async Task Schema_Version_Mismatch_Is_Ignored(string tfm, string exe, string[] leadingArgs)
  {
    _ = tfm;
    await using var h = await PropertyCacheHarness.StartAsync(exe, leadingArgs);
    var csproj = h.CreateSingleTfmProject();

    var diag = await h.Server.Rpc.InvokeAsync<BuildServerDiagnosticsResponse>("diagnostics/buildserver");

    var fakeFileName = ComputeDiskFileName(
        Path.GetFullPath(csproj),
        "Debug",
        platform: null,
        "net8.0",
        diag.MsBuildVersion);

    File.WriteAllText(Path.Combine(h.CacheDir, fakeFileName), "{\"schemaVersion\":999999}");

    await h.EvaluateAsync(csproj);

    var stats = await h.GetStatsAsync();
    await Assert.That(stats.Evaluations).IsEqualTo(1);
  }

  private static string ComputeDiskFileName(string projectFullPath, string configuration, string? platform, string targetFramework, string msBuildVersion)
  {
    var raw = $"{projectFullPath}|{configuration}|{platform ?? string.Empty}|{targetFramework}|{msBuildVersion}";
    using var sha = SHA256.Create();
    var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(raw));
    var sb = new StringBuilder(bytes.Length * 2);
    foreach (var b in bytes) sb.Append(b.ToString("x2"));
    return sb.ToString().Substring(0, 16) + ".props.json";
  }
}