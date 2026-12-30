using System.Reflection;
using Xunit.Sdk;

namespace SyncChecks.Simulator;

/// <summary>Runs that take too long for every pull request. They only run when someone asks for them.</summary>
public static class FullRun
{
    public const string Variable = "SYNC_CHECKS_FULL_SIMULATION";

    public static string? SkipReason { get; } = Environment.GetEnvironmentVariable(Variable) == "1" ? null : $"Only runs with {Variable}=1";
}

public sealed class FullRunFactAttribute : FactAttribute
{
    public FullRunFactAttribute() => Skip = FullRun.SkipReason;
}

public sealed class FullRunTheoryAttribute : TheoryAttribute
{
    public FullRunTheoryAttribute() => Skip = FullRun.SkipReason;
}

/// <summary>Like InlineData, in the full run only.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class FullRunDataAttribute : DataAttribute
{
    private readonly object[] _data;

    public FullRunDataAttribute(params object[] data) => (_data, Skip) = (data, FullRun.SkipReason);

    public override IEnumerable<object[]> GetData(MethodInfo testMethod) => [_data];
}
