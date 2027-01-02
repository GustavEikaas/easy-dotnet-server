using EasyDotnet.ContainerTests.Docker;
using EasyDotnet.ContainerTests.Scaffold;
using TUnit.Assertions.Enums;

namespace EasyDotnet.ContainerTests.Workspace.Test;

/// <summary>
/// Verifies workspace/test project-picker behaviour when a solution file is present:
///   A1. A promptSelection is shown when no default is set; the picked project is tested with
///       the correct VsTest argument shape: dotnet test &lt;path&gt; --framework &lt;tfm&gt; --no-restore --no-build.
///   A2. The picked project is persisted — a second call with useDefault=true bypasses the picker
///       and reproduces an identical command.
///   A3. A persisted project removed from the solution is treated as stale — the picker is re-shown
///       on the next call.
///   A4. Dismissing the picker (returning null) completes workspace/test cleanly without dispatching
///       runCommandManaged or displaying an error.
///   A5. A solution with no test projects displays an error and never dispatches runCommandManaged.
///   A6. Selecting the "Solution" option from the picker runs dotnet test against the solution file.
///   D1. testArgs are appended at the end of the dotnet test command.
/// </summary>
public abstract class WorkspaceTestProjectTests<TContainer> : WorkspaceTestTestBase<TContainer>
  where TContainer : ServerContainer, new()
{
  [Test]
  public async Task Test_WithTwoTestProjects_ShowsPickerAndRunsCorrectCommand()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("TestAlpha", p => p.AsVsTestProject())
      .WithProject("TestBeta", p => p.AsVsTestProject())
      .Build();
    await InitializeWorkspaceAsync(ws);

    var testTask = BeginTest();
    await ReceiveSelectionAsync(req => req.Choices.First(c => c.Display.Contains("TestAlpha")).Id);
    var job = await ReceiveRunCommandAsync();
    await testTask;

    await Assert.That(job.Command.Executable).IsEqualTo("dotnet");
    await Assert.That(job.Command.Arguments[0]).IsEqualTo("test");
    // VsTest form: dotnet test <path> --framework <tfm>
    await Assert.That(job.Command.Arguments).Contains(a => a.Contains("TestAlpha.csproj"));
    await Assert.That(job.Command.Arguments).Contains("--framework");
    await Assert.That(job.Command.Arguments).Contains("--no-restore");
    await Assert.That(job.Command.Arguments).Contains("--no-build");
    // MTP --project flag must NOT appear for VsTest
    await Assert.That(job.Command.Arguments).DoesNotContain("--project");
    await Assert.That(SelectionCallCount).IsEqualTo(1);
  }

  [Test]
  public async Task Test_PersistsDefaultAndBypassesPickerOnSecondCall()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("TestAlpha", p => p.AsVsTestProject())
      .WithProject("TestBeta", p => p.AsVsTestProject())
      .Build();
    await InitializeWorkspaceAsync(ws);

    // First call: picker shown, pick TestAlpha.
    var testTask1 = BeginTest();
    await ReceiveSelectionAsync(req => req.Choices.First(c => c.Display.Contains("TestAlpha")).Id);
    var job1 = await ReceiveRunCommandAsync();
    await testTask1;
    await Assert.That(SelectionCallCount).IsEqualTo(1);

    // Second call with useDefault=true: picker bypassed.
    var testTask2 = BeginTest(useDefault: true);
    var job2 = await ReceiveRunCommandAsync();
    await testTask2;

    await Assert.That(SelectionCallCount).IsEqualTo(1);
    await Assert.That(job2.Command.Arguments).IsEquivalentTo(job1.Command.Arguments, CollectionOrdering.Matching);
  }

  [Test]
  public async Task Test_UserDismissesPicker_CompletesCleanlyWithoutRunning()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("TestAlpha", p => p.AsVsTestProject())
      .WithProject("TestBeta", p => p.AsVsTestProject())
      .Build();
    await InitializeWorkspaceAsync(ws);

    var testTask = BeginTest();
    await ReceiveSelectionAsync(_ => null);
    await testTask;

    await Assert.That(RunCommandNotReceived()).IsTrue().Because("runCommandManaged must not be called when picker is dismissed");
    await Assert.That(SelectionCallCount).IsEqualTo(1);
  }

  [Test]
  public async Task Test_SolutionWithNoTestProjects_DisplaysError()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("AppAlpha")
      .Build();
    await InitializeWorkspaceAsync(ws);

    var testTask = BeginTest();
    var error = await ReceiveDisplayErrorAsync();
    await testTask;

    await Assert.That(error).IsEqualTo("No test projects found in solution");
    await Assert.That(RunCommandNotReceived()).IsTrue().Because("runCommandManaged must not be called when no test projects exist");
    await Assert.That(SelectionCallCount).IsEqualTo(0);
  }

  [Test]
  public async Task Test_SolutionOptionInPicker_RunsTestAgainstEntireSolutionFile()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("TestAlpha", p => p.AsVsTestProject())
      .WithProject("TestBeta", p => p.AsVsTestProject())
      .Build();
    await InitializeWorkspaceAsync(ws);

    var testTask = BeginTest();
    // The "Solution" option has id "__solution__"
    await ReceiveSelectionAsync(req => req.Choices.First(c => c.Display == "Solution").Id);
    var job = await ReceiveRunCommandAsync();
    await testTask;

    await Assert.That(job.Command.Executable).IsEqualTo("dotnet");
    await Assert.That(job.Command.Arguments[0]).IsEqualTo("test");
    await Assert.That(job.Command.Arguments).Contains(a => a.EndsWith(".slnx"));
    await Assert.That(job.Command.Arguments).DoesNotContain("--framework");
    await Assert.That(job.Command.Arguments).Contains("--no-restore");
    await Assert.That(job.Command.Arguments).Contains("--no-build");
  }

  [Test]
  public async Task Test_WithTestArgs_AppendedToProjectTestCommand()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("TestAlpha", p => p.AsVsTestProject())
      .Build();
    await InitializeWorkspaceAsync(ws);

    var testTask = BeginTest(testArgs: "--filter Category=Unit");
    await ReceiveSelectionAsync(req => req.Choices.First(c => c.Id != "__solution__").Id);
    var job = await ReceiveRunCommandAsync();
    await testTask;

    // testArgs must come after the standard flags, split into separate argv entries
    var noRestoreIndex = job.Command.Arguments.IndexOf("--no-restore");
    var noBuildIndex = job.Command.Arguments.IndexOf("--no-build");
    var filterIndex = CommandArguments.IndexOfSequence(job.Command.Arguments, "--filter", "Category=Unit");
    await Assert.That(filterIndex > noRestoreIndex).IsTrue().Because("testArgs must follow --no-restore");
    await Assert.That(filterIndex > noBuildIndex).IsTrue().Because("testArgs must follow --no-build");
  }
}

[InheritsTests]
public sealed class WorkspaceTestProjectSdk10Linux : WorkspaceTestProjectTests<Sdk10LinuxContainer>;