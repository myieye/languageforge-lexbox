using System.IO.Compression;
using System.Security.Cryptography;

namespace SyncChecks.Projects;

/// <summary>
/// A FLEx project that CI downloads for its tests. The ids and checksums are those in .github/workflows/build-test-repos.yaml.
/// </summary>
/// <param name="Name">The folder inside the zip, which holds a Mercurial repository and nothing else</param>
/// <param name="ExcludedFromCache">Paths in the zip to leave out, because they are large and no check reads them</param>
public record SeedProject(string Name, string DriveId, string Sha256, string? ExcludedFromCache = null)
{
    public static readonly SeedProject Sena3 = new("sena-3",
        "1I-hwc0RHoQqW774gbS5qR-GHa1E7BlsS",
        "bec5131799db07bf8d84d8fc1f3169fb2574f2a1f4c37f6898eab563a4ae95b8");

    /// <summary>About 600 commits of history. Nearly all of its 767 MB is the history of its media files.</summary>
    public static readonly SeedProject Elawa = new("elawa-dev-flex",
        "1Jk-eSDho8ATBMS-Kmfatwi-MWQth26ro",
        "e3608f1e3188ce5fdb166fbf9d5aad06558db68efa079fb453881572b50cb8e3",
        ExcludedFromCache: "elawa-dev-flex/.hg/store/data/_linked_files/");

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };
    private static readonly SemaphoreSlim DownloadLock = new(1);

    /// <summary>The folder with the project's Mercurial repository, downloaded on first use. Don't change anything in it.</summary>
    public async Task<string> GetRepository()
    {
        var repository = Path.Combine(TestData.CacheFolder, Name);
        await DownloadLock.WaitAsync();
        try
        {
            if (!Directory.Exists(repository)) await DownloadTo(repository);
            return repository;
        }
        finally
        {
            DownloadLock.Release();
        }
    }

    private async Task DownloadTo(string repository)
    {
        // Next to its destination, so that the finished folder can be moved there in one step
        var unfinished = Directory.CreateDirectory(Path.Combine(TestData.CacheFolder, $"{Name}.{Guid.NewGuid():N}.tmp")).FullName;
        try
        {
            var zipPath = Path.Combine(unfinished, "download.zip");
            await DownloadVerified(zipPath);
            await using (var zip = await ZipFile.OpenReadAsync(zipPath))
            {
                foreach (var entry in zip.Entries)
                {
                    if (entry.FullName.EndsWith('/')) continue;
                    if (ExcludedFromCache is not null && entry.FullName.StartsWith(ExcludedFromCache)) continue;
                    var path = Path.Combine(unfinished, entry.FullName);
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    await entry.ExtractToFileAsync(path);
                }
            }
            Directory.Move(Path.Combine(unfinished, Name), repository);
        }
        finally
        {
            Directory.Delete(unfinished, true);
        }
    }

    // Google Drive now and then returns an error page instead of the file, so check every download and try again
    private async Task DownloadVerified(string zipPath)
    {
        const int attempts = 5;
        var url = $"https://drive.usercontent.google.com/download?id={DriveId}&export=download&confirm=t";
        for (var attempt = 1; ; attempt++)
        {
            string problem;
            try
            {
                await using (var download = await Http.GetStreamAsync(url))
                await using (var file = File.Create(zipPath))
                    await download.CopyToAsync(file);
                await using var written = File.OpenRead(zipPath);
                var checksum = Convert.ToHexStringLower(await SHA256.HashDataAsync(written));
                if (checksum == Sha256) return;
                problem = $"its checksum is {checksum}";
            }
            catch (Exception e) when (e is HttpRequestException or IOException or TaskCanceledException)
            {
                problem = e.Message;
            }
            if (attempt == attempts) throw new InvalidOperationException($"Could not download {Name}: {problem}");
            await Task.Delay(TimeSpan.FromSeconds(5 * attempt));
        }
    }
}
