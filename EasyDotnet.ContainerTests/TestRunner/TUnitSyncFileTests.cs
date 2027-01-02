using EasyDotnet.ContainerTests.Docker;
using EasyDotnet.ContainerTests.TestRunner.Fixtures;
using TUnit.Assertions.Exceptions;

namespace EasyDotnet.ContainerTests.TestRunner;

/// <summary>
/// <c>testrunner/syncFile</c> tracks edits to an already-discovered file and returns
/// the new 0-based positions so the client can move test signs without re-discovering.
/// TUnit (MTP) is used as the vehicle; the endpoint itself is framework-agnostic
/// (it re-parses the file via Roslyn), so passing here gives coverage for every
/// framework whose discovery populates <c>FilePath</c> on TestClass/TestMethod nodes.
/// </summary>
public abstract class TUnitSyncFileTests<TContainer> : TestRunnerTestBase<TContainer>
  where TContainer : ServerContainer, new()
{
  [Test]
  public async Task SyncFile_AfterInsertingLeadingBlankLines_UpdatesClassAndMethodPositions()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.TUnitSyncFile")
      .WithFramework(TestFrameworkKind.TUnitMtp)
      .WithFile("Loc.cs", TestFixtures.TUnitLocationMarker)
      .Build();

    await InitializeTestRunnerAsync(fixture);

    var locPath = Path.Combine(fixture.ProjectDir, "Loc.cs");
    var testClass = await Assert.That(NodesOfType(NodeTypeNames.TestClass)).HasSingleItem(n => n.DisplayName == "C");
    var method = await Assert.That(NodesOfType(NodeTypeNames.TestMethod)).HasSingleItem(n => n.DisplayName == "M");

    await Assert.That(testClass.SignatureLine).IsEqualTo(TestFixtures.TUnitLocationLines.ClassSignature);
    await Assert.That(method.SignatureLine).IsEqualTo(TestFixtures.TUnitLocationLines.MethodSignature);

    const int shift = 3;
    var shifted = string.Concat(Enumerable.Repeat("\n", shift)) + TestFixtures.TUnitLocationMarker;

    var result = await Container.Rpc.TestRunnerSyncFileAsync(locPath, shifted, version: 7);

    await Assert.That(result.Version).IsEqualTo(7);

    var classUpdate = await Assert.That(result.Updates).HasSingleItem(u => u.Id == testClass.Id);
    await Assert.That(classUpdate.SignatureLine).IsEqualTo(TestFixtures.TUnitLocationLines.ClassSignature + shift);
    await Assert.That(classUpdate.BodyStartLine).IsEqualTo(TestFixtures.TUnitLocationLines.ClassBodyStart + shift);
    await Assert.That(classUpdate.EndLine).IsEqualTo(TestFixtures.TUnitLocationLines.ClassEnd + shift);

    var methodUpdate = await Assert.That(result.Updates).HasSingleItem(u => u.Id == method.Id);
    await Assert.That(methodUpdate.SignatureLine).IsEqualTo(TestFixtures.TUnitLocationLines.MethodSignature + shift);
    await Assert.That(methodUpdate.BodyStartLine).IsEqualTo(TestFixtures.TUnitLocationLines.MethodBodyStart + shift);
    await Assert.That(methodUpdate.EndLine).IsEqualTo(TestFixtures.TUnitLocationLines.MethodEnd + shift);
  }

  [Test]
  public async Task SyncFile_TracksSubcasesUnderTheoryGroup_WhenParameterisedMethodMoves()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.TUnitSyncFileParams")
      .WithFramework(TestFrameworkKind.TUnitMtp)
      .WithFile("Rows.cs", TestFixtures.TUnitParameterized)
      .Build();

    await InitializeTestRunnerAsync(fixture);

    var rowsPath = Path.Combine(fixture.ProjectDir, "Rows.cs");
    var theoryGroup = await Assert.That(NodesOfType(NodeTypeNames.TheoryGroup)).HasSingleItem(n => n.DisplayName == "M");
    var subcases = Children(theoryGroup.Id)
      .Where(n => n.Type.Type == NodeTypeNames.Subcase)
      .ToList();
    await Assert.That(subcases).IsNotEmpty();

    var originalMethodSig = theoryGroup.SignatureLine
      ?? throw new AssertionException("Expected TheoryGroup to have a signature line after discovery.");

    const int shift = 5;
    var shifted = string.Concat(Enumerable.Repeat("\n", shift)) + TestFixtures.TUnitParameterized;

    var result = await Container.Rpc.TestRunnerSyncFileAsync(rowsPath, shifted, version: 42);

    await Assert.That(result.Version).IsEqualTo(42);

    var groupUpdate = await Assert.That(result.Updates).HasSingleItem(u => u.Id == theoryGroup.Id);
    await Assert.That(groupUpdate.SignatureLine).IsEqualTo(originalMethodSig + shift);

    foreach (var subcase in subcases)
    {
      var subcaseUpdate = await Assert.That(result.Updates).HasSingleItem(u => u.Id == subcase.Id);
      await Assert.That(subcaseUpdate.SignatureLine).IsEqualTo(originalMethodSig + shift);
    }
  }

  [Test]
  public async Task SyncFile_AfterRemovingOneMethod_DoesNotEmitUpdateForGoneNode()
  {
    const string twoMethods = """
      namespace Sample.SyncRemove;

      public class C
      {
          [TUnit.Core.Test]
          public async Task M() { await Task.CompletedTask; }

          [TUnit.Core.Test]
          public async Task N() { await Task.CompletedTask; }
      }
      """;

    const string onlyM = """
      namespace Sample.SyncRemove;

      public class C
      {
          [TUnit.Core.Test]
          public async Task M() { await Task.CompletedTask; }
      }
      """;

    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.TUnitSyncRemove")
      .WithFramework(TestFrameworkKind.TUnitMtp)
      .WithFile("Two.cs", twoMethods)
      .Build();

    await InitializeTestRunnerAsync(fixture);

    var m = await Assert.That(NodesOfType(NodeTypeNames.TestMethod)).HasSingleItem(n => n.DisplayName == "M");
    var n = await Assert.That(NodesOfType(NodeTypeNames.TestMethod)).HasSingleItem(x => x.DisplayName == "N");

    var path = Path.Combine(fixture.ProjectDir, "Two.cs");
    var result = await Container.Rpc.TestRunnerSyncFileAsync(path, onlyM, version: 1);

    await Assert.That(result.Updates).Contains(u => u.Id == m.Id);
    await Assert.That(result.Updates).DoesNotContain(u => u.Id == n.Id);
  }

  [Test]
  public async Task SyncFile_WhenFileGainsNewTestMethod_SurfacesItAsProbableTest()
  {
    const string original = """
      namespace Sample.SyncNew;

      public class C
      {
          [TUnit.Core.Test]
          public async Task M() { await Task.CompletedTask; }
      }
      """;

    const string withAddedTest = """
      namespace Sample.SyncNew;

      public class C
      {
          [TUnit.Core.Test]
          public async Task M() { await Task.CompletedTask; }

          [TUnit.Core.Test]
          public async Task JustWrittenByUser() { await Task.CompletedTask; }
      }
      """;

    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.TUnitSyncNew")
      .WithFramework(TestFrameworkKind.TUnitMtp)
      .WithFile("New.cs", original)
      .Build();

    await InitializeTestRunnerAsync(fixture);

    var path = Path.Combine(fixture.ProjectDir, "New.cs");
    var result = await Container.Rpc.TestRunnerSyncFileAsync(path, withAddedTest, version: 1);

    await Assert.That(result.Updates).Contains(u => u.Id.Contains("JustWrittenByUser"));

    var probableNode = await Assert.That(NodesOfType(NodeTypeNames.ProbableTest)).HasSingleItem(n => n.DisplayName == "JustWrittenByUser");
    await Assert.That(probableNode.Type.Type).IsEqualTo(NodeTypeNames.ProbableTest);
    await Assert.That(probableNode.AvailableActions ?? []).Contains("Run");
    await Assert.That(probableNode.AvailableActions ?? []).Contains("Debug");
  }

  [Test]
  public async Task SyncFile_RunningProbableTest_ReportsOutcomeOnReconciledNode()
  {
    const string original = """
      namespace Sample.SyncProbableRun;

      public class C
      {
          [TUnit.Core.Test]
          public async Task M() { await Task.CompletedTask; }
      }
      """;

    const string withAddedTest = """
      namespace Sample.SyncProbableRun;

      public class C
      {
          [TUnit.Core.Test]
          public async Task M() { await Task.CompletedTask; }

          [TUnit.Core.Test]
          public async Task JustWrittenByUser() { await Task.CompletedTask; }
      }
      """;

    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.TUnitSyncProbableRun")
      .WithFramework(TestFrameworkKind.TUnitMtp)
      .WithFile("Run.cs", original)
      .Build();

    await InitializeTestRunnerAsync(fixture);

    var path = Path.Combine(fixture.ProjectDir, "Run.cs");
    await Container.Rpc.TestRunnerSyncFileAsync(path, withAddedTest, version: 1);

    var probable = await Assert.That(NodesOfType(NodeTypeNames.ProbableTest)).HasSingleItem(n => n.DisplayName == "JustWrittenByUser");

    await File.WriteAllTextAsync(path, withAddedTest);

    await Container.Rpc.TestRunnerRunAsync(probable.Id);

    // After the run the probable must be gone — either replaced by a real TestMethod
    // under the same id or removed entirely and re-registered under a different id.
    var reconciled = NodesOfType(NodeTypeNames.TestMethod)
      .Concat(NodesOfType(NodeTypeNames.TheoryGroup))
      .SingleOrDefault(n => n.DisplayName == "JustWrittenByUser");
    await Assert.That(reconciled).IsNotNull();

    // Regression guard: the first run must actually dispatch and report a terminal
    // status on the reconciled node. Before the fix, no status ever landed because
    // RunNodesAsync was called with the stale probable id.
    await Assert.That(LastStatusKind.TryGetValue(reconciled!.Id, out var kind)
        && kind is "Passed" or "Failed" or "Skipped").IsTrue().Because($"Expected a terminal status on {reconciled.Id}, got {(kind ?? "<none>")}.");
  }

  [Test]
  public async Task SyncFile_RunningProbableTestWithOtherNodes_ReportsOutcomeOnRequestedId()
  {
    const string original = """
      namespace Sample.SyncProbableMultiRun;

      public class C
      {
          [TUnit.Core.Test]
          public async Task M() { await Task.CompletedTask; }
      }
      """;

    const string withAddedTest = """
      namespace Sample.SyncProbableMultiRun;

      public class C
      {
          [TUnit.Core.Test]
          public async Task M() { await Task.CompletedTask; }

          [TUnit.Core.Test]
          public async Task JustWrittenByUser() { await Task.CompletedTask; }
      }
      """;

    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Sample.TUnitSyncProbableMultiRun")
      .WithFramework(TestFrameworkKind.TUnitMtp)
      .WithFile("Run.cs", original)
      .Build();

    await InitializeTestRunnerAsync(fixture);

    var path = Path.Combine(fixture.ProjectDir, "Run.cs");
    await Container.Rpc.TestRunnerSyncFileAsync(path, withAddedTest, version: 1);

    var probable = await Assert.That(NodesOfType(NodeTypeNames.ProbableTest)).HasSingleItem(n => n.DisplayName == "JustWrittenByUser");
    var existing = await Assert.That(NodesOfType(NodeTypeNames.TestMethod)).HasSingleItem(n => n.DisplayName == "M");

    await File.WriteAllTextAsync(path, withAddedTest);

    // Two ids take the multi-node path; clients such as neotest wait on the probable id they asked to run.
    await Container.Rpc.TestRunnerRunManyAsync([probable.Id, existing.Id]);

    await Assert.That(LastStatusKind.TryGetValue(probable.Id, out var kind) && kind is "Passed" or "Failed" or "Skipped").IsTrue().Because($"Expected a terminal status on requested id {probable.Id}, got {(kind ?? "<none>")}.");
  }
}

[InheritsTests]
public sealed class TUnitSyncFileSdk10Linux : TUnitSyncFileTests<Sdk10LinuxContainer>;