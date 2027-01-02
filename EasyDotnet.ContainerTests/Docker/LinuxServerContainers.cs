using System.Collections.Concurrent;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;

namespace EasyDotnet.ContainerTests.Docker;

public abstract class LinuxServerContainer(string image) : ServerContainer
{
  private readonly string _homePath = $"/tmp/easydotnet-home-{Guid.NewGuid():N}";
  private const string SharedNugetPrefix = "/tmp/easydotnet-nuget-";
  private static readonly Lazy<string> SharedNugetRoot = new(() =>
  {
    foreach (var dir in Directory.GetDirectories("/tmp", "easydotnet-nuget-*"))
    {
      if (int.TryParse(dir[SharedNugetPrefix.Length..], out var pid) && !Directory.Exists($"/proc/{pid}"))
        TryDeleteDirectory(dir, "Stale shared NuGet cache");
    }

    var root = $"{SharedNugetPrefix}{Environment.ProcessId}";
    TryDeleteDirectory(root, "Shared NuGet cache");
    Directory.CreateDirectory(root);
    AppDomain.CurrentDomain.ProcessExit += (_, _) => TryDeleteDirectory(root, "Shared NuGet cache");
    return root;
  });

  protected override string Image => image;
  protected override string TmpMountPath => "/tmp";

  protected override ContainerBuilder ConfigureContainer(ContainerBuilder builder) =>
    builder
      .WithCreateParameterModifier(p => p.User = GetHostUserSpec())
      .WithBindMount(CreatePasswdFile(), "/etc/passwd", AccessMode.ReadOnly)
      .WithEnvironment("HOME", _homePath)
      .WithEnvironment("DOTNET_CLI_HOME", _homePath)
      .WithEnvironment("XDG_DATA_HOME", $"{_homePath}/.local/share")
      .WithEnvironment("XDG_CONFIG_HOME", $"{_homePath}/.config")
      .WithEnvironment("NUGET_PACKAGES", $"{SharedNugetRoot.Value}/packages")
      .WithEnvironment("NUGET_HTTP_CACHE_PATH", $"{SharedNugetRoot.Value}/http-cache")
      .WithEnvironment("DOTNET_SKIP_FIRST_TIME_EXPERIENCE", "1")
      .WithEnvironment("DOTNET_CLI_TELEMETRY_OPTOUT", "1")
      .WithEnvironment("DOTNET_NOLOGO", "1")
      .WithEnvironment("MSBUILDDISABLENODEREUSE", "1")
      // Every container shares the host /tmp, where the Roslyn compiler server listens on a pipe named
      // after the SDK path and user. Containers on the same SDK would hand their compilations to each
      // other's server, which cannot see this container's reference assemblies.
      .WithEnvironment("UseSharedCompilation", "false");

  /// <summary>
  /// The container writes its CLI state into <see cref="_homePath"/>, which lives under the
  /// bind-mounted <c>/tmp</c> and so survives on the host after <c>docker rm</c>.
  /// Delete it on teardown so these don't accumulate across runs and fill /tmp.
  /// </summary>
  protected override ValueTask OnAfterDisposeAsync()
  {
    TryDeleteDirectory(_homePath, "Home dir");
    return ValueTask.CompletedTask;
  }

  private static void TryDeleteDirectory(string path, string description)
  {
    try
    {
      if (Directory.Exists(path))
        Directory.Delete(path, recursive: true);
    }
    catch (Exception ex)
    {
      Console.WriteLine($"{description} cleanup failed for '{path}': {ex}");
    }
  }

  /// <summary>
  /// The host UID has no passwd entry in the image, and newer runtimes (8.0.33+) keep named mutex state
  /// under the passwd home directory, so without one every named mutex (e.g. the CLI's "NuGet-Migrations")
  /// fails. Map the UID to this container's private home.
  /// </summary>
  private string CreatePasswdFile()
  {
    var path = Path.Combine(Directory.CreateDirectory(_homePath).FullName, ".passwd");
    File.WriteAllText(path, $"easydotnet:x:{GetHostUserSpec()}::{_homePath}:/bin/sh\n");
    return path;
  }

  /// <summary>
  /// Runs the container as the same UID:GID as the test process so the Unix Domain
  /// Socket at /tmp/CoreFxPipe_* is writable by the host process connecting from outside.
  /// </summary>
  private static string GetHostUserSpec()
  {
    var lines = File.ReadAllLines("/proc/self/status");
    var uid = lines.First(l => l.StartsWith("Uid:")).Split('\t')[1];
    var gid = lines.First(l => l.StartsWith("Gid:")).Split('\t')[1];
    return $"{uid}:{gid}";
  }
}

