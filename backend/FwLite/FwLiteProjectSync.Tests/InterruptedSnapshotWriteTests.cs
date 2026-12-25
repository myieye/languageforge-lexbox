using System.Collections.ObjectModel;
using FwDataMiniLcmBridge;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Models;
using SIL.Harmony.Config;

namespace FwLiteProjectSync.Tests;

public class InterruptedSnapshotWriteTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("interrupted-snapshot-write-test-");
    private readonly ProjectSnapshotService _service = new(Options.Create(new HarmonyConfig()));
    private FwDataProject Project => new("fw", _folder.FullName);

    public void Dispose() => _folder.Delete(recursive: true);

    private static ProjectSnapshot SnapshotWith(params PartOfSpeech[] partsOfSpeech) =>
        ProjectSnapshot.Empty with { PartsOfSpeech = partsOfSpeech };

    // Fails after a part of the snapshot has already reached the file, like a crash would
    private static ProjectSnapshot SnapshotThatFailsHalfway() => ProjectSnapshot.Empty with
    {
        Entries =
        [
            new Entry { Id = Guid.NewGuid(), Note = { { "en", new RichString(new string('x', 1_000_000), "en") } } },
            new Entry { Id = Guid.NewGuid(), Senses = [new Sense { SemanticDomains = new FailingList() }] },
        ]
    };

    private class FailingList() : Collection<SemanticDomain>(new FailingInnerList());

    private class FailingInnerList : List<SemanticDomain>, IEnumerable<SemanticDomain>
    {
        IEnumerator<SemanticDomain> IEnumerable<SemanticDomain>.GetEnumerator() => throw new IOException("interrupted");
    }

    [Fact]
    public async Task AnInterruptedWrite_KeepsTheOldSnapshot()
    {
        var old = SnapshotWith(new PartOfSpeech { Id = Guid.NewGuid(), Name = { { "en", "old" } } });
        await ProjectSnapshotService.SaveProjectSnapshot(Project, old);

        var act = () => ProjectSnapshotService.SaveProjectSnapshot(Project, SnapshotThatFailsHalfway());

        await act.Should().ThrowAsync<IOException>();
        (await _service.GetProjectSnapshot(Project)).Should().BeEquivalentTo(old);
        _folder.GetFiles().Should().ContainSingle();
    }

    [Fact]
    public async Task AnInterruptedFirstWrite_DoesNotCountAsSynced()
    {
        var act = () => ProjectSnapshotService.SaveProjectSnapshot(Project, SnapshotThatFailsHalfway());

        await act.Should().ThrowAsync<IOException>();
        ProjectSnapshotService.HasSyncedSuccessfully(Project).Should().BeFalse();
        (await _service.GetProjectSnapshot(Project)).Should().BeNull();
    }

    [Fact]
    public async Task AWriteAfterAnInterruptedOne_Works()
    {
        await FluentActions.Awaiting(() => ProjectSnapshotService.SaveProjectSnapshot(Project, SnapshotThatFailsHalfway()))
            .Should().ThrowAsync<IOException>();
        var snapshot = SnapshotWith(new PartOfSpeech { Id = Guid.NewGuid(), Name = { { "en", "new" } } });

        await ProjectSnapshotService.SaveProjectSnapshot(Project, snapshot);

        (await _service.GetProjectSnapshot(Project)).Should().BeEquivalentTo(snapshot);
        _folder.GetFiles().Should().ContainSingle();
    }

    [Fact]
    public async Task TwoWritesAtOnce_DoNotPublishAnUnfinishedFile()
    {
        var path = Path.Combine(_folder.FullName, "file.txt");
        var otherIsHalfway = new TaskCompletionSource();
        var otherMayGoOn = new TaskCompletionSource();
        var other = AtomicFile.Write(path, async file =>
        {
            await file.WriteAsync("unfini"u8.ToArray());
            await file.FlushAsync();
            otherIsHalfway.SetResult();
            await otherMayGoOn.Task;
            await file.WriteAsync("shed"u8.ToArray());
            throw new IOException("interrupted");
        });
        await otherIsHalfway.Task;

        await AtomicFile.Write(path, async file => await file.WriteAsync("finished"u8.ToArray()));
        otherMayGoOn.SetResult();
        await FluentActions.Awaiting(() => other).Should().ThrowAsync<IOException>();

        (await File.ReadAllTextAsync(path)).Should().Be("finished");
    }
}
