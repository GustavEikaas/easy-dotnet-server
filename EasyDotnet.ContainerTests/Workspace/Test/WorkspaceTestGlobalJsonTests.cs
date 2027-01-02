using EasyDotnet.ContainerTests.Docker;
using EasyDotnet.ContainerTests.Scaffold;

namespace EasyDotnet.ContainerTests.Workspace.Test;

/// <summary>
/// Verifies that the GlobalJson test runner setting controls the dotnet test argument shape:
///   B1. No global.json (or no MTP runner set) → VsTest form:
///       dotnet test &lt;path&gt; --framework &lt;tfm&gt; --no-restore --no-build
///   B2. global.json with test.runner=Microsoft.Testing.Platform → MTP form:
///       dotnet test --project &lt;path&gt; --no-restore --no-build  (no --framework)
///   B3. workspace/test-solution, no MTP runner → positional solution argument:
///       dotnet test &lt;solutionfile&gt; --no-restore --no-build
///   B4. workspace/test-solution, MTP runner global.json → --solution flag:
///       dotnet test --solution &lt;solutionfile&gt; --no-restore --no-build
///   D2. testArgs appended to solution test command.
/// </summary>
public abstract class WorkspaceTestGlobalJsonTests<TContainer> : WorkspaceTestTestBase<TContainer>
  where TContainer : ServerContainer, new()
{
  [Test]
  public async Task Test_WithVsTestProject_NoGlobalJson_UsesFrameworkFlag()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("TestAlpha", p => p.AsVsTestProject())
      .Build();
    await InitializeWorkspaceAsync(ws);

    var testTask = BeginTest();
    await ReceiveSelectionAsync(req => req.Choices.First(c => c.Display.Contains("TestAlpha")).Id);
    var job = await ReceiveRunCommandAsync();
    await testTask;

    await Assert.That(job.Command.Executable).IsEqualTo("dotnet");
    var args = job.Command.Arguments;
    await Assert.That(args[0]).IsEqualTo("test");
    await Assert.That(args).DoesNotContain("--project");
    await Assert.That(args).Contains(a => a.Contains("TestAlpha.csproj"));
    await Assert.That(args).Contains("--framework");
    await Assert.That(args).Contains("--no-restore");
    await Assert.That(args).Contains("--no-build");
  }

  [Test]
  public async Task Test_WithMtpRunnerGlobalJson_UsesProjectFlag()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("TestAlpha", p => p.AsVsTestProject())
      .WithMtpRunnerGlobalJson()
      .Build();
    await InitializeWorkspaceAsync(ws);

    var testTask = BeginTest();
    await ReceiveSelectionAsync(req => req.Choices.First(c => c.Display.Contains("TestAlpha")).Id);
    var job = await ReceiveRunCommandAsync();
    await testTask;

    await Assert.That(job.Command.Executable).IsEqualTo("dotnet");
    var args = job.Command.Arguments;
    await Assert.That(args[0]).IsEqualTo("test");
    await Assert.That(args).Contains("--project");
    var projectFlagIndex = args.IndexOf("--project");
    await Assert.That(projectFlagIndex >= 0 && projectFlagIndex + 1 < args.Count).IsTrue().Because("Expected --project flag followed by path");
    await Assert.That(args[projectFlagIndex + 1]).Contains("TestAlpha.csproj");
    await Assert.That(args).DoesNotContain("--framework");
    await Assert.That(args).Contains("--no-restore");
    await Assert.That(args).Contains("--no-build");
  }

  [Test]
  public async Task Test_Solution_WithoutMtpRunner_UsesPositionalSolutionArg()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("TestAlpha", p => p.AsVsTestProject())
      .Build();
    await InitializeWorkspaceAsync(ws);

    var testTask = BeginTestSolution();
    var job = await ReceiveRunCommandAsync();
    await testTask;

    await Assert.That(job.Command.Executable).IsEqualTo("dotnet");
    var args = job.Command.Arguments;
    await Assert.That(args[0]).IsEqualTo("test");
    await Assert.That(args).DoesNotContain("--solution");
    await Assert.That(args).Contains(a => a.EndsWith(".slnx"));
    await Assert.That(args).Contains("--no-restore");
    await Assert.That(args).Contains("--no-build");
  }

  [Test]
  public async Task Test_Solution_WithMtpRunnerGlobalJson_UsesSolutionFlag()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("TestAlpha", p => p.AsVsTestProject())
      .WithMtpRunnerGlobalJson()
      .Build();
    await InitializeWorkspaceAsync(ws);

    var testTask = BeginTestSolution();
    var job = await ReceiveRunCommandAsync();
    await testTask;

    await Assert.That(job.Command.Executable).IsEqualTo("dotnet");
    var args = job.Command.Arguments;
    await Assert.That(args[0]).IsEqualTo("test");
    await Assert.That(args).Contains("--solution");
    var solutionFlagIndex = args.IndexOf("--solution");
    await Assert.That(solutionFlagIndex >= 0 && solutionFlagIndex + 1 < args.Count).IsTrue().Because("Expected --solution flag followed by path");
    await Assert.That(args[solutionFlagIndex + 1]).Contains(".slnx");
    await Assert.That(args).Contains("--no-restore");
    await Assert.That(args).Contains("--no-build");
  }

  [Test]
  public async Task Test_WithTestArgs_AppendedToSolutionTestCommand()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("TestAlpha", p => p.AsVsTestProject())
      .Build();
    await InitializeWorkspaceAsync(ws);

    var testTask = BeginTestSolution(testArgs: "--filter Category=Integration");
    var job = await ReceiveRunCommandAsync();
    await testTask;

    var noBuildIndex = job.Command.Arguments.IndexOf("--no-build");
    var filterIndex = CommandArguments.IndexOfSequence(job.Command.Arguments, "--filter", "Category=Integration");
    await Assert.That(filterIndex > noBuildIndex).IsTrue().Because("testArgs must follow --no-build");
  }
}

[InheritsTests]
public sealed class WorkspaceTestGlobalJsonSdk10Linux : WorkspaceTestGlobalJsonTests<Sdk10LinuxContainer>;