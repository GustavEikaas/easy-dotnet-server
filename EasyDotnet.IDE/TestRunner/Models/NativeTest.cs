using Microsoft.VisualStudio.TestPlatform.ObjectModel;

namespace EasyDotnet.IDE.TestRunner.Models;

/// <summary>
/// A test's framework id (VSTest GUID or MTP Uid) plus an optional adapter-specific handle used to
/// run it without rediscovering (VSTest's TestCase).
/// </summary>
public abstract record NativeTest
{
  public abstract string Id { get; }

  public sealed record VsTest(TestCase TestCase) : NativeTest
  {
    public override string Id => TestCase.Id.ToString();
  }

  public sealed record Mtp(string Uid) : NativeTest
  {
    public override string Id => Uid;
  }

  public sealed record Probable(string Fqn) : NativeTest
  {
    public override string Id => Fqn;
  }
}