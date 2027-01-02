using EasyDotnet.ContainerTests.Docker;
using EasyDotnet.ContainerTests.TestRunner.Fixtures;
using TUnit.Assertions.Exceptions;

namespace EasyDotnet.ContainerTests.TestRunner;

/// <summary>
/// xUnit v2 (VSTest adapter) discovery tests against a host-built, real xUnit assembly
/// bind-mounted into the container. Versions match <c>EasyDotnet.IntegrationTests</c>
/// (xunit 2.9.2 + xunit.runner.visualstudio 2.8.2).
/// </summary>
public abstract class XUnitV2VsTestDiscoveryTests<TContainer> : TestRunnerTestBase<TContainer>
  where TContainer : ServerContainer, new()
{
  [Test]
  public async Task Discover_MultipleNamespacesInOneFile_EachAppearsAsItsOwnLeafNamespace()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.XUnitV2MultiNs")
      .WithFramework(TestFrameworkKind.XUnitV2VsTest)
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
  public async Task Discover_TestClassAndMethod_ReportCorrectSourceLocations()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.XUnitV2Location")
      .WithFramework(TestFrameworkKind.XUnitV2VsTest)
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
      .WithName("Sample.XUnitV2Params")
      .WithFramework(TestFrameworkKind.XUnitV2VsTest)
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
      .WithName("Sample.XUnitV2ComplexArgs")
      .WithFramework(TestFrameworkKind.XUnitV2VsTest)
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
      .WithName("Sample.XUnitV2MemberData")
      .WithFramework(TestFrameworkKind.XUnitV2VsTest)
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
      .WithName("Sample.XUnitV2CustomName")
      .WithFramework(TestFrameworkKind.XUnitV2VsTest)
      .WithFile("CustomName.cs", TestFixtures.XUnitCustomDisplayName)
      .Build();

    await InitializeTestRunnerAsync(fixture);

    var method = await Assert.That(NodesOfType(NodeTypeNames.TestMethod)).HasSingleItem();
    await Assert.That(method.DisplayName).IsEqualTo("custom fact name");
  }

  [Test]
  public async Task Discover_FSharpMixedDottedAndPlainFactNames_DiscoversBothMethods()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.FSharpXUnitV2DottedNames")
      .WithFramework(TestFrameworkKind.XUnitV2VsTestFSharp)
      .WithFile("Tests.fs", TestFixtures.FSharpXUnitMixedDottedNames)
      .Build();

    await InitializeTestRunnerAsync(fixture);

    var methods = NodesOfType(NodeTypeNames.TestMethod).ToList();
    await Assert.That(methods.Count == 2).IsTrue().Because($"Expected two F# xUnit facts to be discovered. Node dump:\n{DumpNodes()}");
  }

  [Test]
  public async Task Run_SlowSuite_ReportsQueuedThenRunningBeforeTerminalStatus()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.XUnitV2Slow")
      .WithFramework(TestFrameworkKind.XUnitV2VsTest)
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
  public async Task SyncFile_OnFSharpFile_KeepsNodesAndRunStillReportsResults()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.FSharpXUnitV2SyncRun")
      .WithFramework(TestFrameworkKind.XUnitV2VsTestFSharp)
      .WithFile("Tests.fs", TestFixtures.FSharpXUnitMixedDottedNames)
      .Build();

    await InitializeTestRunnerAsync(fixture);

    await Assert.That(NodesOfType(NodeTypeNames.TestMethod).Count()).IsEqualTo(2);

    // The Roslyn source locator is C#-only, so syncing an .fs file finds no methods.
    // The server must NOT treat that as "every test was deleted" and wipe the nodes —
    // that regression made a subsequent run bail with nothing to execute.
    var fsPath = Path.Combine(fixture.ProjectDir, "Tests.fs");
    await Container.Rpc.TestRunnerSyncFileAsync(fsPath, TestFixtures.FSharpXUnitMixedDottedNames, version: 1);

    await Assert.That(NodesOfType(NodeTypeNames.TestMethod).Count() == 2).IsTrue().Because($"syncFile on an .fs file must not remove discovered nodes. Node dump:\n{DumpNodes()}");

    // And a run after the sync must still discover + execute the tests.
    var project = await Assert.That(NodesOfType(NodeTypeNames.Project)).HasSingleItem();
    await BeginCall(Container.Rpc.TestRunnerRunAsync(project.Id), TimeSpan.FromMinutes(2));

    foreach (var method in NodesOfType(NodeTypeNames.TestMethod))
      await Assert.That(LastStatusKind.TryGetValue(method.Id, out var kind) && kind == "Passed").IsTrue().Because(
        $"Expected F# test {method.DisplayName} to pass after syncFile. Node dump:\n{DumpNodes()}");
  }

  [Test]
  public async Task Run_ProjectWithFailingTest_ReportsFailedLeafAndAggregatesToParent()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.XUnitV2PassFail")
      .WithFramework(TestFrameworkKind.XUnitV2VsTest)
      .WithFile("Cases.cs", TestFixtures.XUnitPassingAndFailing)
      .Build();

    await InitializeTestRunnerAsync(fixture);

    var project = await Assert.That(NodesOfType(NodeTypeNames.Project)).HasSingleItem();
    var testClass = await Assert.That(NodesOfType(NodeTypeNames.TestClass)).HasSingleItem(n => n.DisplayName == "Cases");
    var passes = await Assert.That(NodesOfType(NodeTypeNames.TestMethod)).HasSingleItem(n => n.DisplayName == "Passes");
    var fails = await Assert.That(NodesOfType(NodeTypeNames.TestMethod)).HasSingleItem(n => n.DisplayName == "Fails");

    await BeginCall(Container.Rpc.TestRunnerRunAsync(project.Id), TimeSpan.FromMinutes(2));

    await Assert.That(LastStatusKind.GetValueOrDefault(passes.Id)).IsEqualTo("Passed");
    await Assert.That(LastStatusKind.GetValueOrDefault(fails.Id)).IsEqualTo("Failed");

    // A single failing child must drag the parent class aggregate to Failed.
    await Assert.That(LastStatusKind.GetValueOrDefault(testClass.Id)).IsEqualTo("Failed");

    await Assert.That(LastRunnerStatus).IsNotNull();
    await Assert.That(LastRunnerStatus!.TotalPassed).IsEqualTo(1);
    await Assert.That(LastRunnerStatus.TotalFailed).IsEqualTo(1);
  }

  [Test]
  public async Task RunSolution_AfterTestRemovedFromSource_PrunesStaleTestAndRunsSurvivor()
  {
    const string twoMethods = """
      using Xunit;

      namespace Sample.SolutionPrune;

      public class C
      {
          [Fact]
          public void Keep() => Assert.True(true);

          [Fact]
          public void Removed() => Assert.True(true);
      }
      """;

    const string onlyKeep = """
      using Xunit;

      namespace Sample.SolutionPrune;

      public class C
      {
          [Fact]
          public void Keep() => Assert.True(true);
      }
      """;

    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.XUnitV2SolutionPrune")
      .WithFramework(TestFrameworkKind.XUnitV2VsTest)
      .WithFile("Tests.cs", twoMethods)
      .Build();

    await InitializeTestRunnerAsync(fixture);

    // Both tests are discovered from the freshly built DLL at open time.
    var keep = await Assert.That(NodesOfType(NodeTypeNames.TestMethod)).HasSingleItem(n => n.DisplayName == "Keep");
    await Assert.That(NodesOfType(NodeTypeNames.TestMethod)).HasSingleItem(n => n.DisplayName == "Removed");

    // Delete one test from source without re-discovering. The node is now stale: still
    // in the tree (and the on-disk DLL), but gone from source.
    await File.WriteAllTextAsync(Path.Combine(fixture.ProjectDir, "Tests.cs"), onlyKeep);

    // Running the whole solution must rebuild + re-discover, pruning the removed test
    // before the run. Before the fix the solution path skipped discovery, so "Removed"
    // lingered with no status while the run executed the stale node set.
    var solution = await Assert.That(NodesOfType(NodeTypeNames.Solution)).HasSingleItem();
    await BeginCall(Container.Rpc.TestRunnerRunAsync(solution.Id), TimeSpan.FromMinutes(2));

    var survivors = NodesOfType(NodeTypeNames.TestMethod).ToList();
    await Assert.That(survivors.Count == 1 && survivors[0].DisplayName == "Keep").IsTrue().Because($"Expected only 'Keep' to remain after the solution run. Node dump:\n{DumpNodes()}");
    await Assert.That(LastStatusKind.GetValueOrDefault(keep.Id)).IsEqualTo("Passed");
  }

  [Test]
  public async Task Run_IdsAcrossNamespacesWithNestedAndUnknownIds_RunsEachRequestedLeafOnce()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.XUnitV2MultiNode")
      .WithFramework(TestFrameworkKind.XUnitV2VsTest)
      .WithFile("MultiNs.cs", TestFixtures.XUnitBlockNamespaces)
      .Build();

    await InitializeTestRunnerAsync(fixture);

    var c1 = await Assert.That(NodesOfType(NodeTypeNames.TestClass)).HasSingleItem(n => n.DisplayName == "C1");
    var c2 = await Assert.That(NodesOfType(NodeTypeNames.TestClass)).HasSingleItem(n => n.DisplayName == "C2");
    var c1Method = await Assert.That(Children(c1.Id)).HasSingleItem(n => n.Type.Type == NodeTypeNames.TestMethod);
    var c2Method = await Assert.That(Children(c2.Id)).HasSingleItem(n => n.Type.Type == NodeTypeNames.TestMethod);

    // c1Method is covered by c1 and the last id does not exist: neither may break the run
    // nor make a leaf execute twice.
    string[] ids = [c1.Id, c1Method.Id, c2.Id, "does-not-exist"];
    await BeginCall(Container.Rpc.TestRunnerRunManyAsync(ids), TimeSpan.FromMinutes(2));

    await Assert.That(LastStatusKind.GetValueOrDefault(c1Method.Id)).IsEqualTo("Passed");
    await Assert.That(LastStatusKind.GetValueOrDefault(c2Method.Id)).IsEqualTo("Passed");
    await Assert.That(LastStatusKind.GetValueOrDefault(c1.Id)).IsEqualTo("Passed");
    await Assert.That(LastStatusKind.GetValueOrDefault(c2.Id)).IsEqualTo("Passed");

    await Assert.That(LastRunnerStatus).IsNotNull();
    await Assert.That(LastRunnerStatus!.TotalPassed).IsEqualTo(2);
    await Assert.That(LastRunnerStatus.TotalFailed).IsEqualTo(0);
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
public sealed class XUnitV2VsTestDiscoverySdk10Linux : XUnitV2VsTestDiscoveryTests<Sdk10LinuxContainer>;