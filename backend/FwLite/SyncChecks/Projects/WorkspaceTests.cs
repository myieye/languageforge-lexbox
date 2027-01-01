using MiniLcm.Models;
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
}
