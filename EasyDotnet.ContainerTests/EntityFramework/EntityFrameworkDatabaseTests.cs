using TUnit.Assertions.Enums;

namespace EasyDotnet.ContainerTests.EntityFramework;

public sealed class EntityFrameworkDatabaseTests : EntityFrameworkTestBase<EfFakeDotnetSdk10LinuxContainer>
{
  [Test]
  public async Task UpdateDatabase_RunsDatabaseUpdate()
  {
    using var ws = CreateEfWorkspace();
    await InitializeWorkspaceAsync(ws);

    await BeginUpdateDatabase();
    var job = await ReceiveRunCommandAsync();

    await Assert.That(job.Command.Executable).IsEqualTo("dotnet-ef");
    await Assert.That(job.Command.Arguments[..2]).IsEquivalentTo(["database", "update"], CollectionOrdering.Matching);
    await Assert.That(job.Command.Arguments).Contains("--no-build");
  }

  [Test]
  public async Task DropDatabase_RunsDatabaseDrop()
  {
    using var ws = CreateEfWorkspace();
    await InitializeWorkspaceAsync(ws);

    await BeginDropDatabase();
    var job = await ReceiveRunCommandAsync();

    await Assert.That(job.Command.Executable).IsEqualTo("dotnet-ef");
    await Assert.That(job.Command.Arguments[..2]).IsEquivalentTo(["database", "drop"], CollectionOrdering.Matching);
    await Assert.That(job.Command.Arguments).Contains("--no-build");
  }
}