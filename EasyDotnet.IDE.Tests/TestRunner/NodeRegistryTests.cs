using EasyDotnet.IDE.TestRunner.Models;
using EasyDotnet.IDE.TestRunner.Registry;

namespace EasyDotnet.IDE.Tests.TestRunner;

public class NodeRegistryTests
{
  [Test]
  public async Task GetDescendants_ParentCycle_Terminates()
  {
    var registry = new NodeRegistry();
    registry.Register(Node("a", "b", new NodeType.Namespace()));
    registry.Register(Node("b", "a", new NodeType.Namespace()));

    await Assert.That(registry.GetDescendants("a").Select(n => n.Id).ToList()).IsEquivalentTo(["b"]);
    await Assert.That(registry.RemoveSubtree("a").Order().ToList()).IsEquivalentTo(["a", "b"]);
  }

  [Test]
  public async Task Register_SameIdWithNewParent_MovesNodeBetweenParents()
  {
    var registry = BuildTree();
    registry.Register(Node("class2", "ns", new NodeType.TestClass()));

    registry.Register(Node("m1", "class2", new NodeType.TestMethod()));

    await Assert.That(registry.GetChildren("class").Select(n => n.Id).ToList()).IsEquivalentTo(["m2"]);
    await Assert.That(registry.GetChildren("class2").Select(n => n.Id).ToList()).IsEquivalentTo(["m1"]);
    await Assert.That(registry.GetLeafCount()).IsEqualTo(2);
  }

  [Test]
  public async Task Register_ChangingLeafType_UpdatesLeafCount()
  {
    var registry = BuildTree();

    registry.Register(Node("m1", "class", new NodeType.ProbableTest()));

    await Assert.That(registry.GetLeafCount()).IsEqualTo(1);
  }

  [Test]
  public async Task ConcurrentRegisterAndClear_KeepsIndexConsistent()
  {
    var registry = new NodeRegistry();
    registry.Register(Node("sln", null, new NodeType.Solution()));

    var projects = Enumerable.Range(0, 8).Select(p => $"proj{p}").ToList();
    foreach (var p in projects)
      registry.Register(Node(p, "sln", new NodeType.Project()));

    await Task.WhenAll(projects.Select(p => Task.Run(() =>
    {
      for (var round = 0; round < 20; round++)
      {
        registry.ClearDescendants(p);
        registry.Register(Node($"{p}.class", p, new NodeType.TestClass()));
        for (var i = 0; i < 50; i++)
          registry.Register(Node($"{p}.m{i}", $"{p}.class", new NodeType.TestMethod()));
      }
    })));

    foreach (var p in projects)
      await Assert.That(registry.GetLeafDescendants(p).Count()).IsEqualTo(50);

    var leafCount = registry.GetAll().Count(n => n.Type is NodeType.TestMethod or NodeType.Subcase);
    await Assert.That(registry.GetLeafCount()).IsEqualTo(leafCount);
    await Assert.That(leafCount).IsEqualTo(8 * 50);
  }

  [Test]
  public async Task ResolveId_ReplacedProbable_ReturnsSuccessor()
  {
    var registry = new NodeRegistry();
    registry.Register(Node("class::method:Ns.Class.Test", "class", new NodeType.TestMethod()));
    registry.RecordReplacement("class::method:Test", "class::method:Ns.Class.Test");

    await Assert.That(registry.ResolveId("class::method:Test")).IsEqualTo("class::method:Ns.Class.Test");
  }

  [Test]
  public async Task ResolveId_RegisteredId_ReturnsItself()
  {
    var registry = new NodeRegistry();
    registry.Register(Node("class::method:Ns.Class.Test", "class", new NodeType.TestMethod()));
    registry.RecordReplacement("class::method:Test", "class::method:Ns.Class.Test");
    registry.Register(Node("class::method:Test", "class", new NodeType.ProbableTest()));

    await Assert.That(registry.ResolveId("class::method:Test")).IsEqualTo("class::method:Test");

    registry.RemoveSubtree("class::method:Test");

    await Assert.That(registry.ResolveId("class::method:Test")).IsEqualTo("class::method:Test");
  }

  [Test]
  public async Task ResolveId_SuccessorRemoved_ReturnsRequestedId()
  {
    var registry = new NodeRegistry();
    registry.Register(Node("class::method:Ns.Class.Test", "class", new NodeType.TestMethod()));
    registry.RecordReplacement("class::method:Test", "class::method:Ns.Class.Test");

    registry.RemoveSubtree("class::method:Ns.Class.Test");

    await Assert.That(registry.ResolveId("class::method:Test")).IsEqualTo("class::method:Test");
  }

  private static NodeRegistry BuildTree()
  {
    var registry = new NodeRegistry();
    registry.Register(Node("sln", null, new NodeType.Solution()));
    registry.Register(Node("proj", "sln", new NodeType.Project()));
    registry.Register(Node("ns", "proj", new NodeType.Namespace()));
    registry.Register(Node("class", "ns", new NodeType.TestClass()));
    registry.Register(Node("m1", "class", new NodeType.TestMethod()));
    registry.Register(Node("m2", "class", new NodeType.TestMethod()));
    return registry;
  }

  internal static TestNode Node(string id, string? parentId, NodeType type) =>
      new(
          Id: id,
          DisplayName: id,
          ParentId: parentId,
          FilePath: null,
          SignatureLine: null,
          BodyStartLine: null,
          EndLine: null,
          Type: type,
          ProjectId: null,
          AvailableActions: []);
}