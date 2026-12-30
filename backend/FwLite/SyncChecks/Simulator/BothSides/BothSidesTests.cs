using Xunit.Abstractions;

namespace SyncChecks.Simulator.BothSides;

public class BothSidesTests(ITestOutputHelper output)
{
    private const string FilterVariable = "BOTH_SIDES_CASES";
    private const string OutputVariable = "BOTH_SIDES_OUTPUT";

    [Theory]
    [InlineData(Timing.BeforeTheSync)]
    [InlineData(Timing.DuringTheSync)]
    [InlineData(Timing.WhileAMergeWaits)]
    [InlineData(Timing.AfterTheSync)]
    [InlineData(Timing.AfterAnotherFlexUser)]
    [InlineData(Timing.OnlyFlexXFirst)]
    [InlineData(Timing.OnlyFlexXSecond)]
    public async Task EveryPairOfEdits(Timing timing)
    {
        var cases = AllCases(timing);
        if (Environment.GetEnvironmentVariable(FilterVariable) is { Length: > 0 } filter) cases = [.. cases.Where(c => filter.Split(';').Any(c.ToString().Contains))];
        // "2/4" is the second quarter, for runs that have to be split
        if (Environment.GetEnvironmentVariable("BOTH_SIDES_PART")?.Split('/') is [var part, var parts]) cases = [.. cases.Where((_, index) => index % int.Parse(parts) == int.Parse(part) - 1)];
        var folder = Environment.GetEnvironmentVariable(OutputVariable);
        var findings = await new BothSidesRun(timing, cases, line =>
        {
            output.WriteLine(line);
            if (folder is not null) File.AppendAllText(Path.Combine(folder, "progress.log"), line + "\n");
        }).Run();
        var lines = findings.Select(finding => $"{timing}\t{finding.Case?.ToString() ?? "(all)"}\t{finding.Finding}").ToArray();
        if (folder is not null) File.WriteAllLines(Path.Combine(folder, $"findings-{timing}.tsv"), lines);
        lines.Should().BeEmpty();
    }

    private static WordCase[] AllCases(Timing timing)
    {
        WordEdit?[] inFlex = [null, .. SharedWordEdits.All.Where(edit => edit.InFlex is not null)];
        var onlyFlex = timing is Timing.OnlyFlexXFirst or Timing.OnlyFlexXSecond;
        WordEdit?[] inFwLite = [null, .. SharedWordEdits.All.Where(edit => edit.InFwLite is not null && (edit.InFlex is not null || !onlyFlex))];
        var pairs = (from flex in inFlex from fwLite in inFwLite where flex is not null || fwLite is not null select (flex, fwLite)).ToArray();
        // A third edit for each pair, another one each time
        return [.. pairs.Select((pair, index) => new WordCase(new SharedWord(index + 1), pair.flex, pair.fwLite,
            timing == Timing.AfterAnotherFlexUser ? inFlex[1 + (index * 7 + index / inFlex.Length) % (inFlex.Length - 1)] : null))];
    }
}
