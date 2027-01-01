using SyncChecks.GeneratedProjects;
using SyncChecks.Projects;
using Xunit.Abstractions;

namespace SyncChecks.RandomFlex;

public class FlexFieldsTests(ITestOutputHelper output)
{
    /// <summary>A field that a new LibLCM adds fails here, until <see cref="RawFwData.FwLiteSupport"/> says what sync does with it.</summary>
    [Fact]
    public async Task EveryFieldOfTheLexicon_HasAMark()
    {
        await using var workspace = new Workspace();
        (string Name, Mark Mark)[] fields = [];
        await workspace.AddGeneratedProject("fields", ["en", "fr"], ["qaa-x-alpha", "qaa-x-beta"], cache =>
        {
            FilledInProject.Fill(cache);
            fields = [.. new FlexFields(new ProjectEditor(cache, "read-only").Model).All.SelectMany(FlexFields.RawNames).Distinct().Select(name => (name, FlexFields.MarkOf(name)))];
        });
        output.WriteLine(string.Join('\n', fields.OrderBy(f => f.Name, StringComparer.Ordinal).Select(f => $"{f.Name}\t{f.Mark}")));
        foreach (var mark in fields.GroupBy(f => f.Mark)) output.WriteLine($"{mark.Key}, {mark.Count()}");
        fields.Should().Contain(f => f.Mark == Mark.Synced);
        fields.Where(f => f.Mark == Mark.Missing).Should().BeEmpty("sync has to do something with each, or leave it as it is");
        FlexFields.ListedGaps.Except(fields.Where(f => f.Mark == Mark.KnownGap).Select(f => f.Name)).Should().BeEmpty("a gap that is gone has to leave the list");
        fields.Select(f => (f.Name, f.Mark)).Except(FlexFields.Agreed.Select(f => (f.Key, f.Value))).Should().BeEmpty("flex-fields.tsv needs a line for each field of a new LibLCM, after somebody looked at what sync does with it");
        FlexFields.Agreed.Keys.Except(fields.Select(f => f.Name)).Should().BeEmpty("a field that is gone has to leave flex-fields.tsv");
    }
}
