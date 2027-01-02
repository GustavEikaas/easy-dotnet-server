using EasyDotnet.ContainerTests.Docker;
using EasyDotnet.ContainerTests.Scaffold;

namespace EasyDotnet.ContainerTests.Workspace.Test;

/// <summary>
/// Verifies workspace/test heuristics when no solution file is present.
/// The server scans for .csproj files and evaluates them to find test projects.
///   C1. A single test project is auto-selected — no picker is shown.
///   C2. Multiple test projects show a picker with all options.
///   C3. .csproj files found but none are test projects → displayError "No test projects found".
///   C4. No .csproj files at all → displayError "No project files found".
/// </summary>
public abstract class WorkspaceTestNoSolutionTests<TContainer> : WorkspaceTestTestBase<TContainer>
  where TContainer : ServerContainer, new()
{
  [Test]
  public async Task Test_SingleTestProjectNoSolution_AutoSelectsWithoutPicker()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithProject("TestAlpha", p => p.AsVsTestProject())
      .Build();
    await InitializeWorkspaceAsync(ws);

    var testTask = BeginTest();
    var job = await ReceiveRunCommandAsync();
    await testTask;

    await Assert.That(SelectionCallCount).IsEqualTo(0);
    await Assert.That(job.Command.Executable).IsEqualTo("dotnet");
    await Assert.That(job.Command.Arguments[0]).IsEqualTo("test");
    await Assert.That(job.Command.Arguments).Contains(a => a.Contains("TestAlpha.csproj"));
  }

  [Test]
  public async Task Test_MultipleTestProjectsNoSolution_ShowsPicker()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithProject("TestAlpha", p => p.AsVsTestProject())
      .WithProject("TestBeta", p => p.AsVsTestProject())
      .Build();
    await InitializeWorkspaceAsync(ws);

    var testTask = BeginTest();
    var selection = await ReceiveSelectionAsync(_ => null);
    await testTask;

    await Assert.That(selection.Choices).Contains(c => c.Display.Contains("TestAlpha"));
    await Assert.That(selection.Choices).Contains(c => c.Display.Contains("TestBeta"));
    await Assert.That(SelectionCallCount).IsEqualTo(1);
  }

  [Test]
  public async Task Test_NoTestProjectsFoundNoSolution_DisplaysError()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithProject("AppAlpha")
      .Build();
    await InitializeWorkspaceAsync(ws);

    var testTask = BeginTest();
    var error = await ReceiveDisplayErrorAsync();
    await testTask;

    await Assert.That(error).IsEqualTo("No test projects found");
    await Assert.That(RunCommandNotReceived()).IsTrue();
    await Assert.That(SelectionCallCount).IsEqualTo(0);
  }

  [Test]
  public async Task Test_NoCsprojFilesNoSolution_DisplaysError()
  {
    using var ws = new TempWorkspaceBuilder()
      .SingleFileProject("Scripts/Hello.cs")
      .Build();
    await InitializeWorkspaceAsync(ws);

    var testTask = BeginTest();
    var error = await ReceiveDisplayErrorAsync();
    await testTask;

    await Assert.That(error).IsEqualTo("No project files found");
    await Assert.That(RunCommandNotReceived()).IsTrue();
    await Assert.That(SelectionCallCount).IsEqualTo(0);
  }
}

[InheritsTests]
public sealed class WorkspaceTestNoSolutionSdk10Linux : WorkspaceTestNoSolutionTests<Sdk10LinuxContainer>;