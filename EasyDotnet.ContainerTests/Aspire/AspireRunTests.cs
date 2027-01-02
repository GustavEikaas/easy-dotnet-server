using EasyDotnet.ContainerTests.Docker;
using EasyDotnet.ContainerTests.Scaffold;

namespace EasyDotnet.ContainerTests.Aspire;

/// <summary>
/// End-to-end coverage of the Aspire DCP integration through <c>workspace/run</c>:
///   1. An AppHost project (IsAspireHost) is routed to the Aspire host instead of a normal run,
///      and is launched with the <c>DEBUG_SESSION_*</c> environment that points DCP at the
///      in-process DCP server (proves the Aspire host spawned, generated creds, and started Kestrel).
///   2. The injected certificate is valid base64 and the advertised /info document negotiates the
///      baseline protocol + project launch configuration.
/// </summary>
public abstract class AspireRunTests<TContainer> : AspireRunTestBase<TContainer>
  where TContainer : ServerContainer, new()
{
  [Test]
  public async Task Run_AspireHost_LaunchesAppHostWithDebugSessionEnvironment()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("MyAppHost", p => p.AsAspireHost())
      .Build();
    await InitializeWorkspaceAsync(ws);

    // Single runnable project → auto-selected; IsAspireHost routes it through the DCP flow.
    await RunAsync();
    var job = await ReceiveRunCommandAsync();

    var env = job.Command.EnvironmentVariables;
    await Assert.That(env.Keys).Contains("DEBUG_SESSION_PORT");
    await Assert.That(env.Keys).Contains("DEBUG_SESSION_TOKEN");
    await Assert.That(env.Keys).Contains("DEBUG_SESSION_SERVER_CERTIFICATE");
    await Assert.That(env.Keys).Contains("DEBUG_SESSION_INFO");

    // host:port form (e.g. "localhost:36593"), required by Aspire's dashboard env handler.
    var sessionEndpoint = env["DEBUG_SESSION_PORT"].Split(':');
    await Assert.That(sessionEndpoint[0]).IsEqualTo("localhost");
    await Assert.That(sessionEndpoint.Length == 2 && int.TryParse(sessionEndpoint[1], out var port) && port > 0).IsTrue().Because($"DEBUG_SESSION_PORT should be 'localhost:<port>', was '{env["DEBUG_SESSION_PORT"]}'");
    await Assert.That(env["DEBUG_SESSION_TOKEN"]).IsNotEmpty();

    // Cert is base64-encoded DER (matches the reference extension's x509.raw form).
    var certBytes = Convert.FromBase64String(env["DEBUG_SESSION_SERVER_CERTIFICATE"]);
    await Assert.That(certBytes).IsNotEmpty();

    // /info negotiates the baseline protocol and the project launch configuration.
    await Assert.That(env["DEBUG_SESSION_INFO"]).Contains("2024-03-03");
    await Assert.That(env["DEBUG_SESSION_INFO"]).Contains("project");

    // The launch targets the AppHost project.
    await Assert.That(job.Command.WorkingDirectory).Contains("MyAppHost");
  }
}

[InheritsTests]
public sealed class AspireRunSdk10Linux : AspireRunTests<Sdk10LinuxContainer>;