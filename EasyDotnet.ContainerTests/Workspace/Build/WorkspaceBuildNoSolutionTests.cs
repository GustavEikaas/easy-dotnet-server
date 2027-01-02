using EasyDotnet.ContainerTests.Docker;
using EasyDotnet.ContainerTests.Scaffold;

namespace EasyDotnet.ContainerTests.Workspace.Build;

/// <summary>
/// Verifies workspace/build behavior when no solution file is present:
///   1. A single .csproj is auto-selected.
///   2. Multiple .csproj files are shown in a picker.
///   3. No .csproj files shows a user-facing error.
/// </summary>
public abstract class WorkspaceBuildNoSolutionTests<TContainer> : WorkspaceBuildTestBase<TContainer>
  where TContainer : ServerContainer, new()
{
  [Test]
  public async Task Build_WithSingleProjectAndNoSolution_AutoSelectsWithoutPicker()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithProject("AppAlpha")
      .Build();
    await InitializeWorkspaceAsync(ws);

    var buildTask = BeginBuild(useTerminal: true);
    var job = await ReceiveRunCommandAsync();
    await buildTask;

    await Assert.That(SelectionCallCount).IsEqualTo(0);
    await Assert.That(job.Command.Executable).IsEqualTo("dotnet");
    await Assert.That(job.Command.Arguments[0]).IsEqualTo("build");
    await Assert.That(job.Command.Arguments).Contains(a => a.Contains("AppAlpha.csproj"));
  }

  [Test]
  public async Task Build_WithMultipleProjectsAndNoSolution_ShowsPicker()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithProject("AppAlpha")
      .WithProject("AppBeta")
      .Build();
    await InitializeWorkspaceAsync(ws);

    var buildTask = BeginBuild(useTerminal: true);
    var selection = await ReceiveSelectionAsync(_ => null);
    await buildTask;

    await Assert.That(selection.Choices).Contains(c => c.Display.Contains("AppAlpha"));
    await Assert.That(selection.Choices).Contains(c => c.Display.Contains("AppBeta"));
    await Assert.That(RunCommandNotReceived()).IsTrue().Because("runCommandManaged must not be called when picker is dismissed");
    await Assert.That(SelectionCallCount).IsEqualTo(1);
  }

  [Test]
  public async Task Build_WithNoProjectsAndNoSolution_DisplaysError()
  {
    using var ws = new TempWorkspaceBuilder()
      .SingleFileProject("Scripts/Hello.cs")
      .Build();
    await InitializeWorkspaceAsync(ws);

    var buildTask = BeginBuild(useTerminal: true);
    var error = await ReceiveDisplayErrorAsync();
    await buildTask;

    await Assert.That(error).IsEqualTo("No project files found");
    await Assert.That(RunCommandNotReceived()).IsTrue().Because("runCommandManaged must not be called when no projects exist");
    await Assert.That(SelectionCallCount).IsEqualTo(0);
  }
}

[InheritsTests]
public sealed class WorkspaceBuildNoSolutionSdk10Linux : WorkspaceBuildNoSolutionTests<Sdk10LinuxContainer>;