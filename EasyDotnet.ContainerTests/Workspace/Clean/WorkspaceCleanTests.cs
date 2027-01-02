using EasyDotnet.ContainerTests;
using EasyDotnet.ContainerTests.Docker;
using EasyDotnet.ContainerTests.Scaffold;

namespace EasyDotnet.ContainerTests.Workspace.Clean;

/// <summary>
/// Verifies workspace/clean behavior:
///   1. Solution workspaces always prompt with Solution + all projects and never persist a default.
///   2. Clean executes through BuildHost (no runCommandManaged).
///   3. No-solution workspaces auto-select a single project.
///   4. The solution itself can be selected as the clean target.
/// </summary>
public abstract class WorkspaceCleanTests<TContainer> : WorkspaceCleanTestBase<TContainer>
  where TContainer : ServerContainer, new()
{
  private static string PickByDisplayContains(TestPromptSelectionRequest req, string marker) =>
    Array.Find(req.Choices, c => c.Display.Contains(marker))?.Id ?? req.Choices[0].Id;

  private static async Task AssertBuildOutputsExist(TempProject project)
  {
    await Assert.That(File.Exists(project.OutputDllPath())).IsTrue().Because($"Expected clean precondition output to exist: {project.OutputDllPath()}");
    await Assert.That(File.Exists(project.IntermediateOutputDllPath())).IsTrue().Because($"Expected clean precondition output to exist: {project.IntermediateOutputDllPath()}");
  }

  private static async Task AssertBuildOutputsCleaned(TempProject project)
  {
    await Assert.That(File.Exists(project.OutputDllPath())).IsFalse().Because($"Expected clean to remove: {project.OutputDllPath()}");
    await Assert.That(File.Exists(project.IntermediateOutputDllPath())).IsFalse().Because($"Expected clean to remove: {project.IntermediateOutputDllPath()}");
  }

  [Test]
  public async Task Clean_WithTwoProjects_ShowsSolutionAndProjectsEveryTime()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("ProjectAlpha")
      .WithProject("ProjectBeta")
      .Build();
    await InitializeWorkspaceAsync(ws);

    var cleanTask1 = BeginClean();
    var selection1 = await ReceiveSelectionAsync(req => PickByDisplayContains(req, "ProjectAlpha"));
    var message1 = await ReceiveDisplayMessageAsync();
    await cleanTask1;

    await Assert.That(selection1.Choices).Contains(c => c.Display == "Solution");
    await Assert.That(selection1.Choices).Contains(c => c.Display.Contains("ProjectAlpha"));
    await Assert.That(selection1.Choices).Contains(c => c.Display.Contains("ProjectBeta"));
    await Assert.That(message1).IsEqualTo("Clean succeeded.");
    await Assert.That(RunCommandNotReceived()).IsTrue().Because("runCommandManaged must not be called for BuildHost-backed clean");

    var cleanTask2 = BeginClean();
    var selection2 = await ReceiveSelectionAsync(_ => null);
    await cleanTask2;

    await Assert.That(selection2.Choices).Contains(c => c.Display == "Solution");
    await Assert.That(selection2.Choices).Contains(c => c.Display.Contains("ProjectAlpha"));
    await Assert.That(selection2.Choices).Contains(c => c.Display.Contains("ProjectBeta"));
    await Assert.That(SelectionCallCount).IsEqualTo(2);
    await Assert.That(RunCommandNotReceived()).IsTrue().Because("runCommandManaged must not be called when the clean picker is dismissed");
  }

  [Test]
  public async Task Clean_WithSingleProjectAndNoSolution_AutoSelectsWithoutPicker()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithProject("AppAlpha")
      .Build();
    await InitializeWorkspaceAsync(ws);
    var project = ws.Project("AppAlpha");

    var buildTask = BeginBuild();
    var buildMessage = await ReceiveDisplayMessageAsync();
    await buildTask;

    await Assert.That(buildMessage).IsEqualTo("Build succeeded.");
    await AssertBuildOutputsExist(project);

    var cleanTask = BeginClean();
    var message = await ReceiveDisplayMessageAsync();
    await cleanTask;

    await Assert.That(SelectionCallCount).IsEqualTo(0);
    await Assert.That(message).IsEqualTo("Clean succeeded.");
    await Assert.That(RunCommandNotReceived()).IsTrue().Because("runCommandManaged must not be called for BuildHost-backed clean");
    await Assert.That(QuickFixSetNotReceived()).IsTrue().Because("quickfix/set must not be sent for clean success");
    await Assert.That(QuickFixSetSilentNotReceived()).IsTrue().Because("quickfix/set-silent must not be sent for clean success");
    await AssertBuildOutputsCleaned(project);
  }

  [Test]
  public async Task Clean_WhenSolutionIsSelected_CleansSolutionTarget()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("AppAlpha")
      .Build();
    await InitializeWorkspaceAsync(ws);
    var project = ws.Project("AppAlpha");

    var buildTask = BeginBuildSolution();
    var buildMessage = await ReceiveDisplayMessageAsync();
    await buildTask;

    await Assert.That(buildMessage).IsEqualTo("Build succeeded.");
    await AssertBuildOutputsExist(project);

    var cleanTask = BeginClean();
    var selection = await ReceiveSelectionAsync(req => PickByDisplayContains(req, "Solution"));
    var message = await ReceiveDisplayMessageAsync();
    await cleanTask;

    await Assert.That(selection.Choices).Contains(c => c.Display == "Solution");
    await Assert.That(message).IsEqualTo("Clean succeeded.");
    await Assert.That(SelectionCallCount).IsEqualTo(1);
    await Assert.That(RunCommandNotReceived()).IsTrue().Because("runCommandManaged must not be called for BuildHost-backed clean");
    await AssertBuildOutputsCleaned(project);
  }
}

[InheritsTests]
public sealed class WorkspaceCleanSdk10Linux : WorkspaceCleanTests<Sdk10LinuxContainer>;