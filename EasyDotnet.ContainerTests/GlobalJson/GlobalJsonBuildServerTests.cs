using EasyDotnet.BuildServer.Contracts;
using EasyDotnet.ContainerTests.Docker;
using EasyDotnet.ContainerTests.Scaffold;

namespace EasyDotnet.ContainerTests.GlobalJson;

/// <summary>
/// <para>
/// Verifies that a global.json pinning .NET 8 does not stop the BuildServer from starting
/// on a machine with both the .NET 8 and .NET 10 SDKs installed.
/// </para>
/// <para>
/// The BuildServer targets net10.0, so it cannot run on the .NET 8 runtime. BuildHostFactory
/// ignores pins below .NET 10 instead of passing --fx-version, and the BuildServer rolls
/// forward to .NET 10. Pinning it to .NET 8 would crash it on startup (see
/// <see cref="UnsupportedSdkBuildServerTests"/>).
/// </para>
/// <para>
/// Originally added for #GustavEikaas/easy-dotnet.nvim#901 and #GustavEikaas/easy-dotnet-server#357,
/// when the BuildServer targeted net8.0 and was pinned to the .NET 8 runtime.
/// </para>
/// </summary>
public sealed class GlobalJsonBuildServerTests : ContainerTestBase<MultiSdkLinuxContainer>
{
  [Test]
  public async Task BuildServer_WithGlobalJsonPinningNet8_RunsOnNet10Runtime()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("ProjectAlpha")
      .WithProject("ProjectBeta")
      .WithGlobalJson("8.0.0", "latestFeature")
      .Build();

    await InitializeWorkspaceAsync(ws);

    var diagnostics = await Container.Rpc
      .InvokeAsync<BuildServerDiagnosticsResponse>("diagnostics/buildserver")
      .WaitAsync(TimeSpan.FromMinutes(2));

    // The net10.0 BuildServer cannot run on .NET 8, so the pin is ignored for it.
    await Assert.That(diagnostics.RuntimeVersionMajor).IsEqualTo(10);
  }
}