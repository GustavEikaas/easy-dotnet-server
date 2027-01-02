using EasyDotnet.ContainerTests.Docker;
using EasyDotnet.ContainerTests.Scaffold;

namespace EasyDotnet.ContainerTests.Workspace.Build;

/// <summary>
/// Verifies quickfix-mode build behavior for workspace/build:
///   1. Clean build => success message, no quickfix notifications.
///   2. Warning-only build => quickfix/set-silent + success-with-warning-count message.
///   3. Error build => quickfix/set + failure summary displayError.
/// </summary>
public abstract class WorkspaceBuildQuickfixTests<TContainer> : WorkspaceBuildTestBase<TContainer>
  where TContainer : ServerContainer, new()
{
  [Test]
  public async Task Build_QuickfixMode_WhenBuildSucceeds_DisplaysSuccessWithoutQuickFix()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithProject("AppAlpha")
      .Build();
    await InitializeWorkspaceAsync(ws);

    var buildTask = BeginBuild();
    var message = await ReceiveDisplayMessageAsync();
    await buildTask;

    await Assert.That(message).IsEqualTo("Build succeeded.");
    await Assert.That(QuickFixSetNotReceived()).IsTrue().Because("quickfix/set must not be sent for clean builds");
    await Assert.That(QuickFixSetSilentNotReceived()).IsTrue().Because("quickfix/set-silent must not be sent for clean builds");
    await Assert.That(RunCommandNotReceived()).IsTrue().Because("runCommandManaged must not be called in quickfix mode");
  }

  [Test]
  public async Task Build_QuickfixMode_WhenBuildHasWarnings_UsesSilentQuickFixAndSuccessMessage()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithProject("AppAlpha")
      .Build();
    await InitializeWorkspaceAsync(ws);
    ws.Project("AppAlpha").WriteBuildWarningFixture();

    var buildTask = BeginBuild();
    var warnings = await ReceiveQuickFixSetSilentAsync();
    var message = await ReceiveDisplayMessageAsync();
    await buildTask;

    await Assert.That(warnings).IsNotEmpty();
    await Assert.That(warnings).All(item => item.Type == TestQuickFixItemType.Warning);
    await Assert.That(message).StartsWith("Build succeeded");
    await Assert.That(message).Contains("warning(s)");

    await Assert.That(QuickFixSetNotReceived()).IsTrue().Because("quickfix/set must not be sent for warning-only builds");
    await Assert.That(RunCommandNotReceived()).IsTrue().Because("runCommandManaged must not be called in quickfix mode");
  }

  [Test]
  public async Task Build_QuickfixMode_WhenBuildFails_SetsQuickFixAndDisplaysFailureSummary()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithProject("AppAlpha")
      .Build();
    await InitializeWorkspaceAsync(ws);
    ws.Project("AppAlpha").WriteBuildErrorFixture();

    var buildTask = BeginBuild();
    var items = await ReceiveQuickFixSetAsync();
    var error = await ReceiveDisplayErrorAsync();
    await buildTask;

    await Assert.That(items).IsNotEmpty();
    await Assert.That(items).Contains(item => item.Type == TestQuickFixItemType.Error);
    await Assert.That(error).StartsWith("Build FAILED");

    await Assert.That(QuickFixSetSilentNotReceived()).IsTrue().Because("quickfix/set-silent must not be sent for failed builds");
    await Assert.That(RunCommandNotReceived()).IsTrue().Because("runCommandManaged must not be called in quickfix mode");
  }
}

[InheritsTests]
public sealed class WorkspaceBuildQuickfixSdk10Linux : WorkspaceBuildQuickfixTests<Sdk10LinuxContainer>;