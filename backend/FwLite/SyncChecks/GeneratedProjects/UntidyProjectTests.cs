namespace SyncChecks.GeneratedProjects;

public class UntidyProjectTests
{
    [Fact]
    public void EverythingSurvivesSaving()
    {
        using var workspace = new GeneratedProjectWorkspace();
        var project = workspace.NewProject("untidy");
        SortedDictionary<string, string> generated;
        using (var cache = workspace.Create(project, UntidyProject.AnalysisWritingSystems, UntidyProject.VernacularWritingSystems))
        {
            UntidyProject.Fill(cache);
            generated = new ProjectContents(cache).Read();
        }

        using var reopened = workspace.Open(project);
        var read = new ProjectContents(reopened).Read();
        // liblcm itself loses these: it writes the space, but skips it when it reads the file
        generated.Except(read).Select(lost => lost.Value).Should().HaveCount(3).And.AllSatisfy(text => text.Should().Contain("> </Run>"));
        read.Except(generated).Should().BeEmpty();
    }

    [Fact]
    public void GeneratingAgainGivesTheSameContent()
    {
        var first = Generate();
        var second = Generate();
        first.Except(second).Should().BeEmpty();
        second.Except(first).Should().BeEmpty();
        second.Should().HaveSameCount(first);

        static string[] Generate()
        {
            using var workspace = new GeneratedProjectWorkspace();
            using var cache = workspace.Create(workspace.NewProject("untidy"), UntidyProject.AnalysisWritingSystems, UntidyProject.VernacularWritingSystems);
            UntidyProject.Fill(cache);
            return new ProjectContents(cache).ReadWithoutIds();
        }
    }
}
