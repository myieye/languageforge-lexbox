using Xunit.Abstractions;

namespace SyncChecks.GeneratedProjects;

public class FilledInProjectTests(ITestOutputHelper output)
{
    [Fact]
    public void EveryPropertyHasAValueAndSurvivesSaving()
    {
        using var workspace = new GeneratedProjectWorkspace();
        var project = workspace.NewProject("filled-in");
        IReadOnlyDictionary<string, string> problems;
        SortedDictionary<string, string> generated;
        using (var cache = workspace.Create(project, FilledInProject.AnalysisWritingSystems, FilledInProject.VernacularWritingSystems))
        {
            problems = FilledInProject.Fill(cache);
            generated = new ProjectContents(cache).Read();
        }

        using var reopened = workspace.Open(project);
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
    public void ClassesThatAreLeftOutStillExist()
    {
        using var workspace = new GeneratedProjectWorkspace();
        using var cache = workspace.Create(workspace.NewProject("model"), ["en"], ["qaa"]);
        var model = new ProjectEditor(cache, "read-only").Model;
        LexiconModel.NotLexicon.Keys.Should().OnlyContain(className => model.ClassExists(className));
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
            using var cache = workspace.Create(workspace.NewProject("filled-in"), FilledInProject.AnalysisWritingSystems, FilledInProject.VernacularWritingSystems);
            FilledInProject.Fill(cache);
            return new ProjectContents(cache).ReadWithoutIds();
        }
    }
}
