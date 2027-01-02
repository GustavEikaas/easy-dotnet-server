using EasyDotnet.ContainerTests.Docker;
using EasyDotnet.ContainerTests.Scaffold;

namespace EasyDotnet.ContainerTests.Workspace.Run;

/// <summary>
/// Verifies launch-profile behaviour in workspace/run:
///   1. Only profiles with commandName "Project" (or omitted) appear in the picker —
///      IIS/IISExpress profiles are filtered out.
///   2. The RunCommand receives the environment variables declared in the chosen profile.
///   3. MSBuild variable references (e.g. $(ProjectDir)) in workingDirectory are
///      interpolated before the RunCommand is sent to the client.
///   4. Both the project and the launch profile are persisted — a second call with
///      useDefault=true bypasses both pickers and applies the same profile.
///   5. A profile that omits commandName entirely is treated as "Project" and appears
///      in the picker — matching the default Visual Studio profile shape.
///   6. applicationUrl in a launch profile is mapped to ASPNETCORE_URLS in RunCommand env vars.
///   7. An explicit ASPNETCORE_ENVIRONMENT in the profile is not overwritten by the Development fallback.
///   8. Env vars with blank values are excluded from RunCommand env vars.
///   9. MSBuild variables in commandLineArgs are interpolated before the args are split.
/// </summary>
public abstract class WorkspaceRunLaunchProfileTests<TContainer> : WorkspaceRunTestBase<TContainer>
  where TContainer : ServerContainer, new()
{
  /// <summary>
  /// Picks ProjectAlpha from the project picker by matching on the display label.
  /// Falls back to the first option if no match is found.
  /// </summary>
  private static string PickAlpha(TestPromptSelectionRequest req) =>
    Array.Find(req.Choices, c => c.Display.Contains("ProjectAlpha"))?.Id ?? req.Choices[0].Id;

  [Test]
  public async Task Run_WithMixedCommandNameProfiles_OnlyShowsProjectTypeAndAppliesEnvVars()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("ProjectAlpha", p => p.WithLaunchSettings("""
        {
          "profiles": {
            "MyProfile": {
              "commandName": "Project",
              "environmentVariables": { "MY_VAR": "hello_from_lp" }
            },
            "IISProfile": {
              "commandName": "IISExpress"
            }
          }
        }
        """))
      .WithProject("ProjectBeta")
      .Build();

    await InitializeWorkspaceAsync(ws);

    var runTask = BeginRun(useLaunchProfile: true);

    await ReceiveSelectionAsync(PickAlpha);
    var lpPicker = await ReceiveSelectionAsync(req => req.Choices[0].Id);

    await Assert.That(lpPicker.Choices).Contains(c => c.Id == "MyProfile");
    await Assert.That(lpPicker.Choices).DoesNotContain(c => c.Id == "IISProfile");

    await runTask;
    var job = await ReceiveRunCommandAsync();

    await Assert.That(job.Command.EnvironmentVariables.TryGetValue("MY_VAR", out var myVar)).IsTrue().Because("Expected MY_VAR in RunCommand.EnvironmentVariables");
    await Assert.That(myVar).IsEqualTo("hello_from_lp");
  }

  [Test]
  public async Task Run_WithWorkingDirInterpolation_ResolvesMsBuildVariables()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("ProjectAlpha", p => p.WithLaunchSettings("""
        {
          "profiles": {
            "DevProfile": {
              "commandName": "Project",
              "workingDirectory": "$(ProjectDir)run-here",
              "environmentVariables": { "INTERP_VAR": "ok" }
            }
          }
        }
        """))
      .WithProject("ProjectBeta")
      .Build();

    await InitializeWorkspaceAsync(ws);

    var runTask = BeginRun(useLaunchProfile: true);

    await ReceiveSelectionAsync(PickAlpha);
    await ReceiveSelectionAsync(req => req.Choices[0].Id);

    await runTask;
    var job = await ReceiveRunCommandAsync();

    await Assert.That(job.Command.WorkingDirectory).DoesNotContain("$(ProjectDir)");
    await Assert.That(job.Command.WorkingDirectory).EndsWith("run-here");

    await Assert.That(job.Command.EnvironmentVariables.TryGetValue("INTERP_VAR", out var interpVar)).IsTrue().Because("Expected INTERP_VAR in RunCommand.EnvironmentVariables");
    await Assert.That(interpVar).IsEqualTo("ok");
  }

  [Test]
  public async Task Run_WithLaunchProfile_PersistsProfileAndBypassesBothPickersOnSecondCall()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("ProjectAlpha", p => p.WithLaunchSettings("""
        {
          "profiles": {
            "MyProfile": {
              "commandName": "Project",
              "environmentVariables": { "MY_VAR": "hello_from_lp" }
            }
          }
        }
        """))
      .WithProject("ProjectBeta")
      .Build();

    await InitializeWorkspaceAsync(ws);

    var runTask1 = BeginRun(useLaunchProfile: true);

    await ReceiveSelectionAsync(PickAlpha);
    await ReceiveSelectionAsync(req => req.Choices[0].Id);
    await runTask1;
    var job1 = await ReceiveRunCommandAsync();

    await Assert.That(SelectionCallCount).IsEqualTo(2);

    await BeginRun(useDefault: true, useLaunchProfile: true);

    var job2 = await ReceiveRunCommandAsync();

    await Assert.That(SelectionCallCount).IsEqualTo(2);

    await Assert.That(job1.Command.EnvironmentVariables.TryGetValue("MY_VAR", out var v1)).IsTrue();
    await Assert.That(job2.Command.EnvironmentVariables.TryGetValue("MY_VAR", out var v2)).IsTrue();
    await Assert.That(v2).IsEqualTo(v1);
  }

  /// <summary>
  /// Verifies argument precedence when both a launch profile and cliArgs supply arguments:
  ///   [sdk run arguments..., ...lpCommandLineArgs, ...cliArgs]
  ///
  /// LP args come first (no separator) so the binary receives them as normal flags.
  /// cliArgs are application arguments and are appended without a literal "--",
  /// matching the command shape produced by dotnet run after parsing.
  /// </summary>
  [Test]
  public async Task Run_WithLaunchProfileArgsAndCliArgs_LpArgsPrecedeCliArgsSeparatedByDashDash()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("ProjectAlpha", p => p.WithLaunchSettings("""
        {
          "profiles": {
            "ArgsProfile": {
              "commandName": "Project",
              "commandLineArgs": "--lp-flag lp-value"
            }
          }
        }
        """))
      .WithProject("ProjectBeta")
      .Build();

    await InitializeWorkspaceAsync(ws);

    var runTask = BeginRun(useLaunchProfile: true, cliArgs: "user-arg");

    await ReceiveSelectionAsync(PickAlpha);
    await ReceiveSelectionAsync(req => req.Choices[0].Id);
    await runTask;
    var job = await ReceiveRunCommandAsync();

    var args = job.Command.Arguments;
    var lpFlagIndex = args.IndexOf("--lp-flag");
    var userArgIndex = args.IndexOf("user-arg");

    await Assert.That(lpFlagIndex >= 0).IsTrue().Because("Expected --lp-flag from launch profile commandLineArgs");
    await Assert.That(userArgIndex >= 0).IsTrue().Because("Expected user-arg from cliArgs");

    await Assert.That(lpFlagIndex < userArgIndex).IsTrue().Because("LP args must precede cliArgs");
    await Assert.That(args.IndexOf("lp-value")).IsEqualTo(lpFlagIndex + 1); // lp-value immediately follows --lp-flag
  }

  [Test]
  public async Task Run_WithPersistedLaunchProfileRemovedFromLaunchSettings_ClearsProfileAndShowsPickerAgain()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("ProjectAlpha", p => p.WithLaunchSettings("""
        {
          "profiles": {
            "MyProfile": {
              "commandName": "Project",
              "environmentVariables": { "MY_VAR": "hello_from_lp" }
            }
          }
        }
        """))
      .WithProject("ProjectBeta")
      .Build();

    await InitializeWorkspaceAsync(ws);

    // First run: pick ProjectAlpha and MyProfile, both persisted.
    var runTask1 = BeginRun(useLaunchProfile: true);
    await ReceiveSelectionAsync(PickAlpha);
    await ReceiveSelectionAsync(req => req.Choices[0].Id);
    await runTask1;
    await ReceiveRunCommandAsync();

    await Assert.That(SelectionCallCount).IsEqualTo(2);

    // Remove MyProfile from launchSettings without removing the file itself.
    ws.Project("ProjectAlpha").WriteLaunchSettings("""
      {
        "profiles": {
          "OtherProfile": {
            "commandName": "Project"
          }
        }
      }
      """);

    // Second run: project is still in solution so project picker is bypassed,
    // but the persisted LP no longer exists — LP picker must be shown again.
    var runTask2 = BeginRun(useDefault: true, useLaunchProfile: true);
    await ReceiveSelectionAsync(req => req.Choices[0].Id);
    await runTask2;
    await ReceiveRunCommandAsync();

    await Assert.That(SelectionCallCount).IsEqualTo(3);
  }
  [Test]
  public async Task Run_WithOmittedCommandNameProfile_TreatsItAsProjectAndShowsInPicker()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("ProjectAlpha", p => p.WithLaunchSettings("""
        {
          "profiles": {
            "DefaultProfile": {
              "environmentVariables": { "OMITTED_CMD_VAR": "from_default" }
            },
            "IISProfile": {
              "commandName": "IISExpress"
            }
          }
        }
        """))
      .Build();

    await InitializeWorkspaceAsync(ws);

    var runTask = BeginRun(useLaunchProfile: true);

    // Single project — no project picker. LP picker must appear.
    var lpPicker = await ReceiveSelectionAsync(req => req.Choices[0].Id);

    await Assert.That(lpPicker.Choices).Contains(c => c.Id == "DefaultProfile");
    await Assert.That(lpPicker.Choices).DoesNotContain(c => c.Id == "IISProfile");

    await runTask;
    var job = await ReceiveRunCommandAsync();

    await Assert.That(job.Command.EnvironmentVariables.TryGetValue("OMITTED_CMD_VAR", out var val)).IsTrue().Because("Expected OMITTED_CMD_VAR from the profile with omitted commandName");
    await Assert.That(val).IsEqualTo("from_default");
  }

  [Test]
  public async Task Run_WithApplicationUrlInProfile_MapsToAspNetCoreUrls()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("ProjectAlpha", p => p.WithLaunchSettings("""
        {
          "profiles": {
            "WebProfile": {
              "commandName": "Project",
              "applicationUrl": "https://localhost:5001;http://localhost:5000"
            }
          }
        }
        """))
      .Build();

    await InitializeWorkspaceAsync(ws);

    var runTask = BeginRun(useLaunchProfile: true);
    await ReceiveSelectionAsync(req => req.Choices[0].Id);
    await runTask;
    var job = await ReceiveRunCommandAsync();

    await Assert.That(job.Command.EnvironmentVariables.TryGetValue("ASPNETCORE_URLS", out var urls)).IsTrue().Because("Expected ASPNETCORE_URLS from applicationUrl");
    await Assert.That(urls).IsEqualTo("https://localhost:5001;http://localhost:5000");

    // ASPNETCORE_ENVIRONMENT fallback must also be injected.
    await Assert.That(job.Command.EnvironmentVariables.TryGetValue("ASPNETCORE_ENVIRONMENT", out var env)).IsTrue().Because("Expected ASPNETCORE_ENVIRONMENT fallback");
    await Assert.That(env).IsEqualTo("Development");
  }

  [Test]
  public async Task Run_WithExplicitAspNetCoreEnvironment_DoesNotOverwriteWithDevelopmentFallback()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("ProjectAlpha", p => p.WithLaunchSettings("""
        {
          "profiles": {
            "StagingProfile": {
              "commandName": "Project",
              "environmentVariables": { "ASPNETCORE_ENVIRONMENT": "Staging" }
            }
          }
        }
        """))
      .Build();

    await InitializeWorkspaceAsync(ws);

    var runTask = BeginRun(useLaunchProfile: true);
    await ReceiveSelectionAsync(req => req.Choices[0].Id);
    await runTask;
    var job = await ReceiveRunCommandAsync();

    await Assert.That(job.Command.EnvironmentVariables.TryGetValue("ASPNETCORE_ENVIRONMENT", out var env)).IsTrue().Because("Expected ASPNETCORE_ENVIRONMENT in RunCommand env");
    await Assert.That(env).IsEqualTo("Staging");
  }

  [Test]
  public async Task Run_WithBlankEnvVarInProfile_ExcludesItFromRunCommand()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("ProjectAlpha", p => p.WithLaunchSettings("""
        {
          "profiles": {
            "MyProfile": {
              "commandName": "Project",
              "environmentVariables": {
                "REAL_VAR": "present",
                "EMPTY_VAR": "",
                "WHITESPACE_VAR": "   "
              }
            }
          }
        }
        """))
      .Build();

    await InitializeWorkspaceAsync(ws);

    var runTask = BeginRun(useLaunchProfile: true);
    await ReceiveSelectionAsync(req => req.Choices[0].Id);
    await runTask;
    var job = await ReceiveRunCommandAsync();

    await Assert.That(job.Command.EnvironmentVariables.TryGetValue("REAL_VAR", out var real)).IsTrue().Because("Expected REAL_VAR in RunCommand env");
    await Assert.That(real).IsEqualTo("present");

    await Assert.That(job.Command.EnvironmentVariables.ContainsKey("EMPTY_VAR")).IsFalse().Because("EMPTY_VAR must be excluded — blank env vars must not reach the RunCommand");
    await Assert.That(job.Command.EnvironmentVariables.ContainsKey("WHITESPACE_VAR")).IsFalse().Because("WHITESPACE_VAR must be excluded — whitespace-only env vars must not reach the RunCommand");
  }

  [Test]
  public async Task Run_WithMsBuildVarInCommandLineArgs_InterpolatesBeforeSplitting()
  {
    using var ws = new TempWorkspaceBuilder()
      .WithSolutionX()
      .WithProject("ProjectAlpha", p => p.WithLaunchSettings("""
        {
          "profiles": {
            "ArgsProfile": {
              "commandName": "Project",
              "commandLineArgs": "--root $(ProjectDir)"
            }
          }
        }
        """))
      .Build();

    await InitializeWorkspaceAsync(ws);

    var runTask = BeginRun(useLaunchProfile: true);
    await ReceiveSelectionAsync(req => req.Choices[0].Id);
    await runTask;
    var job = await ReceiveRunCommandAsync();

    var args = job.Command.Arguments;

    // $(ProjectDir) must have been resolved — no raw MSBuild variable token in any arg.
    await Assert.That(args).DoesNotContain(a => a.Contains("$(ProjectDir)"));

    // The interpolated value must be the actual project directory on disk.
    var rootFlagIndex = args.IndexOf("--root");
    await Assert.That(rootFlagIndex >= 0).IsTrue().Because("Expected --root flag from commandLineArgs");
    var interpolatedDir = args[rootFlagIndex + 1];
    await Assert.That(interpolatedDir.StartsWith(ws.Project("ProjectAlpha").Dir, StringComparison.OrdinalIgnoreCase)).IsTrue().Because($"Expected interpolated ProjectDir to start with '{ws.Project("ProjectAlpha").Dir}', got '{interpolatedDir}'");
  }
}

[InheritsTests]
public sealed class WorkspaceRunLaunchProfileSdk8Linux : WorkspaceRunLaunchProfileTests<Sdk8LinuxContainer>;
[InheritsTests]
public sealed class WorkspaceRunLaunchProfileSdk9Linux : WorkspaceRunLaunchProfileTests<Sdk9LinuxContainer>;
[InheritsTests]
public sealed class WorkspaceRunLaunchProfileSdk10Linux : WorkspaceRunLaunchProfileTests<Sdk10LinuxContainer>;