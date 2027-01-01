using Xunit.Abstractions;

namespace SyncChecks.Simulator.BothSides;

/// <summary>
/// A FieldWorks user and an FwLite user change the same word before they know of each other, in every way that both can. Each pair has a word of its own,
/// so that hundreds of them fit in one Send/Receive. <see cref="WordJudge"/> knows only what each person changed.
/// </summary>
public class BothSidesTests(ITestOutputHelper output)
{
    private const string FilterVariable = "BOTH_SIDES_CASES";
    private const string PartVariable = "BOTH_SIDES_PART";
    private const string OutputVariable = "BOTH_SIDES_OUTPUT";

    // The first pair once stopped every later sync. The other two lost what somebody moved, when the move came late.
    private static readonly string[] _alwaysIncluded = ["example-deleted x sense-to-other-word", "other-word-deleted x sense-to-other-word", "sense-with-subsenses-deleted x example-to-other-sense"];

    [Theory]
    [InlineData(Timing.BeforeTheSync)]
    [InlineData(Timing.DuringTheSync)]
    [InlineData(Timing.AfterTheSync)]
    [InlineData(Timing.AfterAnotherFlexUser)]
    [InlineData(Timing.FwLiteDuringTheSync)]
    [FullRunData(Timing.FwLiteWhileAMergeWaits)]
    [FullRunData(Timing.WhileAMergeWaits)]
    [FullRunData(Timing.AfterARestart)]
    [FullRunData(Timing.AfterARolledBackCommit)]
    [FullRunData(Timing.AfterARolledBackMerge)]
    public async Task PairsOfEdits(Timing timing)
    {
        var all = AllCases(timing);
        // Other pairs for each timing
        var some = all.Where((word, index) => index % 16 == (int)timing || _alwaysIncluded.Any(word.ToString().StartsWith)).ToArray();
        var findings = await Run(timing, Environment.GetEnvironmentVariable(FullRun.Variable) == "1" ? all : some);
        findings.Where(finding => IsAlwaysWrong(timing, finding.Case, finding.Text)).Select(finding => $"{finding.Case}: {finding.Text}").Should().BeEmpty();
    }

    /// <summary>The same with what somebody merged in FieldWorks, when the server repeats that merge in FwLite</summary>
    [Theory]
    [InlineData(Timing.BeforeTheSync)]
    [FullRunData(Timing.DuringTheSync)]
    [FullRunData(Timing.AfterTheSync)]
    [FullRunData(Timing.AfterAnotherFlexUser)]
    [FullRunData(Timing.FwLiteDuringTheSync)]
    [FullRunData(Timing.AfterARestart)]
    public async Task PairsWithRepeatedMerges(Timing timing)
    {
        var merges = AllCases(timing).Where(word => word.InFlex?.Name.Contains("merged") == true).ToArray();
        merges.Should().NotBeEmpty();
        var findings = await Run(timing, Environment.GetEnvironmentVariable(FullRun.Variable) == "1" ? merges : [.. merges.Where((_, index) => index % 4 == 0)], repeatsMerges: true);
        findings.Where(finding => IsAlwaysWrong(timing, finding.Case, finding.Text)).Select(finding => $"{finding.Case}: {finding.Text}").Should().BeEmpty();
    }

    /// <summary>Prints everything that isn't as if nobody had been in the way, for people to judge. The two timings without FwLite show what FieldWorks does by itself.</summary>
    [FullRunTheory]
    [InlineData(Timing.BeforeTheSync)]
    [InlineData(Timing.DuringTheSync)]
    [InlineData(Timing.WhileAMergeWaits)]
    [InlineData(Timing.AfterTheSync)]
    [InlineData(Timing.AfterAnotherFlexUser)]
    [InlineData(Timing.FwLiteDuringTheSync)]
    [InlineData(Timing.FwLiteWhileAMergeWaits)]
    [InlineData(Timing.AfterARestart)]
    [InlineData(Timing.AfterARolledBackCommit)]
    [InlineData(Timing.AfterARolledBackMerge)]
    [InlineData(Timing.OnlyFlexXFirst)]
    [InlineData(Timing.OnlyFlexXSecond)]
    public async Task SurveyOfPairs(Timing timing)
    {
        var cases = AllCases(timing);
        if (Environment.GetEnvironmentVariable(FilterVariable) is { Length: > 0 } filter) cases = [.. cases.Where(c => filter.Split(';').Any(c.ToString().Contains))];
        // "2/4" is the second quarter
        if (Environment.GetEnvironmentVariable(PartVariable)?.Split('/') is [var part, var parts]) cases = [.. cases.Where((_, index) => index % int.Parse(parts) == int.Parse(part) - 1)];
        await Run(timing, cases);
    }

