using EasyDotnet.ContainerTests.Docker;
using EasyDotnet.ContainerTests.Scaffold;
using TUnit.Assertions.Enums;

namespace EasyDotnet.ContainerTests.Workspace.Build;

/// <summary>
/// Verifies terminal-mode execution for workspace/build and workspace/build-solution:
///   1. dotnet build command shape and buildArgs passthrough (split into argv, not one blob).
///   2. Non-zero process exit surfaces a displayError with exit code.
///   3. workspace/build-solution targets the solution path directly without a picker.
/// </summary>
public abstract class WorkspaceBuildTerminalTests<TContainer> : WorkspaceBuildTestBase<TContainer>
  where TContainer : ServerContainer, new()
{
  [Test]
  public async Task Build_TerminalMode_AppendsBuildArgsAfterTarget()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithProject("AppAlpha")
      .Build();
    await InitializeWorkspaceAsync(ws);

    var buildTask = BeginBuild(useTerminal: true, buildArgs: "-v minimal -p:Foo=Bar");
    var job = await ReceiveRunCommandAsync();
    await buildTask;

    await Assert.That(job.Command.Executable).IsEqualTo("dotnet");
    await Assert.That(job.Command.Arguments[0]).IsEqualTo("build");
    await Assert.That(job.Command.Arguments).Contains(a => a.Contains("AppAlpha.csproj"));

    // buildArgs must reach the process as separate argv entries, one blob is an unknown switch
    var targetIndex = job.Command.Arguments.FindIndex(a => a.Contains("AppAlpha.csproj"));
    var buildArgsIndex = CommandArguments.IndexOfSequence(job.Command.Arguments, "-v", "minimal", "-p:Foo=Bar");
    await Assert.That(buildArgsIndex > targetIndex).IsTrue().Because("buildArgs must follow the build target path");
    await Assert.That(job.Command.WorkingDirectory).IsEqualTo(ws.Project("AppAlpha").Dir);
  }

  [Test]
  public async Task Build_TerminalMode_WithConfiguration_PassesItOnce()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithProject("AppAlpha")
      .Build();
    await InitializeWorkspaceAsync(ws);

    var buildTask = BeginBuild(useTerminal: true, configuration: "Release");
    var job = await ReceiveRunCommandAsync();
    await buildTask;

    await Assert.That(job.Command.Arguments.Where(a => a is "-c" or "Release" or "Debug")).IsEquivalentTo(["-c", "Release"], CollectionOrdering.Matching);
  }

  [Test]
  public async Task Build_TerminalMode_WhenBuildArgsSpecifyConfiguration_DoesNotAddASecondOne()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithProject("AppAlpha")
      .Build();
    await InitializeWorkspaceAsync(ws);

    var buildTask = BeginBuild(useTerminal: true, buildArgs: "-c Release");
    var job = await ReceiveRunCommandAsync();
    await buildTask;

    await Assert.That(job.Command.Arguments.Count(a => a == "-c")).IsEqualTo(1);
    await Assert.That(job.Command.Arguments).DoesNotContain("Debug");
  }

  [Test]
  public async Task Build_TerminalMode_WhenProcessFails_DisplaysErrorWithExitCode()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithProject("AppAlpha")
      .Build();
    await InitializeWorkspaceAsync(ws);

    var buildTask = BeginBuild(useTerminal: true);
    _ = await ReceiveRunCommandAsync(exitCode: 23);
    var error = await ReceiveDisplayErrorAsync();
    await buildTask;

    await Assert.That(error).IsEqualTo("Build failed for AppAlpha.csproj (exit code 23)");
  }

  [Test]
  public async Task BuildSolution_TerminalMode_BuildsSolutionWithoutPicker()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("AppAlpha")
      .WithProject("AppBeta")
      .Build();
    await InitializeWorkspaceAsync(ws);

    var buildTask = BeginBuildSolution(useTerminal: true, buildArgs: "-p:Deterministic=true");
    var job = await ReceiveRunCommandAsync();
    await buildTask;

    await Assert.That(SelectionCallCount).IsEqualTo(0);
    await Assert.That(job.Command.Executable).IsEqualTo("dotnet");
    await Assert.That(job.Command.Arguments[0]).IsEqualTo("build");
    await Assert.That(job.Command.Arguments).Contains(ws.SolutionPath!);
    await Assert.That(job.Command.Arguments).Contains("-p:Deterministic=true");
    await Assert.That(job.Command.WorkingDirectory).IsEqualTo(Path.GetDirectoryName(ws.SolutionPath!)!);
  }
}

[InheritsTests]
public sealed class WorkspaceBuildTerminalSdk10Linux : WorkspaceBuildTerminalTests<Sdk10LinuxContainer>;