using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using FwLiteShared.LocalSync;
using FwLiteShared.LocalSync.Hosting;
using LcmCrdt.MediaServer;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Media;
using SIL.Harmony.Resource;
using static LcmCrdt.Tests.LocalSync.LocalSyncTestHelpers;

namespace LcmCrdt.Tests.LocalSync;

/// <summary>
/// Pictures and recordings between a host and a joiner over real HTTP on loopback, through a proxy that can cut the
/// connection. A damaged or wrong file must never become a device's copy: it would be uploaded to Lexbox for everybody.
/// </summary>
public class MediaOverWifiTests : IAsyncLifetime
{
    private static readonly Guid ProjectId = Guid.Parse("7c9e1a3b-5d6f-4b8a-9c0d-1e2f3a4b5c6d");
    private const int PieceSize = 256 * 1024;
    private static readonly byte[] Small = Encoding.UTF8.GetBytes("pretend this is a recording of a whole story");
    private readonly TempFolder _hostFiles = new();
    private readonly TempFolder _joinerFiles = new();
    private readonly MiniLcmApiFixture _host;
    private readonly MiniLcmApiFixture _joiner;
    private HostingInfo _hosting = null!;
    private JoinStatus _approved = null!;
    private CuttingProxy _wifi = null!;

    public MediaOverWifiTests()
    {
        _host = CreateDevice(_hostFiles, seedWs: true);
        _joiner = CreateDevice(_joinerFiles, seedWs: false);
    }

    private static MiniLcmApiFixture CreateDevice(TempFolder files, bool seedWs) =>
        MiniLcmApiFixture.Create(seedWs, ProjectId, services =>
        {
            AddLocalSyncServices(services);
            services.Configure<LcmCrdtConfig>(config => config.ProjectPath = files.Path);
        });

    public async Task InitializeAsync()
    {
        await _host.InitializeAsync();
        await _joiner.InitializeAsync();
        await MakeEditor(_host, "host-user");
        await MakeEditor(_joiner, "joiner-user");
        await _joiner.DataModel.SyncWith(_host.DataModel);
        _hosting = await _host.GetService<LocalSyncHosting>()
            .StartHosting(_host.GetService<CurrentProjectService>().Project, new HostingNetwork.Existing(IPAddress.Loopback));
        _wifi = new CuttingProxy(_hosting.Port);
        _approved = await Join();
    }

    public async Task DisposeAsync()
    {
        await Session.Leave();
        await _host.GetService<LocalSyncHosting>().StopHosting();
        _wifi.Dispose();
        await _joiner.DisposeAsync();
        await _host.DisposeAsync();
        _hostFiles.Dispose();
        _joinerFiles.Dispose();
    }

    private LocalSyncJoiner Joiner => _joiner.GetService<LocalSyncJoiner>();
    private LocalSyncJoinSession Session => _joiner.GetService<LocalSyncJoinSession>();

    private async Task<JoinStatus> Join()
    {
        Joiner.PollInterval = TimeSpan.FromMilliseconds(20);
        _hosting.Session.AutoApprove = true;
        var status = await Joiner.Join(_wifi.Address, "Amina's phone");
        _hosting.Session.AutoApprove = false;
        return status;
    }

    private FullDevice? _fullDevice;

    /// <summary>What the app does after joining: text, then media.</summary>
    private async Task<int> Sync(Action<MediaCopyProgress>? onProgress = null)
    {
        (await Joiner.Sync(_wifi.Address, _approved)).Synced.Should().BeTrue();
        var result = await Joiner.CopyMedia(_wifi.Address, _approved, onProgress ?? (_ => { }), CancellationToken.None);
        _fullDevice = result.FullDevice;
        return result.Failed;
    }

    private static async Task<HarmonyResource<LcmFileMetadata>> Record(MiniLcmApiFixture device, byte[] content, string fileName = "story.wav")
    {
        var (resource, _) = await device.GetService<LcmMediaService>()
            .SaveFile(new MemoryStream(content), new LcmFileMetadata(fileName, "audio/wav"));
        resource.RemoteId.Should().BeNull("the tests are offline");
        return resource;
    }

