using EasyDotnet.ContainerTests.Docker;
using EasyDotnet.ContainerTests.TestRunner.Fixtures;
using TUnit.Assertions.Exceptions;

namespace EasyDotnet.ContainerTests.TestRunner;

/// <summary>
/// NUnit v3 (VSTest adapter) discovery tests against a host-built, real NUnit assembly.
/// </summary>
public abstract class NUnitV3VsTestDiscoveryTests<TContainer> : TestRunnerTestBase<TContainer>
  where TContainer : ServerContainer, new()
{
  private const string ManyNUnitCases = """
    using NUnit.Framework;

    namespace Sample.NUnitV3Many;

    [TestFixture]
    public class ManyTests
    {
        [Test]
        public void TestMethod([Range(1, 1000)] int p) => Assert.Pass();
    }
    """;

  [Test]
  public async Task Discover_MultipleNamespacesInOneFile_EachAppearsAsItsOwnLeafNamespace()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.NUnitV3MultiNs")
      .WithFramework(TestFrameworkKind.NUnitV3VsTest)
      .WithFile("MultiNs.cs", TestFixtures.NUnitBlockNamespaces)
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
  public async Task Discover_TestCaseParameterized_ProducesTheoryGroupWithSubcases()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.NUnitV3Params")
      .WithFramework(TestFrameworkKind.NUnitV3VsTest)
      .WithFile("Rows.cs", TestFixtures.NUnitTestCase)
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
  public async Task Discover_TestCaseWithComplexArgs_EachRowSurvivesAsSubcase()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.NUnitV3ComplexArgs")
      .WithFramework(TestFrameworkKind.NUnitV3VsTest)
      .WithFile("Rows.cs", TestFixtures.NUnitComplexArgs)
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
  public async Task Discover_TestCaseSource_ProducesTheoryGroupWithSubcases()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.NUnitV3TestCaseSource")
      .WithFramework(TestFrameworkKind.NUnitV3VsTest)
      .WithFile("Rows.cs", TestFixtures.NUnitTestCaseSource)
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
  public async Task Run_LargeParameterizedSuite_ReportsResultsViaBatches()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.NUnitV3Many")
      .WithFramework(TestFrameworkKind.NUnitV3VsTest)
      .WithFile("ManyTests.cs", ManyNUnitCases)
      .Build();

    await InitializeTestRunnerAsync(fixture);

    var project = await Assert.That(NodesOfType(NodeTypeNames.Project)).HasSingleItem();
    var subcases = NodesOfType(NodeTypeNames.Subcase).ToList();
    await Assert.That(subcases.Count).IsEqualTo(1000);

    var batchNotificationsBeforeRun = BatchStatusNotificationCount;
    var batchedUpdatesBeforeRun = BatchedStatusUpdateCount;

    await BeginCall(Container.Rpc.TestRunnerRunAsync(project.Id), TimeSpan.FromMinutes(2));

    await Assert.That(BatchStatusNotificationCount > batchNotificationsBeforeRun).IsTrue().Because("Expected the run to emit batched status notifications.");

    await Assert.That(BatchedStatusUpdateCount - batchedUpdatesBeforeRun >= subcases.Count).IsTrue().Because("Expected at least one batched terminal status update per test case.");

    foreach (var subcase in subcases)
    {
      await Assert.That(LastStatusKind.TryGetValue(subcase.Id, out var status)).IsTrue().Because($"Missing status for {subcase.DisplayName}");
      await Assert.That(status).IsEqualTo("Passed");
    }

    var runnerStatus = LastRunnerStatus;
    await Assert.That(runnerStatus).IsNotNull();
    await Assert.That(runnerStatus.IsLoading).IsFalse();
    await Assert.That(runnerStatus.TotalPassed).IsEqualTo(1000);
    await Assert.That(runnerStatus.TotalFailed).IsEqualTo(0);
  }

  [Test]
  [Skip("NUnit has no standard attribute to override the display name of a plain [Test]. " +
               "Per-case names are only configurable via [TestCase(TestName=...)] or TestCaseSource, " +
               "both of which are covered by the parameterised-tests bucket.")]
  public void Discover_TestWithCustomDisplayName_SurfacesDisplayNameOnMethodNode() { }

  private string DumpNodes() =>
    string.Join("\n", Nodes.Values
      .OrderBy(n => n.Id)
      .Select(n => $"  [{n.Type.Type}] {n.Id} (display='{n.DisplayName}', parent={n.ParentId})"));
}

[InheritsTests]
public sealed class NUnitV3VsTestDiscoverySdk10Linux : NUnitV3VsTestDiscoveryTests<Sdk10LinuxContainer>;