using System.Threading.Channels;
using EasyDotnet.ContainerTests.Docker;
using EasyDotnet.ContainerTests.Scaffold;
using StreamJsonRpc;

namespace EasyDotnet.ContainerTests.Initialize;

public abstract class InitializeContainerTests<TContainer> : ContainerTestBase<TContainer>
  where TContainer : ServerContainer, new()
{
  private readonly Channel<TestSolutionProjectsLoadedNotification> _projectsLoaded =
    Channel.CreateUnbounded<TestSolutionProjectsLoadedNotification>();

  protected override void ConfigureRpc(JsonRpc rpc) =>
    rpc.AddLocalRpcTarget(new RpcHandlers(this), new JsonRpcTargetOptions { DisposeOnDisconnect = false });

  [Test]
  public async Task Initialize_WithScaffoldedSolution_ReturnsCapabilities()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("ProjectAlpha")
      .WithProject("ProjectBeta")
      .Build();

    var response = await InitializeWorkspaceAsync(ws);


    await Assert.That(response).IsNotNull();
    await Assert.That(response.ServerInfo).IsNotNull();
    await Assert.That(string.IsNullOrWhiteSpace(response.ServerInfo.Name)).IsFalse();
    await Assert.That(Version.TryParse(response.ServerInfo.Version, out _)).IsTrue().Because($"ServerInfo.Version '{response.ServerInfo.Version}' is not a valid version string");
    await Assert.That(response.Capabilities.Routes).IsNotEmpty();
    await Assert.That(response.Capabilities.ServerSentNotifications).IsNotEmpty();
    await Assert.That(response.Capabilities.ServerSentNotifications).Contains("solution/projects-loaded");

    if (Container.SdkMajorVersion == 10)
    {
      await Assert.That(response.Capabilities.SupportsSingleFileExecution).IsTrue();
    }
    else
    {
      await Assert.That(response.Capabilities.SupportsSingleFileExecution).IsFalse();
    }
  }

  [Test]
  public async Task Initialize_WithScaffoldedSolution_NotifiesWhenProjectsLoaded()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("ProjectAlpha")
      .WithProject("ProjectBeta")
      .Build();

    await InitializeWorkspaceAsync(ws);

    await _projectsLoaded.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromMinutes(3));
  }

  [Test]
  public async Task Initialize_WithoutSolution_DoesNotNotifyProjectsLoaded()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithProject("ProjectAlpha")
      .Build();

    await InitializeWorkspaceAsync(ws);

    var readTask = _projectsLoaded.Reader.ReadAsync().AsTask();
    var completed = await Task.WhenAny(readTask, Task.Delay(TimeSpan.FromSeconds(3)));

    await Assert.That(completed).IsNotSameReferenceAs(readTask);
  }

  private sealed record TestSolutionProjectsLoadedNotification();

  private sealed class RpcHandlers(InitializeContainerTests<TContainer> test)
  {
    [JsonRpcMethod("solution/projects-loaded", UseSingleObjectParameterDeserialization = true)]
    public Task SolutionProjectsLoaded(TestSolutionProjectsLoadedNotification notification)
    {
      test._projectsLoaded.Writer.TryWrite(notification);
      return Task.CompletedTask;
    }
  }
}

[InheritsTests]
public sealed class InitializeSdk8Linux : InitializeContainerTests<Sdk8LinuxContainer>;
[InheritsTests]
public sealed class InitializeSdk9Linux : InitializeContainerTests<Sdk9LinuxContainer>;
[InheritsTests]
public sealed class InitializeSdk10Linux : InitializeContainerTests<Sdk10LinuxContainer>;