    private static byte[] Recording(double pieces)
    {
        var content = new byte[(int)(pieces * PieceSize)];
        new Random(content.Length).NextBytes(content);
        return content;
    }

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

    private static string[] Partials(TempFolder device) =>
        Directory.GetFiles(device.Path, ".partial-*", SearchOption.AllDirectories);

    private HttpClient Client(string? token)
    {
        var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{_hosting.Port}") };
        if (token is not null) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static string PutUrl(Guid resourceId, byte[] content, long offset = 0, string name = "story.wav", Guid? project = null, string? hash = null) =>
        $"{LocalSyncProtocol.MediaPath}/{project ?? ProjectId}/{resourceId}?name={Uri.EscapeDataString(name)}&length={content.Length}" +
        $"&sha256={hash ?? Convert.ToHexStringLower(SHA256.HashData(content))}&offset={offset}";

    [Fact]
    public async Task FilesTravelBothWays_AndTheUploadToLexboxStaysPending()
    {
        var big = Recording(2.5);
        var exact = Recording(1);
        var fromHost = (await Record(_host, big, "Bärenhöhle & 50%+1 #1.wav")).Id;
        var exactFromHost = (await Record(_host, exact, "exact.wav")).Id;
        var emptyFromHost = (await Record(_host, [], "empty.wav")).Id;
        var fromJoiner = (await Record(_joiner, big.Reverse().ToArray(), "熊 & 50%+1 #1.wav")).Id;
        var emptyFromJoiner = (await Record(_joiner, [], "empty.wav")).Id;
        var progress = new List<MediaCopyProgress>();

        (await Sync(progress.Add)).Should().Be(0);

        (await BytesOn(_joiner, fromHost)).Should().Equal(big);
        (await BytesOn(_joiner, exactFromHost)).Should().Equal(exact);
        (await BytesOn(_joiner, emptyFromHost)).Should().BeEmpty();
        (await BytesOn(_host, fromJoiner)).Should().Equal(big.Reverse());
        (await BytesOn(_host, emptyFromJoiner)).Should().BeEmpty();
        (await WouldUpload(_joiner)).Should().BeEquivalentTo([fromHost, exactFromHost, emptyFromHost, fromJoiner, emptyFromJoiner]);
        (await WouldUpload(_host)).Should().BeEquivalentTo([fromHost, exactFromHost, emptyFromHost, fromJoiner, emptyFromJoiner]);
        progress.Should().Equal(new(true, 0, 2), new(true, 1, 2), new(false, 0, 3), new(false, 1, 3), new(false, 2, 3));
        Partials(_hostFiles).Concat(Partials(_joinerFiles)).Should().BeEmpty();
        var sent = _wifi.BytesCarried;
        (await Sync()).Should().Be(0);
        (_wifi.BytesCarried - sent).Should().BeLessThan(PieceSize, "nothing is sent twice");
    }

    public static TheoryData<string, string> MediaRoutes => new()
    {
        { "GET", "" }, { "GET", "/{id}" }, { "GET", "/{id}/piece?offset=0" }, { "PUT", "/{id}?name=a.wav&length=0&sha256=0&offset=0" },
    };

    [Theory]
    [MemberData(nameof(MediaRoutes))]
    public async Task OnlyAnApprovedDevice_GetsAnything(string method, string route)
    {
        var recording = (await Record(_host, Small)).Id;
        var path = $"{LocalSyncProtocol.MediaPath}/{ProjectId}{route.Replace("{id}", recording.ToString())}";
        async Task<HttpStatusCode> Ask(string? token)
        {
            using var client = Client(token);
            using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));
            if (!response.IsSuccessStatusCode) (await response.Content.ReadAsByteArrayAsync()).Should().BeEmpty();
            return response.StatusCode;
        }

