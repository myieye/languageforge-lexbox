using System.Text;
using FwLiteShared.LocalSync;
using LcmCrdt.MediaServer;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Media;
using SIL.Harmony;
using SIL.Harmony.Resource;
using static LcmCrdt.Tests.LocalSync.LocalSyncTestHelpers;

namespace LcmCrdt.Tests.LocalSync;

/// <summary>
/// Files that got damaged on the way through a sync folder. One that isn't on Lexbox yet must never be taken for the
/// real one, because the first device to reach Lexbox uploads its copy for everybody.
/// </summary>
public class DamagedMediaSyncTests : IAsyncLifetime
{
    private static readonly Guid ProjectId = Guid.Parse("4d6f8a1c-3e5b-4c7d-9f2a-7b9d1e3f5a8c");
    private static readonly byte[] Good = Encoding.UTF8.GetBytes("pretend this is a recording of a whole story");
    private static readonly byte[] Shortened = Good[..10];
    private readonly TempFolder _folder = new();
    private readonly TempFolder _aFiles = new();
    private readonly TempFolder _bFiles = new();
    private readonly MiniLcmApiFixture _a;
    private readonly MiniLcmApiFixture _b;

    public DamagedMediaSyncTests()
    {
        _a = CreateDevice(_aFiles, seedWs: true);
        _b = CreateDevice(_bFiles, seedWs: false);
    }

    private static MiniLcmApiFixture CreateDevice(TempFolder files, bool seedWs) =>
        MiniLcmApiFixture.Create(seedWs, ProjectId, services =>
        {
            AddLocalSyncServices(services);
            services.Configure<LcmCrdtConfig>(config => config.ProjectPath = files.Path);
        });

    public async Task InitializeAsync()
    {
        await _a.InitializeAsync();
        await _b.InitializeAsync();
        await MakeEditor(_a, "user-a");
        await MakeEditor(_b, "user-b");
        await _b.DataModel.SyncWith(_a.DataModel);
    }

    public async Task DisposeAsync()
    {
        await _b.DisposeAsync();
        await _a.DisposeAsync();
        _folder.Dispose();
        _aFiles.Dispose();
        _bFiles.Dispose();
    }

    private async Task<FolderSyncResult> Sync(MiniLcmApiFixture device)
    {
        var result = await device.GetService<FolderSyncService>().SyncWithFolder(_folder.Path);
        result.Synced.Should().BeTrue();
        return result;
    }

    private static async Task<HarmonyResource<LcmFileMetadata>> Record(MiniLcmApiFixture device, byte[] content, string fileName = "story.wav", long? claimedSize = null)
    {
        var (resource, _) = await device.GetService<LcmMediaService>()
            .SaveFile(new MemoryStream(content), new LcmFileMetadata(fileName, "audio/wav", SizeInBytes: claimedSize));
        resource.RemoteId.Should().BeNull("the tests are offline");
        return resource;
    }

    private string FileInFolder(Guid resourceId) =>
        Directory.EnumerateFiles(Path.Combine(_folder.Path, "sena-3", "media", resourceId.ToString("N"))).Should().ContainSingle().Subject;

