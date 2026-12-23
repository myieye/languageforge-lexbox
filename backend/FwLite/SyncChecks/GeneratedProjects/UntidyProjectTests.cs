using SyncChecks.Projects;

namespace SyncChecks.GeneratedProjects;

public class UntidyProjectTests
{
    [Fact]
    public async Task EverythingSurvivesSaving()
    {
        await using var workspace = new Workspace();
        SortedDictionary<string, string> generated = null!;
        var project = await workspace.AddGeneratedProject("untidy", UntidyProject.AnalysisWritingSystems, UntidyProject.VernacularWritingSystems, cache =>
        {
            UntidyProject.Fill(cache);
            generated = new ProjectContents(cache).Read();
        });

        using var reopened = workspace.OpenCache(project);
        var read = new ProjectContents(reopened).Read();
        // liblcm itself loses these: it writes the space, but skips it when it reads the file
        generated.Except(read).Select(lost => lost.Value).Should().HaveCount(3).And.AllSatisfy(text => text.Should().Contain("> </Run>"));
        read.Except(generated).Should().BeEmpty();
    }

    [Fact]
    public async Task GeneratingAgainGivesTheSameContent()
    {
        var first = await Generate();
        var second = await Generate();
        first.Except(second).Should().BeEmpty();
        second.Except(first).Should().BeEmpty();
        second.Should().HaveSameCount(first);

        static async Task<string[]> Generate()
        {
            await using var workspace = new Workspace();
            string[] contents = [];
            await workspace.AddGeneratedProject("untidy", UntidyProject.AnalysisWritingSystems, UntidyProject.VernacularWritingSystems, cache =>
            {
                UntidyProject.Fill(cache);
                contents = new ProjectContents(cache).ReadWithoutIds();
            });
            return contents;
        }
    }
}
