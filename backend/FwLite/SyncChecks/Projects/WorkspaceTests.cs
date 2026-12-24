using MiniLcm.Models;
using SIL.WritingSystems;
using SyncChecks.RawFwData;

namespace SyncChecks.Projects;

public class WorkspaceTests
{
    // liblcm shares writing systems between projects, so an edit in one could show up in the other
    [Fact]
    public async Task WritingSystemEdit_DoesNotReachAnotherWorkspace()
    {
        var history = new ProjectHistory(await SeedProject.Sena3.GetRepository());
        await using var edited = new Workspace();
        await using var other = new Workspace();
        var editedProject = await AddSena3(edited);
        var otherProject = await AddSena3(other);
        var before = (Edited: editedProject.ReadFiles(), Other: otherProject.ReadFiles());

        using (var api = editedProject.Open())
        {
            var writingSystem = (await api.GetWritingSystems()).Vernacular[0];
            var update = new MiniLcm.UpdateObjectInput<WritingSystem>().Set(ws => ws.Abbreviation, "Edited");
            await api.UpdateWritingSystem(writingSystem.WsId, writingSystem.Type, update);
            api.Save();
        }
        await editedProject.CloseAndWaitUntilWritten();
        RawComparison.FindDamage(before.Edited, editedProject.ReadFiles()).Should().NotBeEmpty("the edit has to be in the files");

        using (var api = otherProject.Open())
        {
            (await api.GetWritingSystems()).Vernacular.Should().NotContain(ws => ws.Abbreviation == "Edited");
            api.Save();
        }
        await otherProject.CloseAndWaitUntilWritten();
        RawComparison.FindDamage(before.Other, otherProject.ReadFiles()).Should().BeEmpty();

        Task<FlexProject> AddSena3(Workspace workspace) => workspace.AddFlexProject("sena-3", project => history.CheckOut("tip", project));
    }

    // liblcm keeps a copy of each writing system in a folder that projects share, and starts a new one from the copy
    [Fact]
    public async Task NewWritingSystem_GetsNothingFromAnotherWorkspace()
    {
        const string code = "qaa-x-shared";
        var history = new ProjectHistory(await SeedProject.Sena3.GetRepository());
        await using var first = new Workspace();
        await using var other = new Workspace();

        (await CreateWritingSystem(first, "first", "Some Font")).Should().NotBe("Some Font");
        (await CreateWritingSystem(first, "second", null)).Should().Be("Some Font", "projects of one workspace do share it");
        (await CreateWritingSystem(other, "third", null)).Should().NotBe("Some Font");

        async Task<string?> CreateWritingSystem(Workspace workspace, string project, string? newFont)
        {
            var flex = await workspace.AddFlexProject(project, files => history.CheckOut("tip", files));
            string? font;
            using (var api = flex.Open())
            {
                var writingSystems = api.Cache.ServiceLocator.WritingSystemManager;
                writingSystems.GetOrSet(code, out var created);
                font = created.DefaultFont?.Name;
                if (newFont is not null) created.DefaultFont = new FontDefinition(newFont);
                writingSystems.Save();
            }
            await flex.CloseAndWaitUntilWritten();
            return font;
        }
    }
}
