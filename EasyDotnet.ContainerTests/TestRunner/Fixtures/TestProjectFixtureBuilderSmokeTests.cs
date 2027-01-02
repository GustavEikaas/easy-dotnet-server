
namespace EasyDotnet.ContainerTests.TestRunner.Fixtures;

/// <summary>
/// Host-only smoke tests for <see cref="TestProjectFixtureBuilder"/>. No container involved —
/// these verify the builder scaffolds a project that actually builds with the pinned MSTest
/// packages, so plumbing failures show up here rather than inside a container test.
/// </summary>
public sealed class TestProjectFixtureBuilderSmokeTests
{
  [Test]
  public async Task Build_MsTestVsTest_ProducesRunnableAssembly()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Smoke.MsTest")
      .WithFramework(TestFrameworkKind.MsTestVsTest)
      .WithNamespace("Smoke.MsTest.Alpha", ns => ns
        .WithClass("Class1", c => c.WithTestMethod("Passing")))
      .WithFile("MultiNs.cs", TestFixtures.MsTestBlockNamespaces)
      .WithFile("DataRows.cs", TestFixtures.MsTestDataRowDisplayName)
      .Build();

    await Assert.That(File.Exists(fixture.CsprojPath)).IsTrue().Because($"csproj missing: {fixture.CsprojPath}");
    await Assert.That(fixture.SolutionPath).IsNotNull();
    await Assert.That(File.Exists(fixture.SolutionPath)).IsTrue().Because($"slnx missing: {fixture.SolutionPath}");

    var dllPath = Path.Combine(fixture.ProjectDir, "bin", "Debug", "net8.0", "Smoke.MsTest.dll");
    await Assert.That(File.Exists(dllPath)).IsTrue().Because($"built assembly missing: {dllPath}");
  }

  [Test]
  public async Task Build_WithoutSolution_SkipsSlnx()
  {
    using var fixture = new TestProjectFixtureBuilder()
      .WithName("Smoke.NoSln")
      .WithFramework(TestFrameworkKind.MsTestVsTest)
      .WithoutSolution()
      .WithNamespace("Smoke.NoSln", ns => ns
        .WithClass("C", c => c.WithTestMethod("M")))
      .Build();

    await Assert.That(fixture.SolutionPath).IsNull();
  }

  [Test]
  public void Build_WithoutFramework_Throws()
  {
    var builder = new TestProjectFixtureBuilder().WithName("Smoke.NoFramework");
    Assert.Throws<InvalidOperationException>(() => builder.Build());
  }
}