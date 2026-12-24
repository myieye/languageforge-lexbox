using SyncChecks.Projects;
using Xunit.Abstractions;

namespace SyncChecks.GeneratedProjects;

public class FilledInProjectTests(ITestOutputHelper output)
{
    [Fact]
    public async Task EveryPropertyHasAValueAndSurvivesSaving()
    {
        await using var workspace = new Workspace();
        IReadOnlyDictionary<string, string> problems = null!;
        SortedDictionary<string, string> generated = null!;
        var project = await workspace.AddGeneratedProject("filled-in", FilledInProject.AnalysisWritingSystems, FilledInProject.VernacularWritingSystems, cache =>
        {
            problems = FilledInProject.Fill(cache);
            generated = new ProjectContents(cache).Read();
        });

        using var reopened = workspace.OpenCache(project);
        var contents = new ProjectContents(reopened);
        var read = contents.Read();
        generated.Except(read).Should().BeEmpty();
        read.Except(generated).Should().BeEmpty();

        var model = new LexiconModel(new ProjectEditor(reopened, "read-only").Model);
        var empty = model.Classes
            .SelectMany(classId => model.CoveredPropertiesOf(classId)
                .Where(property => !reopened.ServiceLocator.ObjectRepository.AllInstances(classId)
                    .Any(obj => obj.ClassID == classId && contents.Read(obj, property) is not null))
                .Select(property => model.NameOf(classId, property)))
            .ToArray();
        foreach (var name in empty) output.WriteLine($"{name}: {problems.GetValueOrDefault(name, "never tried")}");
        empty.Should().BeEquivalentTo(FilledInProject.CannotBeFilled.Keys,
            "a property must have a value, or be listed with the reason why it can't");
    }

    [Fact]
    public async Task ClassesThatAreLeftOutStillExist()
    {
        await using var workspace = new Workspace();
        await workspace.AddGeneratedProject("model", ["en"], ["qaa"], cache =>
        {
            var model = new ProjectEditor(cache, "read-only").Model;
            LexiconModel.NotLexicon.Keys.Should().OnlyContain(className => model.ClassExists(className));
        });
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
            await workspace.AddGeneratedProject("filled-in", FilledInProject.AnalysisWritingSystems, FilledInProject.VernacularWritingSystems, cache =>
            {
                FilledInProject.Fill(cache);
                contents = new ProjectContents(cache).ReadWithoutIds();
            });
            return contents;
        }
    }
}
