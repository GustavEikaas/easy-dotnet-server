using EasyDotnet.ContainerTests.Docker;
using EasyDotnet.ContainerTests.Scaffold;
using TUnit.Assertions.Enums;

namespace EasyDotnet.ContainerTests.Workspace.Run;

/// <summary>
/// Verifies project-picker behaviour in workspace/run:
///   1. A promptSelection reverse request is sent when no default is set.
///   2. The picked project is persisted — proven by a second call with useDefault=true:
///      a. No promptSelection is sent (picker bypassed).
///      b. runCommandManaged receives an identical RunCommand, confirming the same project was run.
///   3. A solution with exactly 1 runnable project skips the picker entirely (auto-selects).
///   4. A persisted project removed from the solution is treated as stale — the server falls
///      back to auto-selecting the remaining project without showing a picker.
///   5. When the user dismisses the project picker (returns null), workspace/run completes
///      cleanly without dispatching runCommandManaged or displaying an error.
///   6. A solution with only non-runnable projects (class libraries) displays an error and
///      never dispatches runCommandManaged or shows a picker.
/// </summary>
public abstract class WorkspaceRunProjectTests<TContainer> : WorkspaceRunTestBase<TContainer>
  where TContainer : ServerContainer, new()
{
  [Test]
  public async Task Run_WithTwoRunnableProjects_PersistsDefaultAndBypassesPickerOnSecondCall()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("ProjectAlpha")
      .WithProject("ProjectBeta")
      .Build();
    await InitializeWorkspaceAsync(ws);

    var runTask1 = BeginRun();

    await ReceiveSelectionAsync(req => req.Choices[0].Id);
    await runTask1;
    var job1 = await ReceiveRunCommandAsync();

    await Assert.That(SelectionCallCount).IsEqualTo(1);

    await BeginRun(useDefault: true);

    var job2 = await ReceiveRunCommandAsync();

    await Assert.That(SelectionCallCount).IsEqualTo(1);
    await Assert.That(job2.Command.Executable).IsEqualTo(job1.Command.Executable);
    await Assert.That(job2.Command.WorkingDirectory).IsEqualTo(job1.Command.WorkingDirectory);
    await Assert.That(job2.Command.Arguments).IsEquivalentTo(job1.Command.Arguments, CollectionOrdering.Matching);
  }

  [Test]
  public async Task Run_WithExactlyOneRunnableProject_AutoSelectsWithoutShowingPicker()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("ProjectAlpha")
      .Build();

    await InitializeWorkspaceAsync(ws);

    // No picker must appear — the single project is auto-selected.
    await BeginRun();
    var job = await ReceiveRunCommandAsync();

    await Assert.That(SelectionCallCount).IsEqualTo(0);
    await Assert.That(job.Command.WorkingDirectory).Contains("ProjectAlpha");
  }

  [Test]
  public async Task Run_DefaultUseAppHost_DispatchesSdkComputedAppHost()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("ProjectAlpha")
      .Build();

    await InitializeWorkspaceAsync(ws);

    await BeginRun();
    var job = await ReceiveRunCommandAsync();

    await Assert.That(job.Command.Executable).IsNotEqualTo("dotnet");
    await Assert.That(job.Command.Executable).Contains("ProjectAlpha");
    await Assert.That(job.Command.Arguments).DoesNotContain(a => a.EndsWith(".dll", StringComparison.OrdinalIgnoreCase));
  }

  [Test]
  public async Task Run_WithUseAppHostFalse_DispatchesDotnetExecDll()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("ProjectAlpha", p => p.WithProperty("UseAppHost", "false"))
      .Build();

    await InitializeWorkspaceAsync(ws);

    await BeginRun();
    var job = await ReceiveRunCommandAsync();

    await Assert.That(job.Command.Executable).IsEqualTo("dotnet");
    await Assert.That(job.Command.Arguments[0]).IsEqualTo("exec");
    await Assert.That(job.Command.Arguments).Contains(a => a.EndsWith("ProjectAlpha.dll", StringComparison.OrdinalIgnoreCase));
  }

  [Test]
  public async Task Run_WithWinExeProject_TreatsProjectAsRunnable()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("ProjectAlpha", p => p.AsWinExe())
      .Build();

    await InitializeWorkspaceAsync(ws);

    await BeginRun();
    var job = await ReceiveRunCommandAsync();

    await Assert.That(SelectionCallCount).IsEqualTo(0);
    await Assert.That(job.Command.Executable).Contains("ProjectAlpha");
  }

  [Test]
  public async Task Run_WithPersistedProjectRemovedFromSolution_ClearsDefaultAndAutoSelectsRemainingProject()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("ProjectAlpha")
      .WithProject("ProjectBeta")
      .Build();
    await InitializeWorkspaceAsync(ws);

    // First run: pick ProjectAlpha and persist it as the default.
    var runTask1 = BeginRun();
    await ReceiveSelectionAsync(req =>
      Array.Find(req.Choices, c => c.Display.Contains("ProjectAlpha"))?.Id ?? req.Choices[0].Id);
    await runTask1;
    var job1 = await ReceiveRunCommandAsync();

    await Assert.That(job1.Command.WorkingDirectory).Contains("ProjectAlpha");
    await Assert.That(SelectionCallCount).IsEqualTo(1);

    // Remove ProjectAlpha from the solution without deleting it from disk.
    ws.RemoveFromSolution("ProjectAlpha");

    // Second run with useDefault=true: ProjectAlpha is no longer in the solution so the
    // stale default must be cleared. Only ProjectBeta remains — it is auto-selected without
    // showing a picker (single-project fast path in PickAndPersistFromSolutionAsync).
    await BeginRun(useDefault: true);
    var job2 = await ReceiveRunCommandAsync();

    // No new picker — selection count must remain at 1.
    await Assert.That(SelectionCallCount).IsEqualTo(1);

    // The run must target ProjectBeta, proving the stale ProjectAlpha default was discarded.
    await Assert.That(job2.Command.WorkingDirectory).Contains("ProjectBeta");
  }
  [Test]
  public async Task Run_WhenUserDismissesProjectPicker_CompletesCleanlyWithoutRunningAnything()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("ProjectAlpha")
      .WithProject("ProjectBeta")
      .Build();
    await InitializeWorkspaceAsync(ws);

    // Dismiss the picker by returning null.
    var runTask = BeginRun();
    await ReceiveSelectionAsync(_ => null);
    await runTask;

    // workspace/run must complete without dispatching a run command or displaying an error.
    await Assert.That(RunCommandNotReceived()).IsTrue().Because("runCommandManaged must not be called when picker is dismissed");
    await Assert.That(SelectionCallCount).IsEqualTo(1);
  }

  [Test]
  public async Task Run_SolutionWithNoRunnableProjects_DisplaysErrorAndDoesNotDispatchRunCommand()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("ClassLibraryAlpha", p => p.AsLibrary())
      .Build();
    await InitializeWorkspaceAsync(ws);

    await BeginRun();

    var error = await ReceiveDisplayErrorAsync();
    await Assert.That(error).IsEqualTo("No runnable projects found in solution");
    await Assert.That(RunCommandNotReceived()).IsTrue().Because("runCommandManaged must not be called when no runnable projects exist");
    await Assert.That(SelectionCallCount).IsEqualTo(0);
  }
}

[InheritsTests]
public sealed class WorkspaceRunProjectSdk8Linux : WorkspaceRunProjectTests<Sdk8LinuxContainer>;
[InheritsTests]
public sealed class WorkspaceRunProjectSdk9Linux : WorkspaceRunProjectTests<Sdk9LinuxContainer>;
[InheritsTests]
public sealed class WorkspaceRunProjectSdk10Linux : WorkspaceRunProjectTests<Sdk10LinuxContainer>;