using EasyDotnet.IntegrationTests.Utils;
using StreamJsonRpc;

namespace EasyDotnet.IntegrationTests.Initialize;

public sealed record TestServerInfo(string Name, string Version);

public sealed record TestInitializeResponse(TestServerInfo ServerInfo, TestServerCapabilities Capabilities);

public sealed record TestServerCapabilities(List<string> Routes, List<string> ServerSentNotifications);

public sealed record TestInitializeRequest(TestClientInfo ClientInfo, TestProjectInfo ProjectInfo);

public sealed record TestProjectInfo(string RootDir);

public sealed record TestClientInfo(string Name, string? Version);

public class InitializeTests
{
  public static readonly TestClientInfo DummyTestInfo = new("test", "3.0.0");

  [Test]
  public async Task InitializeShouldPass()
  {
    using var server = RpcTestServerInstantiator.GetUninitializedStreamServer();

    var res = await server.InvokeWithParameterObjectAsync<TestInitializeResponse>("initialize", new List<TestInitializeRequest>() { new(new TestClientInfo("test", "3.0.0"), new TestProjectInfo(Path.GetTempPath())) });

    await Assert.That(res).IsNotNull();
    await Assert.That(res.ServerInfo).IsNotNull();
    await Assert.That(string.IsNullOrWhiteSpace(res.ServerInfo.Name)).IsFalse().Because("ServerInfo.Name should not be null or empty");
    await Assert.That(Version.TryParse(res.ServerInfo.Version, out _)).IsTrue().Because($"ServerInfo.Version '{res.ServerInfo.Version}' is not a valid version string");
    await Assert.That(res.Capabilities).IsNotNull();
    await Assert.That(res.Capabilities.Routes).IsNotNull();
    await Assert.That(res.Capabilities.Routes).IsNotEmpty();
    await Assert.That(res.Capabilities.Routes).All(route => !string.IsNullOrWhiteSpace(route)).Because("Routes must not contain null or empty values");
    await Assert.That(res.Capabilities.ServerSentNotifications).IsNotNull();
    await Assert.That(res.Capabilities.ServerSentNotifications).IsNotEmpty();
    await Assert.That(res.Capabilities.ServerSentNotifications).Contains("solution/projects-loaded");
    await Assert.That(res.Capabilities.ServerSentNotifications).All(notification => !string.IsNullOrWhiteSpace(notification)).Because("ServerSentNotifications must not contain null or empty values");
  }

  [Test]
  public async Task InitializeWithInvalidClientVersionShouldFail()
  {
    using var server = RpcTestServerInstantiator.GetUninitializedStreamServer();

    var ex = await Assert.ThrowsAsync<RemoteMethodNotFoundException>(async () => await server.InvokeWithParameterObjectAsync<RemoteMethodNotFoundException>("initialize", new List<TestInitializeRequest>() { new(new("test", "abc"), new TestProjectInfo(Path.GetTempPath())) }));

    await Assert.That(ex!.Message).Contains("Unable to find method 'initialize", StringComparison.OrdinalIgnoreCase);
  }

  [Test]
  public async Task InitializeWithInvalidDirectoryShouldFail()
  {
    using var server = RpcTestServerInstantiator.GetUninitializedStreamServer();

    var ex = await Assert.ThrowsAsync<RemoteInvocationException>(async () => await server.InvokeWithParameterObjectAsync<TestInitializeResponse>("initialize", new List<TestInitializeRequest>() { new(DummyTestInfo, new TestProjectInfo("some-path-does-not-exist")) }));

    await Assert.That(ex!.Message).Contains("some-path-does-not-exist", StringComparison.OrdinalIgnoreCase);
  }
}