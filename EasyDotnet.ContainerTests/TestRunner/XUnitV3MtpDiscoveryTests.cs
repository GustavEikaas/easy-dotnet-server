using EasyDotnet.ContainerTests.Docker;
using EasyDotnet.ContainerTests.TestRunner.Fixtures;
using TUnit.Assertions.Exceptions;

namespace EasyDotnet.ContainerTests.TestRunner;

/// <summary>
/// xUnit v3 (MTP adapter) discovery tests against a host-built, real xUnit v3
/// executable bind-mounted into the container.
/// </summary>
public abstract class XUnitV3MtpDiscoveryTests<TContainer> : TestRunnerTestBase<TContainer>
  where TContainer : ServerContainer, new()
{
  [Test]
  public async Task Discover_MultipleNamespacesInOneFile_EachAppearsAsItsOwnLeafNamespace()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.XUnitV3MultiNs")
      .WithFramework(TestFrameworkKind.XUnitV3Mtp)
      .WithFile("MultiNs.cs", TestFixtures.XUnitBlockNamespaces)
      .Build();

    await InitializeTestRunnerAsync(fixture);

    await Assert.That(NodesOfType(NodeTypeNames.Project)).HasSingleItem();

    var leafNamespaces = NodesOfType(NodeTypeNames.Namespace)
      .Where(n => Children(n.Id).Any(c => c.Type.Type == NodeTypeNames.TestClass))
      .OrderBy(n => n.DisplayName, StringComparer.Ordinal)
      .ToList();

    await Assert.That(leafNamespaces.Count).IsEqualTo(2);
    await Assert.That(leafNamespaces[0].DisplayName).IsEqualTo("N1");
    await Assert.That(leafNamespaces[1].DisplayName).IsEqualTo("N2");

    foreach (var ns in leafNamespaces)
    {
      var classes = Children(ns.Id).Where(c => c.Type.Type == NodeTypeNames.TestClass).ToList();
      await Assert.That(classes).HasSingleItem();
      var methods = Children(classes[0].Id).Where(c => c.Type.Type == NodeTypeNames.TestMethod).ToList();
      await Assert.That(methods).HasSingleItem();
      await Assert.That(methods[0].DisplayName).IsEqualTo("M");
    }
  }

  [Test]
  [Skip("xUnit v3 1.0.1 does not emit FilePath / LineStart on MTP TestNodeUpdate, " +
               "so TestClass / TestMethod nodes come through with FilePath=null. Revisit when " +
               "xunit.v3 starts populating source location metadata in its MTP output.")]
  public async Task Discover_TestClassAndMethod_ReportCorrectSourceLocations()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.XUnitV3Location")
      .WithFramework(TestFrameworkKind.XUnitV3Mtp)
      .WithFile("Loc.cs", TestFixtures.XUnitLocationMarker)
      .Build();

    await InitializeTestRunnerAsync(fixture);

    var locPath = Path.Combine(fixture.ProjectDir, "Loc.cs");
    var testClass = await Assert.That(NodesOfType(NodeTypeNames.TestClass)).HasSingleItem(n => n.DisplayName == "C");

    await Assert.That(testClass.FilePath).IsEqualTo(locPath);
    await Assert.That(testClass.SignatureLine).IsEqualTo(TestFixtures.XUnitLocationLines.ClassSignature);
    await Assert.That(testClass.BodyStartLine).IsEqualTo(TestFixtures.XUnitLocationLines.ClassBodyStart);
    await Assert.That(testClass.EndLine).IsEqualTo(TestFixtures.XUnitLocationLines.ClassEnd);

    var method = await Assert.That(NodesOfType(NodeTypeNames.TestMethod)).HasSingleItem(n => n.DisplayName == "M");
    await Assert.That(method.FilePath).IsEqualTo(locPath);
    await Assert.That(method.SignatureLine).IsEqualTo(TestFixtures.XUnitLocationLines.MethodSignature);
    await Assert.That(method.BodyStartLine).IsEqualTo(TestFixtures.XUnitLocationLines.MethodBodyStart);
    await Assert.That(method.EndLine).IsEqualTo(TestFixtures.XUnitLocationLines.MethodEnd);
  }

  [Test]
  public async Task Discover_InlineDataTheory_ProducesTheoryGroupWithSubcases()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.XUnitV3Params")
      .WithFramework(TestFrameworkKind.XUnitV3Mtp)
      .WithFile("Rows.cs", TestFixtures.XUnitInlineData)
      .Build();

    await InitializeTestRunnerAsync(fixture);

    var testClass = await Assert.That(NodesOfType(NodeTypeNames.TestClass)).HasSingleItem(n => n.DisplayName == "Rows");

    var theoryGroup = Children(testClass.Id)
      .SingleOrDefault(n => n.Type.Type == NodeTypeNames.TheoryGroup && n.DisplayName == "M")
      ?? throw new AssertionException(
        $"Expected a TheoryGroup named 'M' as the only child of TestClass 'Rows'. Node dump:\n{DumpNodes()}");

    var subcases = Children(theoryGroup.Id)
      .Where(n => n.Type.Type == NodeTypeNames.Subcase)
      .ToList();

    await Assert.That(subcases.Count).IsEqualTo(2);
  }

  [Test]
  public async Task Discover_InlineDataWithComplexArgs_EachRowSurvivesAsSubcase()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.XUnitV3ComplexArgs")
      .WithFramework(TestFrameworkKind.XUnitV3Mtp)
      .WithFile("Rows.cs", TestFixtures.XUnitComplexArgs)
      .Build();

    await InitializeTestRunnerAsync(fixture);

    var testClass = await Assert.That(NodesOfType(NodeTypeNames.TestClass)).HasSingleItem(n => n.DisplayName == "Rows");
    var theoryGroup = Children(testClass.Id)
      .SingleOrDefault(n => n.Type.Type == NodeTypeNames.TheoryGroup && n.DisplayName == "M")
      ?? throw new AssertionException(
        $"Expected a TheoryGroup named 'M'. Node dump:\n{DumpNodes()}");

    var subcases = Children(theoryGroup.Id).Where(n => n.Type.Type == NodeTypeNames.Subcase).ToList();
    await Assert.That(subcases.Count).IsEqualTo(3);
  }

  [Test]
  public async Task Discover_MemberDataTheory_ProducesTheoryGroupWithSubcases()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.XUnitV3MemberData")
      .WithFramework(TestFrameworkKind.XUnitV3Mtp)
      .WithFile("Rows.cs", TestFixtures.XUnitMemberData)
      .Build();

    await InitializeTestRunnerAsync(fixture);

    var testClass = await Assert.That(NodesOfType(NodeTypeNames.TestClass)).HasSingleItem(n => n.DisplayName == "Rows");
    var theoryGroup = Children(testClass.Id)
      .SingleOrDefault(n => n.Type.Type == NodeTypeNames.TheoryGroup && n.DisplayName == "M")
      ?? throw new AssertionException(
        $"Expected a TheoryGroup named 'M'. Node dump:\n{DumpNodes()}");

    var subcases = Children(theoryGroup.Id).Where(n => n.Type.Type == NodeTypeNames.Subcase).ToList();
    await Assert.That(subcases.Count).IsEqualTo(2);
  }

  [Test]
  public async Task Discover_FactWithCustomDisplayName_SurfacesDisplayNameOnMethodNode()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.XUnitV3CustomName")
      .WithFramework(TestFrameworkKind.XUnitV3Mtp)
      .WithFile("CustomName.cs", TestFixtures.XUnitCustomDisplayName)
      .Build();

    await InitializeTestRunnerAsync(fixture);

    var method = await Assert.That(NodesOfType(NodeTypeNames.TestMethod)).HasSingleItem();
    await Assert.That(method.DisplayName).IsEqualTo("custom fact name");
  }

  [Test]
  public async Task Run_SlowSuite_ReportsQueuedThenRunningBeforeTerminalStatus()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.XUnitV3Slow")
      .WithFramework(TestFrameworkKind.XUnitV3Mtp)
      .WithFile("SlowTests.cs", TestFixtures.XUnitSlowTests)
      .Build();

    await InitializeTestRunnerAsync(fixture);

    var project = await Assert.That(NodesOfType(NodeTypeNames.Project)).HasSingleItem();
    var methods = NodesOfType(NodeTypeNames.TestMethod).ToList();
    await Assert.That(methods.Count).IsEqualTo(3);

    await BeginCall(Container.Rpc.TestRunnerRunAsync(project.Id), TimeSpan.FromMinutes(2));

    var methodWithRunning = methods.FirstOrDefault(method =>
      StatusHistory.TryGetValue(method.Id, out var history) &&
      HistoryContainsInOrder(history, "Queued", "Running", "Passed"));

    await Assert.That(methodWithRunning).IsNotNull();
  }

  [Test]
  public async Task Run_SingleTestMethod_RunsThatLeafAndLeavesSiblingsUntouched()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.XUnitV3SingleLeaf")
      .WithFramework(TestFrameworkKind.XUnitV3Mtp)
      .WithFile("SlowTests.cs", TestFixtures.XUnitSlowTests)
      .Build();

    await InitializeTestRunnerAsync(fixture);

    var methods = NodesOfType(NodeTypeNames.TestMethod).ToList();
    await Assert.That(methods.Count).IsEqualTo(3);

    var target = await Assert.That(methods).HasSingleItem(m => m.DisplayName == "A");

    await BeginCall(Container.Rpc.TestRunnerRunAsync(target.Id), TimeSpan.FromMinutes(2));

    // The leaf we asked for must run end-to-end. This is the path that regressed:
    // running a single discovered leaf re-discovers, then RunNodesAsync executes only
    // that node — before the fix it could bail after discovery with no run at all.
    await Assert.That(StatusHistory.TryGetValue(target.Id, out var history) &&
        HistoryContainsInOrder(history, "Queued", "Running", "Passed")).IsTrue().Because($"Expected {target.DisplayName} to go Queued→Running→Passed. Node dump:\n{DumpNodes()}");

    // The other two leaves were not in the run set, so they must never have started.
    foreach (var sibling in methods.Where(m => m.Id != target.Id))
    {
      await Assert.That(LastStatusKind.TryGetValue(sibling.Id, out var kind) && kind is "Running" or "Passed" or "Failed").IsFalse().Because($"Sibling {sibling.DisplayName} should not have run, but saw status '{kind}'.");
    }
  }

  [Test]
  public async Task Run_MultipleLeafIds_RunsExactlyThoseLeavesInOneCall()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.XUnitV3MultiLeaf")
      .WithFramework(TestFrameworkKind.XUnitV3Mtp)
      .WithFile("SlowTests.cs", TestFixtures.XUnitSlowTests)
      .Build();

    await InitializeTestRunnerAsync(fixture);

    var methods = NodesOfType(NodeTypeNames.TestMethod).ToList();
    await Assert.That(methods.Count).IsEqualTo(3);

    var targets = methods.Where(m => m.DisplayName is "A" or "C").ToList();
    var skipped = await Assert.That(methods).HasSingleItem(m => m.DisplayName == "B");

    await BeginCall(Container.Rpc.TestRunnerRunManyAsync(targets.Select(t => t.Id)), TimeSpan.FromMinutes(2));

    foreach (var target in targets)
    {
      await Assert.That(StatusHistory.TryGetValue(target.Id, out var history) &&
          HistoryContainsInOrder(history, "Queued", "Running", "Passed")).IsTrue().Because($"Expected {target.DisplayName} to go Queued→Running→Passed. Node dump:\n{DumpNodes()}");
    }

    await Assert.That(LastStatusKind.TryGetValue(skipped.Id, out var kind) && kind is "Queued" or "Running" or "Passed" or "Failed").IsFalse().Because($"B was not requested and should not have run, but saw status '{kind}'.");

    await Assert.That(LastRunnerStatus).IsNotNull();
    await Assert.That(LastRunnerStatus!.TotalPassed).IsEqualTo(2);
  }

  private string DumpNodes() =>
    string.Join("\n", Nodes.Values
      .OrderBy(n => n.Id)
      .Select(n => $"  [{n.Type.Type}] {n.Id} (display='{n.DisplayName}', parent={n.ParentId})"));

  private static bool HistoryContainsInOrder(IEnumerable<string> history, params string[] expected)
  {
    var index = 0;
    foreach (var status in history)
    {
      if (status != expected[index]) continue;
      index++;
      if (index == expected.Length) return true;
    }

    return false;
  }
}

[InheritsTests]
public sealed class XUnitV3MtpDiscoverySdk10Linux : XUnitV3MtpDiscoveryTests<Sdk10LinuxContainer>;