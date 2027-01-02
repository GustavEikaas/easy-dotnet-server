using TUnit.Assertions.Enums;

namespace EasyDotnet.ContainerTests.EntityFramework;

public sealed class EntityFrameworkMigrationsTests : EntityFrameworkTestBase<EfFakeDotnetSdk10LinuxContainer>
{
  [Test]
  public async Task ListMigrations_OpensTimestampedMigrationFile()
  {
    using var ws = CreateEfWorkspace();
    var project = ws.Project("App");
    var expectedPath = Path.Combine(project.Dir, "Migrations", $"{MigrationId}.cs");

    await InitializeWorkspaceAsync(ws);

    var listTask = BeginListMigrations();
    var picker = await ReceivePickerAsync(_ => [MigrationId]);
    var openBuffer = await ReceiveOpenBufferAsync();
    await listTask;

    await Assert.That(picker.Choices[0].Id).IsEqualTo(MigrationId);
    await Assert.That(picker.Choices[1].Id).IsEqualTo(InitialMigrationId);
    await Assert.That(picker.Choices).Contains(c => c.Id == MigrationId);
    await Assert.That(openBuffer.Path).IsEqualTo(expectedPath);
    await Assert.That(File.Exists(openBuffer.Path)).IsTrue().Because($"Expected openBuffer path to exist: {openBuffer.Path}");
  }

  [Test]
  public async Task ListMigrations_WithNoMigrations_DisplaysMessageAndDoesNotShowPicker()
  {
    using var ws = CreateEfWorkspace(emptyMigrations: true);
    await InitializeWorkspaceAsync(ws);

    await BeginListMigrations();

    var message = await ReceiveDisplayMessageAsync();

    await Assert.That(message).IsEqualTo("No migrations found");
    await Assert.That(PickerNotReceived()).IsTrue().Because("picker/pick must not be called when there are no migrations");
  }

  [Test]
  public async Task ApplyMigration_RunsDatabaseUpdateForSelectedMigrationId()
  {
    using var ws = CreateEfWorkspace();
    await InitializeWorkspaceAsync(ws);

    await BeginApplyMigration();
    var job = await ReceiveRunCommandAsync();
    var migrationPrompt = await Assert.That(PromptSelectionRequests).HasSingleItem(request => request.Prompt == "Select migration to apply");

    await Assert.That(migrationPrompt.Choices[0].Id).IsEqualTo(MigrationId);
    await Assert.That(migrationPrompt.Choices[1].Id).IsEqualTo(InitialMigrationId);
    await Assert.That(job.Command.Executable).IsEqualTo("dotnet-ef");
    await Assert.That(job.Command.Arguments[0]).IsEqualTo("database");
    await Assert.That(job.Command.Arguments[1]).IsEqualTo("update");
    await Assert.That(job.Command.Arguments[2]).IsEqualTo(MigrationId);
    await Assert.That(job.Command.Arguments).Contains("--no-build");
  }

  [Test]
  public async Task AddMigration_PromptsForNameAndRunsMigrationsAdd()
  {
    using var ws = CreateEfWorkspace();
    await InitializeWorkspaceAsync(ws);
    PromptStringResponse = "AddAuditLog";

    await BeginAddMigration();
    var job = await ReceiveRunCommandAsync();

    await Assert.That(job.Command.Executable).IsEqualTo("dotnet-ef");
    await Assert.That(job.Command.Arguments[..3]).IsEquivalentTo(["migrations", "add", "AddAuditLog"], CollectionOrdering.Matching);
    await Assert.That(job.Command.Arguments).Contains("--no-build");
  }

  [Test]
  public async Task RemoveMigration_RunsMigrationsRemove()
  {
    using var ws = CreateEfWorkspace();
    await InitializeWorkspaceAsync(ws);

    await BeginRemoveMigration();
    var job = await ReceiveRunCommandAsync();

    await Assert.That(job.Command.Executable).IsEqualTo("dotnet-ef");
    await Assert.That(job.Command.Arguments[..2]).IsEquivalentTo(["migrations", "remove"], CollectionOrdering.Matching);
    await Assert.That(job.Command.Arguments).Contains("--no-build");
  }
}