        (await Ask(null)).Should().Be(HttpStatusCode.Unauthorized);
        (await Ask("made-up")).Should().Be(HttpStatusCode.Unauthorized);
        (await Ask(_approved.Token)).Should().Be(HttpStatusCode.OK);
        await Joiner.Leave(_wifi.Address, _approved);
        (await Ask(_approved.Token)).Should().Be(HttpStatusCode.Unauthorized);
        await _host.GetService<LocalSyncHosting>().StopHosting();
        _hosting = await _host.GetService<LocalSyncHosting>()
            .StartHosting(_host.GetService<CurrentProjectService>().Project, new HostingNetwork.Existing(IPAddress.Loopback));
        (await Ask(_approved.Token)).Should().Be(HttpStatusCode.Unauthorized, "a new session starts with nobody approved");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADeviceRemovedInTheMiddleOfAFile_GetsAndGivesNothingMore(bool sending)
    {
        var id = (await Record(sending ? _joiner : _host, Recording(6))).Id;
        (await Joiner.Sync(_wifi.Address, _approved)).Synced.Should().BeTrue();
        _wifi.WhenCarried(2.5 * PieceSize, () => _hosting.Session.Leave(_approved.Token!));

        var copy = async () => await Joiner.CopyMedia(_wifi.Address, _approved, _ => { }, CancellationToken.None);

        await copy.Should().ThrowAsync<MediaCopyStoppedException>();
        (await BytesOn(sending ? _host : _joiner, id)).Should().BeNull();
        _wifi.BytesCarried.Should().BeLessThan(5 * PieceSize);
    }

