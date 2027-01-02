using TUnit.Core.Interfaces;

[assembly: ParallelLimiter<EasyDotnet.ContainerTests.ContainerParallelLimit>]

namespace EasyDotnet.ContainerTests;

/// <summary>Every test starts its own server container; cap concurrency like the old xunit.runner.json did.</summary>
public sealed record ContainerParallelLimit : IParallelLimit
{
  public int Limit => 5;
}