    private static async Task<byte[]?> BytesOn(MiniLcmApiFixture device, Guid resourceId)
    {
        var file = await device.GetService<LcmMediaService>().GetFileStream(resourceId, downloadIfMissing: false);
        if (file.Result != ReadFileResult.Success) return null;
        await using var stream = file.Stream!;
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy);
        return copy.ToArray();
    }

    private static async Task<Guid[]> WouldUpload(MiniLcmApiFixture device) =>
        [.. (await device.GetService<ResourceService<LcmFileMetadata>>().ListResourcesPendingUpload()).Select(r => r.Id)];

    public static TheoryData<byte[]> DamagedFiles => new([], Shortened, [.. Good, 0, 0]);

    [Theory]
    [MemberData(nameof(DamagedFiles))]
    public async Task ADamagedFile_IsRefusedAndNeverUploaded_AndAGoodCopyReplacesIt(byte[] damaged)
    {
        var recording = (await Record(_a, Good)).Id;
        await Sync(_a);
        await File.WriteAllBytesAsync(FileInFolder(recording), damaged);

        var refused = await Sync(_b);

        (refused.MediaReceived, refused.MediaFailed).Should().Be((0, 1));
        (await BytesOn(_b, recording)).Should().BeNull();
        (await WouldUpload(_b)).Should().BeEmpty();
        Directory.Exists(Path.Combine(_bFiles.Path, "sena-3")).Should().BeFalse("nothing of the damaged file is left behind");

        (await Sync(_a)).MediaSent.Should().Be(1);
        (await File.ReadAllBytesAsync(FileInFolder(recording))).Should().Equal(Good);

        var accepted = await Sync(_b);
        (accepted.MediaReceived, accepted.MediaFailed).Should().Be((1, 0));
        (await BytesOn(_b, recording)).Should().Equal(Good);
        (await WouldUpload(_b)).Should().Equal(recording);
    }

    [Fact]
    public async Task ADamagedFile_DoesNotStopTheOthers()
    {
        var damaged = (await Record(_a, Good, "a.wav")).Id;
        var good = (await Record(_a, Encoding.UTF8.GetBytes("another recording"), "b.wav")).Id;
        await Sync(_a);
        await File.WriteAllBytesAsync(FileInFolder(damaged), Shortened);

        var result = await Sync(_b);

        (result.MediaReceived, result.MediaFailed).Should().Be((1, 1));
        (await BytesOn(_b, good)).Should().NotBeNull();
    }

    [Fact]
    public async Task AFileStillBeingWritten_IsTakenOnceItIsComplete()
    {
        var recording = (await Record(_a, Good)).Id;
        await Sync(_a);
        // as when a sync program or the file manager is still copying into the shared folder
        await using (var writer = new FileStream(FileInFolder(recording), FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
        {
            await writer.WriteAsync(Shortened);
            await writer.FlushAsync();
            (await Sync(_b)).MediaFailed.Should().Be(1);
            await writer.WriteAsync(Good.AsMemory(Shortened.Length));
        }

        (await Sync(_b)).MediaReceived.Should().Be(1);

        (await BytesOn(_b, recording)).Should().Equal(Good);
    }

    [Fact]
    public async Task AnUploadedFileReplacedInFieldWorks_IsAcceptedThoughItsRecordedSizeIsOutdated()
    {
        var picture = Guid.NewGuid();
        var replaced = Path.Combine(_aFiles.Path, "replaced.jpg");
        await File.WriteAllBytesAsync(replaced, Good);
        await _a.GetService<LcmMediaService>().AddExistingRemoteResource(picture, replaced,
            new LcmFileMetadata("picture.jpg", "image/jpeg", SizeInBytes: 5));

        (await Sync(_a)).MediaSent.Should().Be(1);
        var received = await Sync(_b);
        var again = await Sync(_a);

        (received.MediaReceived, received.MediaFailed).Should().Be((1, 0));
        (await BytesOn(_b, picture)).Should().Equal(Good);
        (await WouldUpload(_b)).Should().BeEmpty();
        (again.MediaSent, again.MediaReceived, again.MediaFailed).Should().Be((0, 0, 0), "it isn't sent over and over");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFileWithoutARecordedSize_IsAcceptedUnlessItIsEmpty(bool empty)
    {
        // as recorded by a version that didn't store sizes
        var recording = Guid.NewGuid();
        var path = Path.Combine(_aFiles.Path, "old.wav");
        await File.WriteAllBytesAsync(path, Good);
        await _a.GetService<ResourceService<LcmFileMetadata>>().AddLocalResource(path, Guid.NewGuid(), new LcmFileMetadata("old.wav", "audio/wav"), recording);
        await Sync(_a);
        await File.WriteAllBytesAsync(FileInFolder(recording), empty ? [] : Shortened);

        var result = await Sync(_b);

        (result.MediaReceived, result.MediaFailed).Should().Be(empty ? (0, 1) : (1, 0));
    }

    [Fact]
    public async Task AnEmptyFileThatWasAddedEmpty_IsNotTakenForDamaged()
    {
        var recording = (await Record(_a, [])).Id;
        await Sync(_a);

        (await Sync(_b)).MediaReceived.Should().Be(1);

        (await BytesOn(_b, recording)).Should().BeEmpty();
    }

    [Fact]
    public async Task TheRecordedSizeIsMeasured_SoAWrongClaimCannotMakeAGoodFileRefused()
    {
        var recording = await Record(_a, Good, claimedSize: 5);
        recording.Metadata!.SizeInBytes.Should().Be(Good.Length);
        await Sync(_a);

        (await Sync(_b)).MediaReceived.Should().Be(1);
    }

    [Fact]
    public async Task ADamagedFileThatWasTakenEarlier_IsReplacedByAGoodCopy()
    {
        var recording = (await Record(_a, Good)).Id;
        await Sync(_a);
        await Sync(_b);
        // as if this device had taken it before sizes were compared
        var local = (await _b.GetService<LcmMediaService>().AllResources()).Single(r => r.Id == recording).LocalPath!;
        await File.WriteAllBytesAsync(local, Shortened);

        var result = await Sync(_b);

        (result.MediaReceived, result.MediaSent, result.MediaFailed).Should().Be((1, 0, 0));
        (await File.ReadAllBytesAsync(local)).Should().Equal(Good);
        Directory.EnumerateFiles(Path.GetDirectoryName(local)!).Should().Equal(local);
    }

    [Fact]
    public async Task ADamagedFileOnThisDevice_IsReportedAndNotSentToTheFolder()
    {
        var recording = await Record(_a, Good);
        await File.WriteAllBytesAsync(recording.LocalPath!, Shortened);

        var result = await Sync(_a);

        (result.MediaSent, result.MediaFailed).Should().Be((0, 1));
        Directory.Exists(Path.Combine(_folder.Path, "sena-3", "media")).Should().BeFalse();
        (await File.ReadAllBytesAsync(recording.LocalPath!)).Should().Equal(Shortened, "half a recording is better than none");
    }

    [Fact]
    public async Task AFileThatIsGoneFromThisDevice_IsTakenFromTheFolderAgain()
    {
        var recording = (await Record(_a, Good)).Id;
        await Sync(_a);
        await Sync(_b);
        File.Delete((await _b.GetService<LcmMediaService>().AllResources()).Single(r => r.Id == recording).LocalPath!);

        (await Sync(_b)).MediaReceived.Should().Be(1);

        (await BytesOn(_b, recording)).Should().Equal(Good);
    }

    [Fact]
    public async Task ADeletedRecordingWhoseFileIsGoneToo_IsNotReportedAsFailed()
    {
        var recording = (await Record(_a, Good)).Id;
        await Sync(_a);
        await Sync(_b);
        await _a.GetService<LcmMediaService>().DeleteResource(recording);
        File.Delete((await _b.GetService<LcmMediaService>().AllResources()).Single(r => r.Id == recording).LocalPath!);
        await _b.DataModel.SyncWith(_a.DataModel);

        var result = await Sync(_b);

        (result.MediaReceived, result.MediaFailed).Should().Be((0, 0));
    }
}