    [Fact]
    public async Task AFileTheHostedProjectDoesNotUse_IsNeitherGivenNorTaken()
    {
        using var client = Client(_approved.Token);
        var recording = (await Record(_host, Small)).Id;
        var deleted = (await Record(_joiner, Small)).Id;
        (await Sync()).Should().Be(0);
        await _joiner.GetService<LcmMediaService>().DeleteResource(deleted);
        (await Joiner.Sync(_wifi.Address, _approved)).Synced.Should().BeTrue();
        var unknown = Guid.NewGuid();

        foreach (var id in new[] { unknown, deleted })
        {
            (await client.GetAsync($"{LocalSyncProtocol.MediaPath}/{ProjectId}/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await client.GetAsync($"{LocalSyncProtocol.MediaPath}/{ProjectId}/{id}/piece?offset=0")).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await client.PutAsync(PutUrl(id, Small), new ByteArrayContent(Small))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        }
        // the right file, asked for as part of another project
        var otherProject = Guid.NewGuid();
        (await client.GetAsync($"{LocalSyncProtocol.MediaPath}/{otherProject}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await client.GetAsync($"{LocalSyncProtocol.MediaPath}/{otherProject}/{recording}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await client.GetFromJsonAsync<Dictionary<Guid, long>>($"{LocalSyncProtocol.MediaPath}/{ProjectId}"))!.Keys.Should().Equal(recording);
        Partials(_hostFiles).Should().BeEmpty();
    }

    [Fact]
    public async Task PathsInIdsNamesAndHashes_LeadNowhere()
    {
        var recording = (await Record(_joiner, Small, "story.wav")).Id;
        (await Joiner.Sync(_wifi.Address, _approved)).Synced.Should().BeTrue();
        using var client = Client(_approved.Token);
        var before = Directory.GetFiles(_hostFiles.Path, "*", SearchOption.AllDirectories);

        foreach (var id in new[] { "..%2F..%2Fsena-3.sqlite", "%2e%2e%2f%2e%2e", "..", "C:%5Csecret" })
            (await client.GetAsync($"{LocalSyncProtocol.MediaPath}/{ProjectId}/{id}")).IsSuccessStatusCode.Should().BeFalse();
        foreach (var hash in new[] { "../../evil", "", "00", new string('0', 63) + "/" })
        {
            (await client.PutAsync(PutUrl(recording, Small, hash: Uri.EscapeDataString(hash)), new ByteArrayContent(Small)))
                .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
        Directory.GetFiles(_hostFiles.Path, "*", SearchOption.AllDirectories).Should().Equal(before);

        (await client.PutAsync(PutUrl(recording, Small, name: "../../../evil.wav"), new ByteArrayContent(Small))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await BytesOn(_host, recording)).Should().Equal(Small);
        Path.GetDirectoryName((await LocalPath(_host, recording))!).Should().Be(_host.GetService<LcmMediaService>().ProjectResourceCachePath);
    }

    private static async Task<string?> LocalPath(MiniLcmApiFixture device, Guid resourceId) =>
        (await device.GetService<ResourceService<LcmFileMetadata>>().GetLocalResource(resourceId))?.LocalPath;

    [Fact]
    public async Task AWrongPiece_NeverBecomesTheFile()
    {
        var recording = (await Record(_joiner, Small)).Id;
        (await Joiner.Sync(_wifi.Address, _approved)).Synced.Should().BeTrue();
        using var client = Client(_approved.Token);
        async Task<HttpStatusCode> Put(string url, byte[] body)
        {
            try
            {
                return (await client.PutAsync(url, new ByteArrayContent(body))).StatusCode;
            }
            catch (HttpRequestException)
            {
                return HttpStatusCode.BadRequest; // Watson closes the connection when a body isn't read
            }
        }

        var sameLength = Small.Reverse().ToArray();
        (await Put(PutUrl(recording, Small), sameLength)).Should().Be(HttpStatusCode.BadRequest, "it isn't what was described");
        (await Put(PutUrl(recording, Small[..10]), Small[..10])).Should().Be(HttpStatusCode.BadRequest, "it can't be this recording");
        (await Put(PutUrl(recording, Small), [.. Small, 1])).Should().Be(HttpStatusCode.BadRequest, "it is longer than described");
        (await Put(PutUrl(recording, Small), new byte[PieceSize + 1])).Should().Be(HttpStatusCode.BadRequest, "a piece has a limit");
        (await Put(PutUrl(recording, Small, offset: 5), Small[5..])).Should().Be(HttpStatusCode.OK, "it's told where to go on");
        (await BytesOn(_host, recording)).Should().BeNull();
        (await WouldUpload(_host)).Should().BeEmpty();

        (await Sync()).Should().Be(0);
        (await BytesOn(_host, recording)).Should().Equal(Small);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADamagedCopy_IsNotTaken_AndAGoodOneReplacesIt(bool damagedOnHost)
    {
        var (damaged, good) = damagedOnHost ? (_host, _joiner) : (_joiner, _host);
        var recording = (await Record(good, Small)).Id;
        (await Sync()).Should().Be(0);
        await File.WriteAllBytesAsync((await LocalPath(damaged, recording))!, Small[..10]);

        (await Sync()).Should().Be(0);

        (await BytesOn(good, recording)).Should().Equal(Small);
        (await BytesOn(damaged, recording)).Should().Equal(Small);
        (await WouldUpload(damaged)).Should().Equal(recording);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADamagedCopyWithNoGoodOneAround_StaysWhereItIs_AndIsNotSent(bool onHost)
    {
        var device = onHost ? _host : _joiner;
        var other = onHost ? _joiner : _host;
        var recording = await Record(device, Small);
        await File.WriteAllBytesAsync(recording.LocalPath!, Small[..10]);

        (await Sync()).Should().Be(1);
        var carried = _wifi.BytesCarried;
        (await Sync()).Should().Be(1);

        (await BytesOn(other, recording.Id)).Should().BeNull();
        (await BytesOn(device, recording.Id)).Should().Equal(Small[..10], "half a recording is better than none");
        (await WouldUpload(other)).Should().BeEmpty();
        _wifi.BytesCarried.Should().BeGreaterThan(carried);
    }

    [Fact]
    public async Task AFileThatIsGoneHere_IsTakenFromTheOtherDevice()
    {
        var recording = await Record(_host, Small);
        (await Sync()).Should().Be(0);
        File.Delete((await LocalPath(_joiner, recording.Id))!);

        (await Sync()).Should().Be(0);

        (await BytesOn(_joiner, recording.Id)).Should().Equal(Small);
    }

    [Fact]
    public async Task AFileThatNeitherDeviceHas_IsSkipped()
    {
        var recording = await Record(_host, Small);
        File.Delete(recording.LocalPath!);
        var other = await Record(_host, Small.Reverse().ToArray(), "other.wav");

        (await Sync()).Should().Be(0);

        (await BytesOn(_joiner, recording.Id)).Should().BeNull();
        (await BytesOn(_joiner, other.Id)).Should().NotBeNull();
    }

    [Fact]
    public async Task DifferentFilesUnderOneId_StayAsTheyAre()
    {
        var recording = await Record(_host, Small);
        (await Sync()).Should().Be(0);
        var otherContent = Small.Reverse().ToArray();
        await File.WriteAllBytesAsync((await LocalPath(_joiner, recording.Id))!, otherContent);

        (await Sync()).Should().Be(0);

        (await BytesOn(_host, recording.Id)).Should().Equal(Small);
        (await BytesOn(_joiner, recording.Id)).Should().Equal(otherContent);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenTheConnectionBreaks_TheFileGoesOnWhereItStopped(bool sending)
    {
        var content = Recording(8.3);
        var (from, to) = sending ? (_joiner, _host) : (_host, _joiner);
        var recording = (await Record(from, content)).Id;
        (await Joiner.Sync(_wifi.Address, _approved)).Synced.Should().BeTrue();
        // in the middle of a piece
        _wifi.WhenCarried(5.5 * PieceSize, () => _wifi.Cut());

        var copy = async () => await Joiner.CopyMedia(_wifi.Address, _approved, _ => { }, CancellationToken.None);

        await copy.Should().ThrowAsync<MediaCopyStoppedException>();
        (await BytesOn(to, recording)).Should().BeNull();
        (await WouldUpload(to)).Should().BeEmpty();
        Partials(sending ? _hostFiles : _joinerFiles).Should().ContainSingle();
        _wifi.Restore();
        var before = _wifi.BytesCarried;

        (await Sync()).Should().Be(0);

        (await BytesOn(to, recording)).Should().Equal(content);
        (_wifi.BytesCarried - before).Should().BeLessThan(5 * PieceSize, "it went on where it stopped");
        Partials(sending ? _hostFiles : _joinerFiles).Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFileCompletelyReceivedJustBeforeTheAppClosed_IsTaken(bool sending)
    {
        var content = Recording(3);
        var recording = (await Record(sending ? _joiner : _host, content)).Id;
        (await Joiner.Sync(_wifi.Address, _approved)).Synced.Should().BeTrue();
        var to = sending ? _host : _joiner;
        LeavePartial(to, recording, content, content);

        (await Sync()).Should().Be(0);

        (await BytesOn(to, recording)).Should().Equal(content);
        _wifi.BytesCarried.Should().BeLessThan(PieceSize);
        Partials(sending ? _hostFiles : _joinerFiles).Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhatArrivedButGotDamagedOnTheDisk_IsThrownAwayAndSentAgain(bool sending)
    {
        // after a power cut a file can have its length, but not its content
        var content = Recording(3);
        var recording = (await Record(sending ? _joiner : _host, content)).Id;
        (await Joiner.Sync(_wifi.Address, _approved)).Synced.Should().BeTrue();
        var to = sending ? _host : _joiner;
        LeavePartial(to, recording, content, new byte[2 * PieceSize]);

        (await Sync()).Should().Be(1);
        (await BytesOn(to, recording)).Should().BeNull();
        (await WouldUpload(to)).Should().BeEmpty();
        (await Sync()).Should().Be(0);

        (await BytesOn(to, recording)).Should().Equal(content);
    }

    [Fact]
    public async Task WhatNobodyWentOnWith_IsRemovedAfterAWeek()
    {
        LeavePartial(_host, Guid.NewGuid(), Small, Small[..5], age: TimeSpan.FromDays(8));
        LeavePartial(_joiner, Guid.NewGuid(), Small, Small[..5], age: TimeSpan.FromDays(8));
        LeavePartial(_joiner, Guid.NewGuid(), Small, Small[..5], age: TimeSpan.FromDays(6));

        await Sync();

        Partials(_hostFiles).Should().BeEmpty();
        Partials(_joinerFiles).Should().ContainSingle();
    }

    private static void LeavePartial(MiniLcmApiFixture device, Guid resourceId, byte[] whole, byte[] arrived, TimeSpan age = default)
    {
        var folder = device.GetService<LcmMediaService>().ProjectResourceCachePath;
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $".partial-wifi-{resourceId:N}-{whole.Length}-{Convert.ToHexStringLower(SHA256.HashData(whole))[..32]}");
        File.WriteAllBytes(path, arrived);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow - age);
    }

    [Fact]
    public async Task WhenTheDeviceIsAlmostFull_NothingMoreIsTaken_AndTextStillSyncs()
    {
        var recording = (await Record(_host, Small)).Id;
        await Record(_host, Small.Reverse().ToArray(), "other.wav");
        Joiner.SpaceToKeepFree = long.MaxValue / 2;

        (await Sync()).Should().Be(2);
        _fullDevice.Should().Be(FullDevice.ThisDevice);

        (await BytesOn(_joiner, recording)).Should().BeNull();
        Partials(_joinerFiles).Should().BeEmpty();
        (await Joiner.Sync(_wifi.Address, _approved)).Synced.Should().BeTrue();
    }

    [Fact]
    public async Task AFileThatWouldNotFit_IsNotEvenStarted()
    {
        const int megabyte = 1024 * 1024;
        var recording = (await Record(_host, new byte[40 * megabyte])).Id;
        // room for half of what it needs, which is twice its length: the last copy is made while the received file still exists
        Joiner.SpaceToKeepFree = new DriveInfo(_joinerFiles.Path).AvailableFreeSpace - 40 * megabyte;

        (await Sync()).Should().Be(1);

        (await BytesOn(_joiner, recording)).Should().BeNull();
        Partials(_joinerFiles).Should().BeEmpty();
    }

    [Fact]
    public async Task AHostThatIsAlmostFull_StillGivesItsFiles()
    {
        var fromHost = (await Record(_host, Small)).Id;
        await Record(_joiner, Small.Reverse().ToArray(), "a.wav");
        await Record(_joiner, Small[1..], "b.wav");
        _wifi.Answer = request => request.StartsWith("PUT") ? "HTTP/1.1 507 Insufficient Storage\r\nContent-Length: 0\r\nConnection: close\r\n\r\n" : null;

        (await Sync()).Should().Be(2);
        _fullDevice.Should().Be(FullDevice.OtherDevice);

        (await BytesOn(_joiner, fromHost)).Should().Equal(Small);
    }

    private static async Task RecordLocalPath(MiniLcmApiFixture device, Guid resourceId, string path)
    {
        await using var dbContext = await device.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        (await dbContext.Set<LocalResource>().Where(r => r.Id == resourceId)
            .ExecuteUpdateAsync(update => update.SetProperty(r => r.LocalPath, path))).Should().Be(1);
    }

    [Fact]
    public async Task ANewRecordingThatTookTheNameOfAMissingOne_IsNotOverwrittenByIt()
    {
        var missing = await Record(_host, Small);
        (await Sync()).Should().Be(0);
        File.Delete((await LocalPath(_joiner, missing.Id))!);
        var newContent = Encoding.UTF8.GetBytes("another recording with the same name");
        var newOne = await Record(_joiner, newContent);
        // a new file can't take the name any more, but it could in older versions
        await RecordLocalPath(_joiner, missing.Id, newOne.LocalPath!);
        (await LocalPath(_joiner, missing.Id)).Should().Be(newOne.LocalPath);

        (await Sync()).Should().Be(0);

        (await BytesOn(_joiner, missing.Id)).Should().Equal(Small);
        (await BytesOn(_joiner, newOne.Id)).Should().Equal(newContent);
        (await BytesOn(_host, missing.Id)).Should().Equal(Small);
        (await BytesOn(_host, newOne.Id)).Should().Equal(newContent);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFileThatArrives_NeverCountsAsAMissingOneWithTheSameName(bool missingOnHost)
    {
        var (device, other) = missingOnHost ? (_host, _joiner) : (_joiner, _host);
        var missing = await Record(device, Small, "IMG_0001.jpg");
        File.Delete(missing.LocalPath!);
        var newContent = Small.Reverse().ToArray();
        var newOne = await Record(other, newContent, "IMG_0001.jpg");

        (await Sync()).Should().Be(0);
        (await Sync()).Should().Be(0);

        (await BytesOn(device, newOne.Id)).Should().Equal(newContent);
        (await BytesOn(other, missing.Id)).Should().BeNull("nobody has it any more");
        File.Exists(await LocalPath(device, missing.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task AnOlderHost_JustSyncsText()
    {
        await Record(_host, Small);
        await Record(_joiner, Small.Reverse().ToArray(), "other.wav");
        _wifi.Answer = request => request.Contains(LocalSyncProtocol.MediaPath) ? "HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n" : null;
        await JoinSession();

        await Eventually(() => !Session.View.State.Equals(JoinSessionState.Waiting) && Session.View.LastSync is not null, "the first sync");
        await Task.Delay(300);

        (Session.View.Problem, Session.View.Media, Session.View.MediaFailed).Should().Be((null, null, 0));
        Session.View.State.Should().Be(JoinSessionState.Joined);
    }

    private async Task JoinSession()
    {
        Session.SyncInterval = TimeSpan.FromHours(1);
        _hosting.Session.AutoApprove = true;
        await Session.Join(_wifi.Address.Authority);
    }

    private static async Task Eventually(Func<bool> condition, string what)
    {
        for (var i = 0; i < 500; i++)
        {
            if (condition()) return;
            await Task.Delay(20);
        }
        throw new TimeoutException($"Timed out waiting for {what}");
    }

    [Fact]
    public async Task TextGoesOnWhileALargeFileIsOnItsWay()
    {
        var recording = (await Record(_host, Recording(4))).Id;
        using var hold = new ManualResetEventSlim();
        _wifi.WhenCarried(1.5 * PieceSize, hold.Wait);
        var lists = 0;
        _wifi.Answer = request =>
        {
            if (request.StartsWith($"GET {LocalSyncProtocol.MediaPath}/{ProjectId} ")) Interlocked.Increment(ref lists);
            return null;
        };
        try
        {
            await JoinSession();
            await Eventually(() => Session.View.Media is not null && _wifi.BytesCarried > PieceSize, "the file to be on its way");
            Session.View.Media.Should().Be(new MediaCopyProgress(Sending: false, 0, 1));
            var word = await _joiner.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "banana" } });

            var view = await Session.SyncNow().WaitAsync(TimeSpan.FromSeconds(10));

            view.Problem.Should().BeNull();
            (await _host.Api.GetEntry(word.Id)).Should().NotBeNull();
            (await BytesOn(_joiner, recording)).Should().BeNull();
            await Task.Delay(300);
            lists.Should().Be(2, "files are copied once at a time: one list to send, one to receive");
        }
        finally
        {
            hold.Set();
        }
        await Eventually(() => Session.View.Media is null, "the file to arrive");
        (await BytesOn(_joiner, recording)).Should().NotBeNull();
    }

    [Fact]
    public async Task LeavingInTheMiddleOfAFile_StopsAtOnce()
    {
        await Record(_host, Recording(4));
        using var hold = new ManualResetEventSlim();
        _wifi.WhenCarried(1.5 * PieceSize, hold.Wait);
        try
        {
            await JoinSession();
            await Eventually(() => Session.View.Media is not null && _wifi.BytesCarried > PieceSize, "the file to be on its way");

            await Session.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(8));

            Session.View.Media.Should().BeNull();
            Session.View.State.Should().Be(JoinSessionState.Ended);
        }
        finally
        {
            hold.Set();
        }
    }

    [Fact]
    public async Task ClosingTheProjectWhileAFileIsStored_WaitsForIt()
    {
        var recording = (await Record(_host, Small)).Id;
        await using var database = new SqliteConnection(_joiner.DbContext.Database.GetConnectionString());
        await database.OpenAsync();
        SqliteTransaction? busy = null;
        _wifi.Answer = request =>
        {
            // the text is synced by now, so only recording the file has to wait
            if (request.Contains("/piece?")) busy ??= database.BeginTransaction();
            return null;
        };
        await JoinSession();
        var stored = Path.Combine(_joiner.GetService<LcmMediaService>().ProjectResourceCachePath, "story.wav");
        await Eventually(() => File.Exists(stored), "the file to be stored");

        var closing = Session.DisposeAsync().AsTask();

        // it tells the host that it leaves first, for at most 3 seconds
        (await Task.WhenAny(closing, Task.Delay(TimeSpan.FromSeconds(4)))).Should().NotBe(closing, "the services that the copy uses are disposed next");
        await busy!.DisposeAsync();
        await closing.WaitAsync(TimeSpan.FromSeconds(8));
        (await BytesOn(_joiner, recording)).Should().Equal(Small);
    }

    [Fact]
    public async Task AHostOnTheInternet_GetsNoFiles()
    {
        await Record(_joiner, Small);

        // TEST-NET-3, never in use: trying it would time out
        (await Joiner.CopyMedia(new Uri("http://203.0.113.7:5139"), _approved, _ => { }, CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(3))).Should().Be(new MediaCopyResult(0));
    }

    [Fact]
    public async Task APictureAlreadyOnLexbox_IsTakenAsItIs_AndNotUploadedAgain()
    {
        var picture = Guid.NewGuid();
        var path = Path.Combine(_hostFiles.Path, "picture.jpg");
        await File.WriteAllBytesAsync(path, Small);
        // on Lexbox; the joiner is offline
        await _host.GetService<LcmMediaService>().AddExistingRemoteResource(picture, path, new LcmFileMetadata("picture.jpg", "image/jpeg", SizeInBytes: 5));

        (await Sync()).Should().Be(0);

        (await BytesOn(_joiner, picture)).Should().Equal(Small);
        (await WouldUpload(_joiner)).Should().BeEmpty();
    }
}

/// <summary>Carries connections to a host, like Wi-Fi, and can cut them.</summary>
public sealed class CuttingProxy : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly int _hostPort;
    private readonly Lock _lock = new();
    private readonly List<TcpClient> _open = [];
    private long _carried;
    private long _threshold = long.MaxValue;
    private Action? _atThreshold;
    private volatile bool _cut;

    public CuttingProxy(int hostPort)
    {
        _hostPort = hostPort;
        _listener.Start();
        _ = Task.Run(Accept);
    }

    public Uri Address => new($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}");
    public long BytesCarried => Interlocked.Read(ref _carried);

    /// <summary>Answers a request itself, given its start, or lets it through (null).</summary>
    public Func<string, string?>? Answer { get; set; }

    /// <summary>Runs once, before the byte after <paramref name="bytes"/> more bytes is carried.</summary>
    public void WhenCarried(double bytes, Action action)
    {
        lock (_lock)
        {
            _threshold = _carried + (long)bytes;
            _atThreshold = action;
        }
    }

    public void Cut()
    {
        _cut = true;
        lock (_lock)
        {
            foreach (var client in _open) client.Close();
            _open.Clear();
        }
    }

    public void Restore() => _cut = false;

    private async Task Accept()
    {
        while (true)
        {
            TcpClient joiner;
            try
            {
                joiner = await _listener.AcceptTcpClientAsync();
            }
            catch (Exception)
            {
                return;
            }
            if (_cut) joiner.Close();
            else _ = Task.Run(async () => await Carry(joiner));
        }
    }

    private async Task Carry(TcpClient joiner)
    {
        using var host = new TcpClient();
        try
        {
            await host.ConnectAsync(IPAddress.Loopback, _hostPort);
            lock (_lock) _open.AddRange([joiner, host]);
            await Task.WhenAny(Copy(joiner, host, requests: true), Copy(host, joiner, requests: false));
        }
        catch (Exception e) when (e is SocketException or IOException or ObjectDisposedException)
        {
        }
        finally
        {
            joiner.Dispose();
        }
    }

    private async Task Copy(TcpClient from, TcpClient to, bool requests)
    {
        var buffer = new byte[16 * 1024];
        while (true)
        {
            var read = await from.GetStream().ReadAsync(buffer);
            if (read == 0) return;
            if (requests && Answer?.Invoke(Encoding.ASCII.GetString(buffer, 0, read)) is { } answer)
            {
                await from.GetStream().WriteAsync(Encoding.ASCII.GetBytes(answer));
                return;
            }
            Action? action = null;
            lock (_lock)
            {
                if (_carried + read > _threshold)
                {
                    action = _atThreshold;
                    _threshold = long.MaxValue;
                }
            }
            action?.Invoke();
            await to.GetStream().WriteAsync(buffer.AsMemory(0, read));
            Interlocked.Add(ref _carried, read);
        }
    }

    public void Dispose()
    {
        _listener.Stop();
        Cut();
    }
}
