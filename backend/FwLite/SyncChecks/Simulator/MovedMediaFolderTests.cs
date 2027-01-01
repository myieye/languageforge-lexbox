using MiniLcm.Media;

namespace SyncChecks.Simulator;

/// <summary>A FLEx user chooses another folder for the linked files, in the project's properties. Send/Receive passes on the setting, but that folder is only on their computer.</summary>
public class MovedMediaFolderTests : IAsyncLifetime
{
    private const string Audio = "seh-Zxxx-x-audio";
    private const string OpenFault = "Open fault, PR #436 of the fork has the cure. It costs every recording and picture in FwLite.";
    private Simulation _simulation = null!;
    private FwLiteUser _fwLite = null!;

    public async Task InitializeAsync()
    {
        _simulation = await Simulation.Start();
        _fwLite = await _simulation.AddFwLiteUser("FwLite");
        // The simulation starts with an empty table of files, so the first merge gives them new ids
        (await _simulation.Server.Merge()).Error.Should().BeNull();
        await _fwLite.Sync();
    }

    public async Task DisposeAsync() => await _simulation.DisposeAsync();

    /// <summary>
    /// Fails, which is why it is skipped. The server finds no folder, so it takes all files for deleted in FLEx: it deletes them from its table and for every device,
    /// and the merge replaces each recording in FwLite by one that isn't there. FLEx still has the texts and the repository the files.
    /// This is with a path that is absolute on the server too. With a Windows path the merge fails instead.
    /// </summary>
    [Fact(Skip = OpenFault)]
    public async Task RecordingsAndPictures_StayInFwLite()
    {
        var before = await MediaOf(_fwLite);
        before.Should().NotBeEmpty().And.OnlyContain(use => use.Value != MediaUri.NotFoundString);
        var flex = await _simulation.AddFlexUser("x");

        await MoveFolder(flex, "/media/of/this/computer");

        (await MediaOf(_fwLite)).Should().Equal(before);
    }

    /// <summary>It heals what the fault above did to files that FLEx has: they come back, as new files. This passes.</summary>
    [Fact]
    public async Task RecordingsAndPictures_ComeBackWithTheFolder()
    {
        var before = await MediaOf(_fwLite);
        var flex = await _simulation.AddFlexUser("x");
        var folder = "";
        flex.Edit(cache => folder = cache.LangProject.LinkedFilesRootDir);

        await MoveFolder(flex, "/media/of/this/computer");
        await MoveFolder(flex, folder);

        var after = await MediaOf(_fwLite);
        after.Keys.Should().Equal(before.Keys);
        foreach (var (use, file) in after) (await _fwLite.OpenFile(new MediaUri(file))).Stream.Should().NotBeNull(use);
    }

    /// <summary>Fails too: the word loses the recording. Whether it comes back with the folder isn't tested.</summary>
    [Fact(Skip = OpenFault)]
    public async Task ARecordingMadeInFwLiteMeanwhile_StaysThere()
    {
        var flex = await _simulation.AddFlexUser("x");
        await MoveFolder(flex, "/media/of/this/computer");
        var saved = await _fwLite.Api.SaveFile(new MemoryStream([1, 2, 3]), new LcmFileMetadata("new.wav", "audio/wav"));
        var recording = saved.MediaUri!.Value.ToString();
        await _fwLite.Edit(1, e => e.CitationForm[Audio] = recording);
        await _fwLite.Sync();
        await _fwLite.UploadFiles();

        for (var i = 0; i < 2; i++)
        {
            (await _simulation.Server.Merge()).Error.Should().BeNull();
            await _fwLite.Sync();
        }

        (await _fwLite.Api.GetEntry(SimulatedProject.EntryId(1)))!.CitationForm[Audio].Should().Be(recording);
    }

    private async Task MoveFolder(FlexUser flex, string folder)
    {
        flex.Edit(cache => cache.LangProject.LinkedFilesRootDir = folder);
        await flex.SendReceive();
        (await _simulation.Server.Merge()).Error.Should().BeNull();
        await _fwLite.Sync();
        await flex.SendReceive();
    }

    private static async Task<IReadOnlyDictionary<string, string>> MediaOf(FwLiteUser user)
    {
        var entries = await user.Api.GetAllEntries().OrderBy(e => e.Id).ToArrayAsync();
        var recordings = entries.SelectMany(e => e.LexemeForm.Values.Concat(e.CitationForm.Values).Where(t => t.Key.Code == Audio), (e, text) => ($"recording of {e.Id}", text.Value));
        var pictures = entries.SelectMany(e => e.Senses).SelectMany(s => s.Pictures, (_, p) => ($"picture {p.Id}", p.MediaUri.ToString()));
        return recordings.Concat(pictures).ToDictionary(x => x.Item1, x => x.Item2);
    }
}
