using EasyDotnet.ContainerTests.Docker;
using EasyDotnet.ContainerTests.TestRunner.Fixtures;
using TUnit.Assertions.Exceptions;

namespace EasyDotnet.ContainerTests.TestRunner;

/// <summary>
/// TUnit discovery tests via the MTP adapter against a host-built, real TUnit executable
/// bind-mounted into the container.
///
/// Covers the same two bug classes as the MSTest batch but through the MTP code path:
///   - Block-scoped namespaces inside a single file are each represented by their own node.
///   - Parameterised tests (<c>[Arguments]</c>) surface as Subcases under a TheoryGroup.
/// </summary>
public abstract class TUnitMtpDiscoveryTests<TContainer> : TestRunnerTestBase<TContainer>
  where TContainer : ServerContainer, new()
{
  [Test]
  public async Task Discover_MultipleNamespacesInOneFile_EachAppearsAsItsOwnLeafNamespace()
  {
    // Project root namespace is "Sample.TUnitMultiNs", tests live in Sample.Block.N1 / N2.
    // Only the leading "Sample" segment overlaps with the root, so the "Block" level
    // survives and gets collapsed into its descendants.
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.TUnitMultiNs")
      .WithFramework(TestFrameworkKind.TUnitMtp)
      .WithFile("MultiNs.cs", TestFixtures.TUnitBlockNamespaces)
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
      .WithName("Sample.TUnitLocation")
      .WithFramework(TestFrameworkKind.TUnitMtp)
      .WithFile("Loc.cs", TestFixtures.TUnitLocationMarker)
      .Build();

    await InitializeTestRunnerAsync(fixture);

    var locPath = Path.Combine(fixture.ProjectDir, "Loc.cs");
    var testClass = await Assert.That(NodesOfType(NodeTypeNames.TestClass)).HasSingleItem(n => n.DisplayName == "C");

    await Assert.That(testClass.FilePath).IsEqualTo(locPath);
    await Assert.That(testClass.SignatureLine).IsEqualTo(TestFixtures.TUnitLocationLines.ClassSignature);
    await Assert.That(testClass.BodyStartLine).IsEqualTo(TestFixtures.TUnitLocationLines.ClassBodyStart);
    await Assert.That(testClass.EndLine).IsEqualTo(TestFixtures.TUnitLocationLines.ClassEnd);

    var method = await Assert.That(NodesOfType(NodeTypeNames.TestMethod)).HasSingleItem(n => n.DisplayName == "M");
    await Assert.That(method.FilePath).IsEqualTo(locPath);
    await Assert.That(method.SignatureLine).IsEqualTo(TestFixtures.TUnitLocationLines.MethodSignature);
    await Assert.That(method.BodyStartLine).IsEqualTo(TestFixtures.TUnitLocationLines.MethodBodyStart);
    await Assert.That(method.EndLine).IsEqualTo(TestFixtures.TUnitLocationLines.MethodEnd);
  }

  [Test]
  public async Task Discover_ArgumentsParameterizedTest_ProducesTheoryGroupWithSubcases()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.TUnitParams")
      .WithFramework(TestFrameworkKind.TUnitMtp)
      .WithFile("Rows.cs", TestFixtures.TUnitParameterized)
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
  public async Task Discover_TestWithCustomDisplayName_SurfacesDisplayNameOnMethodNode()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.TUnitCustomName")
      .WithFramework(TestFrameworkKind.TUnitMtp)
      .WithFile("CustomName.cs", TestFixtures.TUnitCustomDisplayName)
      .Build();

    await InitializeTestRunnerAsync(fixture);

    var method = await Assert.That(NodesOfType(NodeTypeNames.TestMethod)).HasSingleItem();
    await Assert.That(method.DisplayName).IsEqualTo("custom test name");
  }

  [Test]
  public async Task Discover_ClassWithPrimaryConstructorArgument_ProducesCorrectDisplayName()
  {
    const string expectedClassName = "SomeValueTests";

    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.TUnitPrimaryConstructor")
      .WithFramework(TestFrameworkKind.TUnitMtp)
      .WithFile("TUnitPrimaryConstructor.cs", TestFixtures.TUnitPrimaryConstructorClass)
      .Build();

    await InitializeTestRunnerAsync(fixture);

    var testClass = await Assert.That(NodesOfType(NodeTypeNames.TestClass)).HasSingleItem();
    await Assert.That(testClass.DisplayName).IsEqualTo(expectedClassName);
  }

  private string DumpNodes() =>
    string.Join("\n", Nodes.Values
      .OrderBy(n => n.Id)
      .Select(n => $"  [{n.Type.Type}] {n.Id} (display='{n.DisplayName}', parent={n.ParentId})"));
}

[InheritsTests]
public sealed class TUnitMtpDiscoverySdk10Linux : TUnitMtpDiscoveryTests<Sdk10LinuxContainer>;