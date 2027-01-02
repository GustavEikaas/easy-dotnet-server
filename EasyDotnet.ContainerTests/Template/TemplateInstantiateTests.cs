using EasyDotnet.ContainerTests.Docker;
using EasyDotnet.ContainerTests.Scaffold;
using EasyDotnet.IDE.TemplateEngine.PostActionHandlers;

namespace EasyDotnet.ContainerTests.Template;

/// <summary>
/// Verifies that the synthetic "add to solution" parameter is injected into template/parameters,
/// and that template/instantiate/v2 adds the new project to the solution when the value is "true".
/// </summary>
public abstract class TemplateInstantiateTests<TContainer> : TemplateInstantiateTestBase<TContainer>
  where TContainer : ServerContainer, new()
{
  [Test]
  public async Task GetTemplateParameters_AlwaysIncludesAddToSolutionParam()
  {
    using var ws = new TempWorkspaceBuilder().WithSolutionX().Build();
    await InitializeWorkspaceAsync(ws);

    var template = await FindTemplateByShortNameAsync("console").WaitAsync(TimeSpan.FromMinutes(3));
    var parameters = await GetTemplateParametersAsync(template.Identity).WaitAsync(TimeSpan.FromMinutes(3));

    var addToSolutionParam = parameters.FirstOrDefault(p => p.Name == EasyDotnetAddToSolutionPostActionHandler.ParameterKey);
    await Assert.That(addToSolutionParam).IsNotNull();
    await Assert.That(addToSolutionParam.DataType).IsEqualTo("bool");
    await Assert.That(addToSolutionParam.DefaultValue).IsEqualTo("true");
  }

  [Test]
  public async Task ConsoleTemplate_AddToSolution_True_AddsProjectToSolution()
  {
    using var ws = new TempWorkspaceBuilder().WithSolutionX().Build();
    await InitializeWorkspaceAsync(ws);

    var template = await FindTemplateByShortNameAsync("console").WaitAsync(TimeSpan.FromMinutes(3));
    var outputPath = Path.Combine(ws.RootDir, "MyConsoleApp");
    var parameters = new Dictionary<string, string?>
    {
      [EasyDotnetAddToSolutionPostActionHandler.ParameterKey] = "true"
    };

    await InstantiateTemplateAsync(template.Identity, "MyConsoleApp", outputPath, parameters)
        .WaitAsync(TimeSpan.FromMinutes(3));

    var slnContent = await File.ReadAllTextAsync(ws.SolutionPath!);
    await Assert.That(slnContent).Contains("MyConsoleApp");
  }

  [Test]
  public async Task ConsoleTemplate_AddToSolution_False_DoesNotAddProjectToSolution()
  {
    using var ws = new TempWorkspaceBuilder().WithSolutionX().Build();
    await InitializeWorkspaceAsync(ws);

    var template = await FindTemplateByShortNameAsync("console").WaitAsync(TimeSpan.FromMinutes(3));
    var outputPath = Path.Combine(ws.RootDir, "MyConsoleApp");
    var parameters = new Dictionary<string, string?>
    {
      [EasyDotnetAddToSolutionPostActionHandler.ParameterKey] = "false"
    };

    await InstantiateTemplateAsync(template.Identity, "MyConsoleApp", outputPath, parameters)
        .WaitAsync(TimeSpan.FromMinutes(3));

    var slnContent = await File.ReadAllTextAsync(ws.SolutionPath!);
    await Assert.That(slnContent).DoesNotContain("MyConsoleApp");
  }

  [Test]
  public async Task ClasslibTemplate_AddToSolution_True_AddsProjectToSolution()
  {
    using var ws = new TempWorkspaceBuilder().WithSolutionX().Build();
    await InitializeWorkspaceAsync(ws);

    var template = await FindTemplateByShortNameAsync("classlib").WaitAsync(TimeSpan.FromMinutes(3));
    var outputPath = Path.Combine(ws.RootDir, "MyLibrary");
    var parameters = new Dictionary<string, string?>
    {
      [EasyDotnetAddToSolutionPostActionHandler.ParameterKey] = "true"
    };

    await InstantiateTemplateAsync(template.Identity, "MyLibrary", outputPath, parameters)
        .WaitAsync(TimeSpan.FromMinutes(3));

    var slnContent = await File.ReadAllTextAsync(ws.SolutionPath!);
    await Assert.That(slnContent).Contains("MyLibrary");
  }

  [Test]
  public async Task NoSolution_AddToSolution_True_DoesNotThrow()
  {
    // No solution — handler must be a silent no-op.
    using var ws = new TempWorkspaceBuilder().Build();
    await InitializeWorkspaceAsync(ws);

    var template = await FindTemplateByShortNameAsync("console").WaitAsync(TimeSpan.FromMinutes(3));
    var outputPath = Path.Combine(ws.RootDir, "MyConsoleApp");
    var parameters = new Dictionary<string, string?>
    {
      [EasyDotnetAddToSolutionPostActionHandler.ParameterKey] = "true"
    };

    // Should complete without throwing.
    await InstantiateTemplateAsync(template.Identity, "MyConsoleApp", outputPath, parameters)
        .WaitAsync(TimeSpan.FromMinutes(3));
  }
}

[InheritsTests]
public sealed class TemplateInstantiateSdk8Linux : TemplateInstantiateTests<Sdk8LinuxContainer>;
[InheritsTests]
public sealed class TemplateInstantiateSdk9Linux : TemplateInstantiateTests<Sdk9LinuxContainer>;
[InheritsTests]
public sealed class TemplateInstantiateSdk10Linux : TemplateInstantiateTests<Sdk10LinuxContainer>;