using System.Text;
using FwLiteShared.LocalSync;

namespace LcmCrdt.Tests.LocalSync;

public class FolderMediaStoreTests
{
    private static readonly Guid ResourceId = Guid.Parse("1a3c5e7b-9d0f-4b2d-8f4a-6c8e0b2d4f91");

    private static async Task<string> PutAndGetName(FolderMediaStore store, string fileName)
    {
        await store.Put(ResourceId, new MemoryStream(Encoding.UTF8.GetBytes("bytes")), fileName);
        await using var stored = await store.Get(ResourceId);
        return stored!.FileName;
    }

    [Fact]
    public async Task AFileNameIllegalOnSomePlatforms_IsMadeSafe()
    {
        // legal on Linux, but not on Windows or on exFAT/FAT32 USB drives
        using var folder = new TempFolder();

        var name = await PutAndGetName(new FolderMediaStore(folder.Path), "interview 3:2?.wav");

        name.Should().NotContainAny(":", "?").And.EndWith(".wav");
    }

    [Fact]
    public async Task AFileWhoseRealNameEndsInTmp_IsStored()
    {
        using var folder = new TempFolder();
        var store = new FolderMediaStore(folder.Path);

        var name = await PutAndGetName(store, "session.tmp");

        name.Should().Be("session.tmp");
        (await store.FileLengths()).Keys.Should().Equal(ResourceId);
    }

    [Fact]
    public async Task AFileThatLinksOutsideTheFolder_IsNotRead()
    {
        using var folder = new TempFolder();
        using var outside = new TempFolder();
        var secret = Path.Combine(outside.Path, "secret.txt");
        await File.WriteAllTextAsync(secret, "not for the drive");
        var resourceDirectory = Path.Combine(folder.Path, "media", ResourceId.ToString("N"));
        Directory.CreateDirectory(resourceDirectory);
        File.CreateSymbolicLink(Path.Combine(resourceDirectory, "picture.jpg"), secret);
        var store = new FolderMediaStore(folder.Path);

        (await store.FileLengths()).Should().BeEmpty();
        (await store.Get(ResourceId)).Should().BeNull();
    }

    [Fact]
    public async Task AResourceFolderThatLinksOutsideTheFolder_IsNotWritten()
    {
        using var folder = new TempFolder();
        using var outside = new TempFolder();
        Directory.CreateDirectory(Path.Combine(folder.Path, "media"));
        Directory.CreateSymbolicLink(Path.Combine(folder.Path, "media", ResourceId.ToString("N")), outside.Path);
        var store = new FolderMediaStore(folder.Path);

        var put = () => store.Put(ResourceId, new MemoryStream(Encoding.UTF8.GetBytes("bytes")), "picture.jpg");

        await put.Should().ThrowAsync<IOException>();
        Directory.EnumerateFileSystemEntries(outside.Path).Should().BeEmpty();
    }

    [Fact]
    public async Task AFileIsReplaced_AlsoWhenItHadAnotherName()
    {
        using var folder = new TempFolder();
        var store = new FolderMediaStore(folder.Path);
        await store.Put(ResourceId, new MemoryStream([1]), "old name.jpg");

        await store.Put(ResourceId, new MemoryStream([1, 2, 3]), "apple.jpg");

        (await store.FileLengths()).Should().Equal(new Dictionary<Guid, long> { [ResourceId] = 3 });
        Directory.EnumerateFiles(Path.Combine(folder.Path, "media", ResourceId.ToString("N"))).Select(Path.GetFileName)
            .Should().Equal("apple.jpg");
    }

    [Theory]
    [InlineData("._apple.jpg")]
    [InlineData(".DS_Store")]
    [InlineData("Thumbs.db")]
    [InlineData("desktop.ini")]
    public async Task FilesOfTheOperatingSystem_AreNotTakenForTheMediaFile(string systemFile)
    {
        using var folder = new TempFolder();
        var store = new FolderMediaStore(folder.Path);
        var directory = Directory.CreateDirectory(Path.Combine(folder.Path, "media", ResourceId.ToString("N")));
        await File.WriteAllBytesAsync(Path.Combine(directory.FullName, systemFile), [1, 2]);
        (await store.FileLengths()).Should().BeEmpty();

        await store.Put(ResourceId, new MemoryStream([1, 2, 3]), "zebra.jpg");

        (await store.FileLengths())[ResourceId].Should().Be(3);
        await using var stored = await store.Get(ResourceId);
        stored!.FileName.Should().Be("zebra.jpg");
        File.Exists(Path.Combine(directory.FullName, systemFile)).Should().BeTrue();
    }
}
