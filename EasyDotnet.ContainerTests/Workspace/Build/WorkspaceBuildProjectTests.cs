using EasyDotnet.ContainerTests.Docker;
using EasyDotnet.ContainerTests.Scaffold;
using TUnit.Assertions.Enums;

namespace EasyDotnet.ContainerTests.Workspace.Build;

/// <summary>
/// Verifies solution-mode project selection and default persistence for workspace/build:
///   1. Picker contains Solution + all solution projects.
///   2. Selected project is persisted and reused with useDefault=true.
///   3. A persisted project removed from solution is treated as stale and picker is shown again.
///   4. A persisted project missing on disk is treated as stale and picker is shown again.
///   5. Solutions with no projects display an error and do not dispatch runCommandManaged.
/// </summary>
public abstract class WorkspaceBuildProjectTests<TContainer> : WorkspaceBuildTestBase<TContainer>
  where TContainer : ServerContainer, new()
{
  private static string PickByDisplayContains(TestPromptSelectionRequest req, string marker) =>
    Array.Find(req.Choices, c => c.Display.Contains(marker))?.Id ?? req.Choices[0].Id;

  [Test]
  public async Task Build_WithTwoProjects_ShowsSolutionAndProjectsInPicker()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("ProjectAlpha")
      .WithProject("ProjectBeta")
      .Build();
    await InitializeWorkspaceAsync(ws);

    var buildTask = BeginBuild(useTerminal: true);
    var selection = await ReceiveSelectionAsync(_ => null);
    await buildTask;

    await Assert.That(selection.Choices).Contains(c => c.Display == "Solution");
    await Assert.That(selection.Choices).Contains(c => c.Display.Contains("ProjectAlpha"));
    await Assert.That(selection.Choices).Contains(c => c.Display.Contains("ProjectBeta"));
    await Assert.That(RunCommandNotReceived()).IsTrue().Because("runCommandManaged must not be called when picker is dismissed");
    await Assert.That(SelectionCallCount).IsEqualTo(1);
  }

  [Test]
  public async Task Build_WithTwoProjects_PersistsDefaultAndBypassesPickerOnSecondCall()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("ProjectAlpha")
      .WithProject("ProjectBeta")
      .Build();
    await InitializeWorkspaceAsync(ws);

    var buildTask1 = BeginBuild(useTerminal: true);
    await ReceiveSelectionAsync(req => PickByDisplayContains(req, "ProjectAlpha"));
    var job1 = await ReceiveRunCommandAsync();
    await buildTask1;
    await Assert.That(SelectionCallCount).IsEqualTo(1);

    var buildTask2 = BeginBuild(useDefault: true, useTerminal: true);
    var job2 = await ReceiveRunCommandAsync();
    await buildTask2;

    await Assert.That(SelectionCallCount).IsEqualTo(1);
    await Assert.That(job2.Command.Arguments).IsEquivalentTo(job1.Command.Arguments, CollectionOrdering.Matching);
    await Assert.That(job2.Command.WorkingDirectory).IsEqualTo(job1.Command.WorkingDirectory);
  }

  [Test]
  public async Task Build_WithPersistedProjectRemovedFromSolution_ClearsDefaultAndShowsPickerAgain()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("ProjectAlpha")
      .WithProject("ProjectBeta")
      .Build();
    await InitializeWorkspaceAsync(ws);

    var buildTask1 = BeginBuild(useTerminal: true);
    await ReceiveSelectionAsync(req => PickByDisplayContains(req, "ProjectAlpha"));
    var job1 = await ReceiveRunCommandAsync();
    await buildTask1;

    await Assert.That(job1.Command.WorkingDirectory).Contains("ProjectAlpha");
    await Assert.That(SelectionCallCount).IsEqualTo(1);

    ws.RemoveFromSolution("ProjectAlpha");

    var buildTask2 = BeginBuild(useDefault: true, useTerminal: true);
    await ReceiveSelectionAsync(req => PickByDisplayContains(req, "ProjectBeta"));
    var job2 = await ReceiveRunCommandAsync();
    await buildTask2;

    await Assert.That(SelectionCallCount).IsEqualTo(2);
    await Assert.That(job2.Command.WorkingDirectory).Contains("ProjectBeta");
  }

  [Test]
  public async Task Build_WithPersistedProjectMissingOnDisk_ClearsDefaultAndShowsPickerAgain()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("ProjectAlpha")
      .WithProject("ProjectBeta")
      .Build();
    await InitializeWorkspaceAsync(ws);

    var buildTask1 = BeginBuild(useTerminal: true);
    await ReceiveSelectionAsync(req => PickByDisplayContains(req, "ProjectAlpha"));
    var job1 = await ReceiveRunCommandAsync();
    await buildTask1;

    await Assert.That(job1.Command.WorkingDirectory).Contains("ProjectAlpha");
    await Assert.That(SelectionCallCount).IsEqualTo(1);

    File.Delete(ws.Project("ProjectAlpha").CsprojPath);

    var buildTask2 = BeginBuild(useDefault: true, useTerminal: true);
    await ReceiveSelectionAsync(req => PickByDisplayContains(req, "ProjectBeta"));
    var job2 = await ReceiveRunCommandAsync();
    await buildTask2;

    await Assert.That(SelectionCallCount).IsEqualTo(2);
    await Assert.That(job2.Command.WorkingDirectory).Contains("ProjectBeta");
  }

  [Test]
  public async Task Build_SolutionWithNoProjects_DisplaysErrorAndDoesNotDispatchRunCommand()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .Build();
    await InitializeWorkspaceAsync(ws);

    var buildTask = BeginBuild(useTerminal: true);
    var error = await ReceiveDisplayErrorAsync();
    await buildTask;

    await Assert.That(error).IsEqualTo("No projects found in solution");
    await Assert.That(RunCommandNotReceived()).IsTrue().Because("runCommandManaged must not be called when no projects exist");
    await Assert.That(SelectionCallCount).IsEqualTo(0);
  }
}

[InheritsTests]
public sealed class WorkspaceBuildProjectSdk10Linux : WorkspaceBuildProjectTests<Sdk10LinuxContainer>;