using EasyDotnet.IDE.TestRunner.Models;
using Microsoft.VisualStudio.TestPlatform.ObjectModel;

namespace EasyDotnet.IDE.TestRunner.Adapters;

public static class VsTestExtensions
{
  public static DiscoveredTest ToDiscoveredTest(this TestCase x, bool isParameterised = false)
  {
    // TestCaseProperties does not expose ManagedType in this ObjectModel version.
    // We derive namespace + class from FullyQualifiedName for all VSTest frameworks.
    //
    // FQN formats by framework:
    //   MSTest:  "My.App.Tests.MyClass.TestMethod1"
    //   NUnit:   "My.App.Tests.MyClass.TestMethod1"
    //   xUnit 2: "My.App.Tests.MyClass.TestMethod1"
    //            (display name may be "TestMethod1" or full FQN depending on version)
    //   Expecto: "samples.universe exists (╭ರᴥ•́)"  — no class, dot is part of test name
    //
    // Strategy: strip the argument suffix first, then split on dots.
    // Second-to-last segment = class, everything before = namespace.
    // For Expecto-style (display name contains spaces), FQN splitting still gives a
    // reasonable namespace grouping even if the class segment is synthetic.

    var fqnWithoutArgs = StripArguments(x.FullyQualifiedName);
    var fqnParts = fqnWithoutArgs.Split('.', StringSplitOptions.RemoveEmptyEntries);

    string? className;
    IReadOnlyList<string> namespaceParts;

    if (fqnParts.Length >= 2)
    {
      // Last segment is method name in FQN; second-to-last is class
      className = fqnParts[^2];
      namespaceParts = fqnParts.Length > 2 ? fqnParts[..^2] : [];
    }
    else
    {
      className = null;
      namespaceParts = [];
    }

    var (displayMethodName, displayArgs) = ParseArguments(x.DisplayName);

    string methodName;
    string? arguments;
    if (isParameterised)
    {
      // Duplicate-FQN group: this is a parameterised row. Anchor MethodName to the FQN's
      // last segment so the TheoryGroup reflects the actual CLR method (not a custom per-row
      // label like [DataRow(DisplayName = "…")]), and always emit a non-null Arguments so
      // the executor promotes the node to a Subcase. Fall back to DisplayName as the per-row
      // label when the framework didn't encode args in the display name.
      methodName = fqnParts.Length >= 1 ? fqnParts[^1] : displayMethodName;
      arguments = displayArgs ?? x.DisplayName;
    }
    else
    {
      methodName = displayMethodName;
      arguments = displayArgs;
    }

    return new DiscoveredTest
    {
      NativeId = x.Id.ToString(),
      VsTestCase = x,
      FullyQualifiedName = x.FullyQualifiedName,
      NamespaceParts = namespaceParts,
      ClassName = className,
      MethodName = methodName,
      DisplayName = x.DisplayName,
      Arguments = arguments,
      FilePath = x.CodeFilePath?.Replace("\\", "/"),
      // VSTest LineNumber is already 0-based for MSTest; others may vary — treat negative as null
      LineNumber = x.LineNumber >= 0 ? x.LineNumber : null,
    };
  }

  public static TestRunResult? ToTestRunResult(this TestResult x)
  {
    var outcome = GetOutcome(x.Outcome);
    if (outcome is null) return null;
    var parsedFrames = SimpleStackTraceParser.Parse(x.ErrorStackTrace);
    var failingFrame = parsedFrames.FirstOrDefault(f => f.IsUserCode);
    var stdout = GetStandardOutput(x)
        ?.Split([Environment.NewLine, "\n"], StringSplitOptions.RemoveEmptyEntries) ?? [];

    return new TestRunResult
    {
      NativeId = x.TestCase.Id.ToString(),
      Outcome = outcome,
      DurationMs = (long?)x.Duration.TotalMilliseconds,
      ErrorMessage = x.ErrorMessage
            ?.Split([Environment.NewLine, "\n"], StringSplitOptions.RemoveEmptyEntries) ?? [],
      Stdout = stdout,
      Frames = parsedFrames,
      FailingFrame = failingFrame,
    };
  }

  private static string? GetOutcome(TestOutcome outcome) =>
      outcome switch
      {
        TestOutcome.Passed => "passed",
        TestOutcome.Failed => "failed",
        TestOutcome.Skipped => "skipped",
        TestOutcome.None => "none",
        _ => null
      };

  private static string? GetStandardOutput(TestResult result) =>
      result.Messages
          .FirstOrDefault(m => m.Category == TestResultMessage.StandardOutCategory)
          ?.Text;

  private static (string MethodName, string? Args) ParseArguments(string displayName)
  {
    // Mirrors MtpExtensions.ParseArguments — MSTest DynamicData emits DisplayName as
    // "M (1)" with a space before the paren, so the prefix needs TrimEnd to avoid
    // trailing whitespace leaking into the method name.
    var start = displayName.IndexOf('(');
    var end = displayName.LastIndexOf(')');
    if (start >= 0 && end > start && end == displayName.Length - 1)
      return (displayName[..start].TrimEnd(), displayName[start..(end + 1)]);
    return (displayName.Trim(), null);
  }

  /// <summary>
  /// Strips the argument suffix from a FQN before splitting on dots,
  /// so that "My.Tests.MyClass.Method(a, b.c)" doesn't produce extra segments.
  /// </summary>
  private static string StripArguments(string fqn)
  {
    var parenIdx = fqn.IndexOf('(');
    return parenIdx >= 0 ? fqn[..parenIdx] : fqn;
  }
}