    private async Task<List<(WordCase? Case, string Text)>> Run(Timing timing, WordCase[] cases, bool? repeatsMerges = null)
    {
        var folder = Environment.GetEnvironmentVariable(OutputVariable);
        var findings = await new BothSidesRun(timing, cases, line =>
        {
            output.WriteLine(line);
            if (folder is not null) File.AppendAllText(Path.Combine(folder, "progress.log"), line + "\n");
        }, repeatsMerges).Run();
        var lines = findings.Select(finding => $"{timing}\t{finding.Case?.ToString() ?? "(all)"}\t{finding.Finding}").ToArray();
        foreach (var line in lines) output.WriteLine(line);
        if (folder is not null) await File.WriteAllLinesAsync(Path.Combine(folder, $"findings-{timing}.tsv"), lines);
        return findings;
    }

    /// <summary>
    /// The sync has to work, and everybody has to end up with the same. When nobody took anything away and they changed different things, everything has to be there too.
    /// Otherwise one of the two can lose, and Chorus can double what one moved and another edited. It does that to two FieldWorks users as well.
    /// </summary>
    private static bool IsAlwaysWrong(Timing timing, WordCase? word, string finding) => word is null
        || new[] { "BEFORE", "NOTHING CHANGED", "SIDES DIFFER", "NEW DEVICE DIFFERS", "REPLAY DIFFERS", "NOBODY DELETED", "NO FORM HAS" }.Any(finding.StartsWith)
        || (word.InFlex is not { Takes: true } && word.InFwLite is not { Takes: true } && word.ByAnother is not { Takes: true } && word.InFlex != word.InFwLite && !BothSetPartsOfSpeech(word) && !CorrectsAnEarlierForm(word, finding)
            && !IsLostBetweenFlexUsersToo(timing, word, finding));

    // When Chorus merges the two, see TwoFlexUsers_LoseTheSame. Without it, both edits arrive in the sync and nothing may be lost.
    private static bool IsLostBetweenFlexUsersToo(Timing timing, WordCase word, string finding) =>
        timing is Timing.DuringTheSync or Timing.WhileAMergeWaits or Timing.AfterARolledBackMerge or Timing.AfterTheSync && finding == LostBetweenFlexUsers(word);

    /// <summary>
    /// Chorus puts the old lexeme form back in its place for an edit of it, so the form that took its place loses what the edit left alone.
    /// And a picture that was added with a file gets the other file when somebody replaces that in the picture that had it.
    /// </summary>
    private static string? LostBetweenFlexUsers(WordCase word) => (word.InFlex?.Name, word.InFwLite?.Name) switch
    {
        ("lexeme-form-swapped", "lexeme-form") => "LOST M.lexeme.seh-Zxxx-x-audio by x: nothing is as before",
        ("lexeme-form-swapped", "recording-replaced") => $"LOST M.lexeme.seh by x: '{word.Word.Case} allomorph' is as before",
        ("picture-file-used-again", "picture-replaced") => "LOST NewPictureX.file by x: 'picture P0' is 'picture by l'",
        _ => null,
    };

    [Theory]
    [InlineData(Timing.OnlyFlexXFirst)]
    [InlineData(Timing.OnlyFlexXSecond)]
    public async Task TwoFlexUsers_LoseTheSame(Timing timing)
    {
        var cases = AllCases(timing).Where(word => LostBetweenFlexUsers(word) is not null).ToArray();
        cases.Should().HaveCount(3);
        var findings = await Run(timing, cases);
        findings.Where(finding => finding.Text.StartsWith("LOST")).Should().BeEquivalentTo(cases.Select(word => ((WordCase?)word, LostBetweenFlexUsers(word)!)));
    }

    // Whoever corrects a lexeme form that FieldWorks has made an allomorph by then corrects that allomorph. The run looks whether it has the correction.
    private static bool CorrectsAnEarlierForm(WordCase word, string finding) => word.CorrectsAnEarlierForm && finding.StartsWith("RULE M.lexeme.");

    // Meanings of a word with the same grammatical info share an object. When one person deletes it while another begins to use it, FixFwData clears the reference.
    // Two FieldWorks users lose it the same way. When the first one changed the object in place, as under "Grammatical Info. Details", the other meaning gets that part of speech.
    private static bool BothSetPartsOfSpeech(WordCase word) =>
        new[] { word.InFlex, word.InFwLite, word.ByAnother }.Count(edit => edit?.Name.StartsWith("part-of-speech") == true) > 1;

    private static WordCase[] AllCases(Timing timing)
    {
        var onlyFlex = timing is Timing.OnlyFlexXFirst or Timing.OnlyFlexXSecond;
        WordEdit?[] inFlex = [null, .. SharedWordEdits.All.Where(edit => edit.InFlex is not null)];
        WordEdit?[] inFwLite = [null, .. SharedWordEdits.All.Where(edit => edit.InFwLite is not null && (!onlyFlex || (edit.InFlex ?? edit.InFlexForComparison) is not null))];
        var pairs = (from flex in inFlex from fwLite in inFwLite where flex is not null || fwLite is not null select (flex, fwLite)).ToArray();
        // A third edit for each pair, another one each time
        return [.. pairs.Select((pair, index) => new WordCase(new SharedWord(index + 1), pair.flex, pair.fwLite,
            timing == Timing.AfterAnotherFlexUser ? inFlex[1 + (index * 7 + index / inFlex.Length) % (inFlex.Length - 1)] : null))];
    }
}