/// <summary>
/// .NET 8 SDK and runtime alongside the .NET 10 SDK, which the server needs to install and to run its BuildServer.
/// </summary>
public sealed class Sdk8LinuxContainer() : DockerfileLinuxServerContainer("Dockerfile.multisdk")
{
  public override int SdkMajorVersion => 8;
}

/// <summary>
/// .NET 9 SDK and runtime alongside the .NET 10 SDK, which the server needs to install and to run its BuildServer.
/// </summary>
public sealed class Sdk9LinuxContainer() : DockerfileLinuxServerContainer("Dockerfile.net9sdk")
{
  public override int SdkMajorVersion => 9;
}

public sealed class Sdk10LinuxContainer() : LinuxServerContainer("mcr.microsoft.com/dotnet/sdk:10.0.201")
{
  public override int SdkMajorVersion => 10;
}

/// <summary>
/// .NET 10 SDK from the 3xx feature band. Its Razor source generator is compiled against a newer
/// Roslyn than the 2xx band, so it catches the server's in-process Roslyn falling behind the SDK.
/// </summary>
public sealed class Sdk10Band3LinuxContainer() : LinuxServerContainer("mcr.microsoft.com/dotnet/sdk:10.0.302")
{
  public override int SdkMajorVersion => 10;
}

public abstract class DockerfileLinuxServerContainer(string dockerfile) : LinuxServerContainer("placeholder")
{
  private static readonly ConcurrentDictionary<string, Lazy<Task<string>>> _builtImages = new();
  private string? _builtImageName;

  protected override string Image => _builtImageName ?? throw new InvalidOperationException($"Image for {dockerfile} has not been built yet; OnBeforeStartAsync must run first.");

  protected override async Task OnBeforeStartAsync(CancellationToken ct) =>
    _builtImageName = await _builtImages.GetOrAdd(dockerfile, f => new Lazy<Task<string>>(() => BuildImageAsync(f))).Value;

  private static async Task<string> BuildImageAsync(string dockerfile)
  {
    var dockerfileDir = Path.GetFullPath(Path.Combine(
      AppContext.BaseDirectory, "..", "..", "..", "..",
      "EasyDotnet.ContainerTests", "Docker"));

    var image = new ImageFromDockerfileBuilder()
      .WithDockerfileDirectory(dockerfileDir)
      .WithDockerfile(dockerfile)
      .Build();

    await image.CreateAsync();
    return image.FullName;
  }
}

/// <summary>
/// A container with both .NET 8 and .NET 10 SDKs and runtimes installed.
/// .NET 10 is the default (highest) SDK; .NET 8 is also present.
/// DOTNET_ROLL_FORWARD=LatestMajor is set so that spawning BuildServer without
/// --fx-version picks .NET 10, reproducing the real-world failure where the IDE's
/// BuildHostFactory ignores the workspace global.json and the process lands on .NET 10.
/// </summary>
public sealed class MultiSdkLinuxContainer() : DockerfileLinuxServerContainer("Dockerfile.multisdk")
{
  public override int SdkMajorVersion => 10;

  protected override ContainerBuilder ConfigureContainer(ContainerBuilder builder) =>
    base.ConfigureContainer(builder)
      .WithEnvironment("DOTNET_ROLL_FORWARD", "LatestMajor");
}

/// <summary>
/// A container with the stable .NET 10 SDK and the .NET 11 RC SDK installed side by side.
/// Unlike <see cref="MultiSdkLinuxContainer"/> no roll-forward env vars are set, so it mirrors a
/// developer machine that has just installed a preview SDK.
/// </summary>
public sealed class RcSdkLinuxContainer() : DockerfileLinuxServerContainer("Dockerfile.rcsdk")
{
  public override int SdkMajorVersion => 11;
}
/// <summary>
/// A container with the .NET 10 SDK and the out of support .NET 6 SDK installed side by side.
/// No roll-forward env vars are set, so it mirrors a developer machine working in a legacy repo
/// whose global.json pins .NET 6.
/// </summary>
public sealed class Net6SdkLinuxContainer() : DockerfileLinuxServerContainer("Dockerfile.net6sdk")
{
  public override int SdkMajorVersion => 10;
}