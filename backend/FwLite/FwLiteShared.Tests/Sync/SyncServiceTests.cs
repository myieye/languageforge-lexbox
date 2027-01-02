using FwLiteShared.LocalSync;
using System.Data;
using System.Net;
using System.Text;
using System.Text.Json;
using FwLiteShared.Auth;
using FwLiteShared.Events;
using FwLiteShared.Projects;
using FwLiteShared.Services;
using FwLiteShared.Sync;
using FwLiteShared.Tests.AppUpdate;
using LcmCrdt;
using LcmCrdt.RemoteSync;
using LcmCrdt.Changes.Comments;
using LexCore.Entities;
using LexCore.Sync;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Identity.Client;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using Moq;
using Refit;
using SIL.Harmony;
using SIL.Harmony.Config;
using SIL.Harmony.Core;

namespace FwLiteShared.Tests.Sync;

/// <summary>What the app says about sent work after each kind of sync, with two devices and a fake server.</summary>
public class SyncServiceTests : IAsyncLifetime
{
    private static readonly LexboxServer Server = new(new Uri("https://example.test/"), "Test");
    private static readonly Guid ProjectId = Guid.Parse("0c2f7f43-5e0b-4c55-9a1f-2f4a0f1a7f11");

    private readonly string _projectPath = Directory.CreateTempSubdirectory("fwlite-sync-service-").FullName;
    private readonly FakeLexbox _lexbox = new();
    private readonly SignedInClientFactory _login;
    private readonly SettableClock _clock = new();
    private readonly ServiceProvider _services;
    private Device _device = null!;
    private Device _otherDevice = null!;

    public SyncServiceTests()
    {
        _services = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationRoot([]))
            .AddFwLiteShared(Mock.Of<IHostEnvironment>(e => e.EnvironmentName == Environments.Production))
            .Configure<AuthConfig>(config => config.LexboxServers = [Server])
            .Configure<LcmCrdtConfig>(config => config.ProjectPath = _projectPath)
            .AddSingleton<IHttpMessageHandlerFactory>(_lexbox)
            .AddSingleton<OAuthClientFactory, SignedInClientFactory>()
            .AddSingleton(Mock.Of<ILexboxSignalRConnectionFactory>())
            .AddSingleton<IPreferencesService, InMemoryPreferencesService>()
            .AddSingleton<TimeProvider>(_clock)
            .BuildServiceProvider();
        _lexbox.JsonOptions = _services.GetRequiredService<IOptions<HarmonyConfig>>().Value.MakeLcmCrdtSyncJsonOptions();
        _login = (SignedInClientFactory)_services.GetRequiredService<OAuthClientFactory>();
    }

    public async Task InitializeAsync()
    {
        _device = await CreateDevice("device", Server);
        _otherDevice = await CreateDevice("other-device", Server);
    }

    public async Task DisposeAsync()
    {
        await _device.Scope.DisposeAsync();
        await _otherDevice.Scope.DisposeAsync();
        // pooled connections keep the projects' files open
        foreach (var file in Directory.EnumerateFiles(_projectPath, "*.sqlite", SearchOption.AllDirectories))
        {
            await using var connection = new SqliteConnection($"Data Source={file}");
            SqliteConnection.ClearPool(connection);
        }
        await _services.DisposeAsync();
        Directory.Delete(_projectPath, recursive: true);
    }

    [Fact]
    public async Task SentWork_CountsAsSent_BeforeSuccessIsAnnounced()
    {
        await _device.Edit();
        (await _device.Sync.CountUnsentChanges()).Should().Be(1);
        var unsentWhenAnnounced = new List<int?>();
        using var _ = _device.OnSyncStatus(_ => unsentWhenAnnounced.Add(_device.Sync.CountUnsentChanges().GetAwaiter().GetResult()));

        (await _device.Sync.ExecuteSync()).IsSynced.Should().BeTrue();

        unsentWhenAnnounced.Should().Equal([0], "the screen counts again when it hears about the sync");
    }

    // Lexbox answers 401 when the role isn't enough
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task ARefusedUpload_RefreshesTheRole_AndKeepsTheUnsentEdit(HttpStatusCode refusal)
    {
        _lexbox.Role = ProjectRole.Editor;
        await _device.Edit();
        await _device.Sync.ExecuteSync();
        _device.Role.Should().Be(UserProjectRole.Editor);
        await _device.Edit();
        _lexbox.Role = ProjectRole.Observer;
        _lexbox.UploadResponse = refusal;
        _lexbox.Requests.Clear();

        // the background sync, which otherwise uses a cached project list
        await _device.Sync.Invoking(s => s.ExecuteSync()).Should().ThrowAsync<Exception>();

        _device.Role.Should().Be(UserProjectRole.Observer);
        _device.LastStatus.Should().Be(SyncStatus.UnknownError);
        _lexbox.Requests.Should().NotContain("get", "the download worked, so there is access").And.ContainSingle(r => r == "add");
        await _device.Invoking(d => d.Edit()).Should().ThrowAsync<ReadOnlyException>("more edits couldn't be sent either");
        (await _device.Sync.CountUnsentChanges()).Should().Be(1);

        _lexbox.Role = ProjectRole.Editor;
        _lexbox.UploadResponse = HttpStatusCode.OK;
        await _device.Sync.ExecuteSync(refreshServerProjects: true);
        _device.Role.Should().Be(UserProjectRole.Editor);
        (await _device.Sync.CountUnsentChanges()).Should().Be(0, "the edit is sent once the user may edit again");
    }

    // Somebody who was removed from the project may not download either
    [Fact]
    public async Task ARefusedDownload_RefreshesTheRole()
    {
        _lexbox.Role = ProjectRole.Editor;
        await _device.Edit();
        await _device.Sync.ExecuteSync();
        await _device.Edit();
        _lexbox.Role = ProjectRole.Observer;
        _lexbox.DownloadResponse = HttpStatusCode.Unauthorized;

        await _device.Sync.Invoking(s => s.ExecuteSync()).Should().ThrowAsync<CrdtSyncException>();

        _device.Role.Should().Be(UserProjectRole.Observer, "asking for the role is also what renews a login that still has the old one");
        (await _device.Sync.CountUnsentChanges()).Should().Be(1);
    }

    // Somebody who was removed, or whose project was deleted: Lexbox gives the same answers for both
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task WithoutAccess_TheAppSaysSo_AndKeepsEverything(HttpStatusCode refusal)
    {
        await _device.Edit();
        _lexbox.LoseAccess(refusal);
        var statuses = new List<SyncStatus>();
        using var _ = _device.OnSyncStatus(statuses.Add);

        (await _device.Sync.ExecuteSync()).IsSynced.Should().BeFalse();
        await _device.Edit();
        (await _device.Sync.ExecuteSync()).IsSynced.Should().BeFalse();

        statuses.Should().Equal([SyncStatus.NoAccess, SyncStatus.NoAccess], "nothing else may flash up in between");
        (await _device.Sync.CountUnsentChanges()).Should().Be(2);
        (await _device.CountCommits()).Should().Be(2);
        _device.Role.Should().Be(UserProjectRole.Editor, "the project stays editable");
    }

    // Not every user who has access is listed, e.g. because of a role in the project's organization
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AddedAgain_TheNextSyncSendsEverything_EvenWithAnOldLogin(bool listed)
    {
        await _otherDevice.Edit();
        await _otherDevice.Sync.ExecuteSync();
        await _device.Edit();
        _lexbox.LoseAccess();
        await _device.Sync.ExecuteSync();
        _device.LastStatus.Should().Be(SyncStatus.NoAccess);

        if (listed) _lexbox.Role = ProjectRole.Editor;
        _lexbox.DownloadResponse = _lexbox.StateResponse = _lexbox.UploadResponse = HttpStatusCode.OK;
        _lexbox.RefusedTokens.Add(_login.CurrentToken);
        (await _device.Sync.ExecuteSync()).IsSynced.Should().BeTrue("the refused sync is repeated with a new login");

        _device.LastStatus.Should().Be(SyncStatus.Success);
        (await _device.Sync.CountUnsentChanges()).Should().Be(0);
        (await _device.CountCommits()).Should().Be(2);
        _lexbox.Commits.Should().HaveCount(2);
    }

    [Fact]
    public async Task AddedAgainWithAnotherRole_TheRoleIsRightAtOnce()
    {
        _lexbox.Role = ProjectRole.Editor;
        await _device.Sync.ExecuteSync();
        _device.Role.Should().Be(UserProjectRole.Editor);

        // removed and added again as an observer, while the app still has the old project list
        _lexbox.Role = ProjectRole.Observer;
        _lexbox.RefusedTokens.Add(_login.CurrentToken);
        (await _device.Sync.ExecuteSync()).IsSynced.Should().BeTrue();

        _device.Role.Should().Be(UserProjectRole.Observer);
    }

    public enum Unclear { ServerError, Offline, ListFails, ListIsAWebPage, StillListed, LoginNotRenewed }

    [Theory]
    [InlineData(Unclear.ServerError)]
    [InlineData(Unclear.Offline)]
    [InlineData(Unclear.ListFails)]
    [InlineData(Unclear.ListIsAWebPage)]
    [InlineData(Unclear.StillListed)]
    [InlineData(Unclear.LoginNotRenewed)]
    public async Task ARefusedDownload_IsOnlyAFailedSync_WhenLostAccessIsntCertain(Unclear unclear)
    {
        await _device.Edit();
        _lexbox.LoseAccess();
        switch (unclear)
        {
            case Unclear.ServerError: _lexbox.StateResponse = HttpStatusCode.InternalServerError; break;
            case Unclear.Offline: _lexbox.LoseConnectionOn = "get"; break;
            case Unclear.ListFails: _lexbox.ListResponse = HttpStatusCode.Unauthorized; break;
            case Unclear.ListIsAWebPage: _lexbox.WebPageOn = "listProjectsV2"; break;
            case Unclear.StillListed: _lexbox.Role = ProjectRole.Editor; break;
            case Unclear.LoginNotRenewed: _login.RenewalFailure = new MsalServiceException("service_error", "502"); break;
        }

        await _device.Sync.Invoking(s => s.ExecuteSync()).Should().ThrowAsync<CrdtSyncException>();

        _device.LastStatus.Should().Be(SyncStatus.UnknownError);
        _lexbox.Requests.Should().ContainSingle(r => r == "changes", "only a renewed login is worth another try");
        (await _device.Sync.CountUnsentChanges()).Should().Be(1);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task AServerError_IsNeverLostAccess(HttpStatusCode error)
    {
        await _device.Edit();
        _lexbox.LoseAccess();
        _lexbox.DownloadResponse = error;

        await _device.Sync.Invoking(s => s.ExecuteSync()).Should().ThrowAsync<CrdtSyncException>();

        _device.LastStatus.Should().Be(SyncStatus.UnknownError);
        _lexbox.Requests.Should().NotContain("get", "there is nothing to check");
    }

    [Fact]
    public async Task ALoginThatCantBeRenewed_IsNotLoggedIn()
    {
        await _device.Edit();
        _lexbox.LoseAccess();
        _login.RenewalFailure = new MsalUiRequiredException("invalid_grant", "expired");

        (await _device.Sync.ExecuteSync()).IsSynced.Should().BeFalse();

        _device.LastStatus.Should().Be(SyncStatus.NotLoggedIn);
        (await _device.Sync.CountUnsentChanges()).Should().Be(1);
    }

    [Fact]
    public async Task ASyncOfAnotherUser_TellsTheOpenProjectWhoItIs()
    {
        var project = _device.Scope.ServiceProvider.GetRequiredService<CurrentProjectService>();
        await project.UpdateLastUser("First", "first");
        var announced = new List<string?>();
        using var _ = _device.OnUserChange(announced.Add);

        await _device.Sync.ExecuteSync();
        await _device.Sync.ExecuteSync();

        project.ProjectData.LastUserId.Should().NotBeNull().And.NotBe("first");
        announced.Where(id => id != "first").Distinct().Should().Equal(project.ProjectData.LastUserId);
    }

    // The check says the user has access, yet the download keeps being refused
    [Fact]
    public async Task ARefusedSync_IsRepeatedOnlyOnce()
    {
        _lexbox.Role = ProjectRole.Editor;
        _lexbox.DownloadResponse = HttpStatusCode.Unauthorized;

        await _device.Sync.Invoking(s => s.ExecuteSync()).Should().ThrowAsync<CrdtSyncException>();

        _lexbox.Requests.Count(r => r == "changes").Should().Be(2);
        _device.LastStatus.Should().Be(SyncStatus.UnknownError);
    }

    [Fact]
    public async Task ARefusedDownloadOfANewProject_LeavesNoEmptyProject()
    {
        _lexbox.LoseAccess();
        var projects = _services.GetRequiredService<CombinedProjectsService>();

        await projects.Invoking(p => p.DownloadProject(new ProjectModel("new", "new", Crdt: true, Fwdata: false, Lexbox: true, Role: ProjectRole.Editor, Server: Server, Id: Guid.NewGuid())))
            .Should().ThrowAsync<InvalidOperationException>();

        _services.GetRequiredService<CrdtProjectsService>().GetProject("new").Should().BeNull();
    }

    [Fact]
    public async Task ARefusedFirstUpload_OfARemovedUser_LeavesTheProjectLocal()
    {
        var local = await CreateDevice("local-only", server: null);
        await using var _ = local.Scope;
        await local.Edit();
        _lexbox.LoseAccess();

        await local.Sync.Invoking(s => s.UploadProject(ProjectId, Server)).Should().ThrowAsync<CrdtSyncException>();

        local.LastStatus.Should().Be(SyncStatus.UnknownError);
        (await local.Sync.CountUnsentChanges()).Should().BeNull("there is still no server");
    }

    [Fact]
    public async Task ARefusedUpload_KeepsTheRole_WhenTheProjectListCantBeLoaded()
    {
        await _device.Edit();
        _lexbox.UploadResponse = HttpStatusCode.Unauthorized;
        _lexbox.LoseConnectionOn = "listProjectsV2";

        await _device.Sync.Invoking(s => s.ExecuteSync()).Should().ThrowAsync<ApiException>("the refusal is still what is reported");

        _device.Role.Should().Be(UserProjectRole.Editor);
    }

    [Fact]
    public async Task ARefusedFirstUpload_LeavesALocalProjectEditable()
    {
        var local = await CreateDevice("local-only", server: null);
        await using var _ = local.Scope;
        await local.Edit();
        _lexbox.Role = ProjectRole.Observer;
        _lexbox.UploadResponse = HttpStatusCode.Unauthorized;
        var announcedRoles = new List<UserProjectRole>();
        using var __ = local.OnRoleChange(announcedRoles.Add);

        await local.Sync.Invoking(s => s.UploadProject(ProjectId, Server)).Should().ThrowAsync<ApiException>();

        local.Role.Should().Be(UserProjectRole.Editor, "the project still has no server, so nothing could change the role back");
        announcedRoles.LastOrDefault(UserProjectRole.Editor).Should().Be(UserProjectRole.Editor, "an open project follows the events");
        await local.Edit();
        (await local.Sync.CountUnsentChanges()).Should().BeNull("there is still no server");
    }

    [Fact]
    public async Task ARefusal_KeepsTheRole_WhenTheUserIsNoLongerAMember()
    {
        await _device.Edit();
        _lexbox.Role = null;
        _lexbox.UploadResponse = HttpStatusCode.Unauthorized;

        await _device.Sync.Invoking(s => s.ExecuteSync()).Should().ThrowAsync<ApiException>();

        _device.Role.Should().Be(UserProjectRole.Editor);
        (await _device.Sync.CountUnsentChanges()).Should().Be(1);
    }

    [Fact]
    public async Task ARefusedUpload_IsReportedAsFailed_AndStaysUnsent()
    {
        await _device.Edit();
        await _device.Sync.ExecuteSync();
        await _device.Edit();
        _lexbox.UploadResponse = HttpStatusCode.Forbidden;

        await _device.Sync.Invoking(s => s.ExecuteSync()).Should().ThrowAsync<Exception>();

        _device.LastStatus.Should().Be(SyncStatus.UnknownError, "the last sync's success no longer holds");
        (await _device.Sync.CountUnsentChanges()).Should().Be(1);
    }

    [Fact]
    public async Task AChangeThatCantBeRead_IsReportedAsFailed()
    {
        await _device.Edit();
        await _device.Sync.ExecuteSync();
        _device.LastStatus.Should().Be(SyncStatus.Success);
        await _otherDevice.Edit();
        await _otherDevice.Sync.ExecuteSync();
        _lexbox.DamageDownload = json => json.Replace("\"name\":{", "\"name\":7,\"was\":{");

        await _device.Sync.Invoking(s => s.ExecuteSync()).Should().ThrowAsync<CrdtSyncException>()
            .WithMessage("*can't read one of the project's changes*");

        _device.LastStatus.Should().Be(SyncStatus.UnknownError, "the last sync's success no longer holds");
    }

    [Fact]
    public async Task AFailureAfterTheWorkWasSent_IsntReportedAsAFailedSync()
    {
        // Comments that come with a project's first commit don't become unread
        await _device.Edit();
        await _device.Sync.ExecuteSync();
        await _otherDevice.Data.AddChange(Guid.NewGuid(), new CreateUserCommentChange(new UserComment { Id = Guid.NewGuid(), CommentThreadId = Guid.NewGuid(), Text = "test" }));
        await _otherDevice.Sync.ExecuteSync();
        await _device.Edit();
        await using (var dbContext = await _device.Scope.ServiceProvider.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync())
        {
            await dbContext.Database.ExecuteSqlAsync($"DROP TABLE UnreadComments");
        }

        await _device.Sync.Invoking(s => s.ExecuteSync()).Should().ThrowAsync<Exception>("marking comments as unread needs that table");

        _device.LastStatus.Should().Be(SyncStatus.Success);
        (await _device.Sync.CountUnsentChanges()).Should().Be(0);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, null)]
    [InlineData(HttpStatusCode.OK, "add")]
    public async Task WhenOnlyTheUploadFails_ReceivedCommentsAreUnreadAndAnnounced(HttpStatusCode response, string? lost)
    {
        // Comments that come with a project's first commit don't become unread
        await _device.Edit();
        await _device.Sync.ExecuteSync();
        await _otherDevice.Data.AddChange(Guid.NewGuid(), new CreateUserCommentChange(new UserComment { Id = Guid.NewGuid(), CommentThreadId = Guid.NewGuid(), Text = "test" }));
        await _otherDevice.Sync.ExecuteSync();
        await _device.Edit();
        _lexbox.UploadResponse = response;
        _lexbox.LoseConnectionOn = lost;
        var announced = 0;
        using var _ = _services.GetRequiredService<GlobalEventBus>().OnGlobalEvent.Subscribe(e => { if (e is ProjectEvent { Event: CommentsChangedEvent }) announced++; });

        await _device.Sync.SafeExecuteSync();

        await using var dbContext = await _device.Scope.ServiceProvider.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        (await dbContext.UnreadComments.CountAsync()).Should().Be(1);
        announced.Should().Be(1);
        _device.LastStatus.Should().Be(lost is null ? SyncStatus.UnknownError : SyncStatus.Offline);
    }

    [Fact]
    public async Task WhenOnlyTheUploadFails_AnotherDevicesEditsDontCountAsUnsent()
    {
        await _otherDevice.Edit();
        await _otherDevice.Edit();
        await _otherDevice.Sync.ExecuteSync();
        await _device.Edit();
        _lexbox.UploadResponse = HttpStatusCode.InternalServerError;

        await _device.Sync.Invoking(s => s.ExecuteSync()).Should().ThrowAsync<Exception>();

        (await _device.CountCommits()).Should().Be(3, "the download worked");
        (await _device.Sync.CountUnsentChanges()).Should().Be(1, "only this device's own edit never reached the server");

        _lexbox.UploadResponse = HttpStatusCode.OK;
        await _device.Sync.ExecuteSync();
        (await _device.Sync.CountUnsentChanges()).Should().Be(0);
        _device.LastStatus.Should().Be(SyncStatus.Success);
        _lexbox.Commits.Should().HaveCount(3);
    }

    [Theory]
    [InlineData("checkConnection")]
    [InlineData("changes")]
    [InlineData("add")]
    public async Task ALostConnection_IsOffline_AndKeepsTheWorkUnsent(string request)
    {
        await _device.Edit();
        _lexbox.LoseConnectionOn = request;

        (await _device.Sync.ExecuteSync()).IsSynced.Should().BeFalse();

        _device.LastStatus.Should().Be(SyncStatus.Offline);
        (await _device.Sync.CountUnsentChanges()).Should().Be(1);
        (await _device.Sync.GetLastSyncDate()).Should().BeNull();
    }

    [Fact]
    public async Task LoggedOut_StillCountsUnsentWork()
    {
        await _device.Edit();
        _login.LoggedIn = false;

        (await _device.Sync.ExecuteSync()).IsSynced.Should().BeFalse();

        _device.LastStatus.Should().Be(SyncStatus.NotLoggedIn);
        (await _device.Sync.CountUnsentChanges()).Should().Be(1);
        _lexbox.Requests.Should().BeEmpty("the count must not need the server");
    }

    [Fact]
    public async Task AnEditMadeDuringTheSync_StaysUnsent()
    {
        await _device.Edit();
        _lexbox.BeforeUploadResponse = () => _device.Edit();

        await _device.Sync.ExecuteSync();

        (await _device.Sync.CountUnsentChanges()).Should().Be(1);
    }

    [Fact]
    public async Task ACommitTheServerGotFromAnotherDevice_CountsAsSent()
    {
        await _otherDevice.Edit();
        await _device.Data.SyncWith(_otherDevice.Data);
        await _otherDevice.Sync.ExecuteSync();
        (await _device.Sync.CountUnsentChanges()).Should().Be(1);

        await _device.Sync.ExecuteSync();

        (await _device.Sync.CountUnsentChanges()).Should().Be(0);
        _lexbox.Commits.Should().ContainSingle();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnUploadWhoseReplyWasLost_CountsAsSentAfterTheNextSync(bool olderServer)
    {
        _lexbox.OnlyReportsHeads = olderServer;
        await _device.Edit();
        _lexbox.BeforeUploadResponse = () => throw new HttpRequestException("The reply was lost");
        await _device.Sync.ExecuteSync();
        (await _device.Sync.CountUnsentChanges()).Should().Be(1);
        _lexbox.BeforeUploadResponse = null;
        await _device.Edit();

        await _device.Sync.ExecuteSync();

        (await _device.Sync.CountUnsentChanges()).Should().Be(0);
        _lexbox.Commits.Should().HaveCount(2).And.OnlyHaveUniqueItems(c => c.Id);
    }

    [Fact]
    public async Task WhenTheServerCantConfirmWhatItHas_TheSyncSucceeds_AndTheRestStaysUnsent()
    {
        await _device.Edit();
        _lexbox.BeforeUploadResponse = () => throw new HttpRequestException("The reply was lost");
        await _device.Sync.ExecuteSync();
        _lexbox.BeforeUploadResponse = null;
        _lexbox.LoseConnectionOn = "get";

        (await _device.Sync.ExecuteSync()).IsSynced.Should().BeTrue();

        _device.LastStatus.Should().Be(SyncStatus.Success);
        (await _device.Sync.CountUnsentChanges()).Should().Be(1);
    }

    [Fact]
    public async Task AnEditMadeAfterTheClockRanAhead_IsSentAtOnce()
    {
        var start = DateTimeOffset.UtcNow;
        _clock.UtcNow = start.AddHours(1);
        await _device.Edit();
        await _device.Sync.ExecuteSync();
        // Harmony dates it after the previous one, so the server doesn't seem to have it already
        _clock.UtcNow = start;
        await _device.Edit();
        _clock.UtcNow = start.AddHours(2);
        await _device.Edit();

        await _device.Sync.ExecuteSync();
        _lexbox.Commits.Should().HaveCount(3);
        (await _device.Sync.CountUnsentChanges()).Should().Be(0);
    }

    [Fact]
    public async Task AFileThatFailedToUpload_CountsAsUnsent()
    {
        _lexbox.MediaResponse = HttpStatusCode.InternalServerError;
        await _device.AddFile();

        (await _device.Sync.ExecuteSync()).IsSynced.Should().BeTrue();
        (await _device.Sync.CountUnsentChanges()).Should().Be(1, "the server has the commit that names the file, but not the file");

        _lexbox.MediaResponse = HttpStatusCode.OK;
        await _device.Sync.ExecuteSync();
        (await _device.Sync.CountUnsentChanges()).Should().Be(0);
    }

    [Fact]
    public async Task AFileAnotherDeviceHasYetToUpload_DoesntCountAsUnsent()
    {
        _lexbox.MediaResponse = HttpStatusCode.InternalServerError;
        await _otherDevice.AddFile();
        await _otherDevice.Sync.ExecuteSync();

        await _device.Sync.ExecuteSync();

        (await _device.Sync.CountUnsentChanges()).Should().Be(0);
    }

    [Fact]
    public async Task ACopyThatNeverSynced_DoesntShowTheLastSyncOfADeletedOne()
    {
        _services.GetRequiredService<IPreferencesService>()
            .Set(SyncService.LastSyncKey(ProjectId), DateTimeOffset.UtcNow.ToString("O"));
        await _device.Edit();

        (await _device.Sync.GetLastSyncDate()).Should().BeNull();
    }

    [Fact]
    public async Task ASyncWithNothingToExchange_MovesTheLastSyncDate()
    {
        await _device.Edit();
        await _device.Sync.ExecuteSync();
        var firstSync = await _device.Sync.GetLastSyncDate();
        firstSync.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));
        await Task.Delay(TimeSpan.FromMilliseconds(20));

        await _device.Sync.ExecuteSync();
        var secondSync = await _device.Sync.GetLastSyncDate();
        secondSync.Should().BeAfter(firstSync!.Value);

        _lexbox.UploadResponse = HttpStatusCode.Forbidden;
        await _device.Edit();
        await _device.Sync.SafeExecuteSync();
        (await _device.Sync.GetLastSyncDate()).Should().Be(secondSync, "a failed sync isn't a sync");
    }

    [Fact]
    public async Task AProjectSyncedByAnOlderVersion_KeepsItsLastSyncDate()
    {
        await _device.Edit();
        await _device.Sync.ExecuteSync();
        _services.GetRequiredService<IPreferencesService>().Remove(SyncService.LastSyncKey(ProjectId));

        (await _device.Sync.GetLastSyncDate()).Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task WithoutAServer_ThereIsNoUnsentCount()
    {
        var local = await CreateDevice("local-only", server: null);
        await using var _ = local.Scope;
        await local.Edit();

        (await local.Sync.CountUnsentChanges()).Should().BeNull("there is nowhere to send it");
    }

    // A merge that came while the app was too old to know merges only shows after the upgrade
    [Fact]
    public async Task AFailedUpgrade_DoesNotSync_AndNothingTypedMeanwhileIsLost()
    {
        foreach (var type in new[] { WritingSystemType.Vernacular, WritingSystemType.Analysis })
            await _otherDevice.Api.CreateWritingSystem(new() { Id = Guid.NewGuid(), Type = type, WsId = "en", Name = "English", Abbreviation = "en", Font = "Arial" });
        var (merged, into) = (await _otherDevice.Api.CreateEntry(Word("merged")), await _otherDevice.Api.CreateEntry(Word("into")));
        await _otherDevice.Sync.ExecuteSync();
        await _device.Sync.ExecuteSync();
        var beforeMerge = await CopyProject(_device);
        await _otherDevice.Api.MergeEntries(merged, into, into.Copy());
        await _otherDevice.Sync.ExecuteSync();
        await _device.Sync.ExecuteSync();
        await ReceiveAsOldApp(beforeMerge, receivedBy: _device);

        await Execute(beforeMerge, "CREATE TRIGGER DiskFull BEFORE UPDATE ON LocalState WHEN NEW.Key = 'harmony:modelVersions' BEGIN SELECT RAISE(ABORT, 'disk full'); END;");
        var failed = await StartApp(beforeMerge);
        var stillThere = (await failed.Api.GetEntry(merged.Id))!;
        stillThere.DeletedAt.Should().BeNull("it opens on what the older app stored");
        var edited = stillThere.Copy();
        edited.Note["en"] = new RichString("typed after the update", "en");
        await failed.Api.UpdateEntry(stillThere, edited);
        var onServer = _lexbox.Commits.Count;

        await failed.Sync.Invoking(s => s.ExecuteSync()).Should().ThrowAsync<ProjectUpgradeFailedException>();

        failed.LastStatus.Should().Be(SyncStatus.UnknownError);
        _lexbox.Commits.Count.Should().Be(onServer);
        (await failed.Sync.CountUnsentChanges()).Should().Be(1);
        var wifi = failed.Scope.ServiceProvider.GetRequiredService<LocalSyncHost>();
        await wifi.Invoking(h => h.GetSyncState(ProjectId)).Should().ThrowAsync<ProjectUpgradeFailedException>();
        await wifi.Invoking(h => h.GetChanges(ProjectId, new SyncState(new Dictionary<Guid, long>()))).Should().ThrowAsync<ProjectUpgradeFailedException>();
        await wifi.Invoking(h => h.AddRange(ProjectId, [])).Should().ThrowAsync<ProjectUpgradeFailedException>();

        // It fails at the next start too, and what was typed is still there
        var stillFull = await CopyProject(failed);
        await failed.Scope.DisposeAsync();
        failed = await StartApp(stillFull);
        await failed.Sync.Invoking(s => s.ExecuteSync()).Should().ThrowAsync<ProjectUpgradeFailedException>();
        (await failed.Api.GetEntry(merged.Id))!.Note["en"].GetPlainText().Should().Be("typed after the update");
        (await failed.Sync.CountUnsentChanges()).Should().Be(1);

        var afterRestart = await CopyProject(failed);
        await failed.Scope.DisposeAsync();
        await Execute(afterRestart, "DROP TRIGGER DiskFull;");
        var upgraded = await StartApp(afterRestart);
        (await upgraded.Api.GetEntry(merged.Id)).Should().BeNull();

        (await upgraded.Sync.ExecuteSync()).IsSynced.Should().BeTrue();

        (await upgraded.Api.GetEntry(into.Id))!.Note["en"].GetPlainText().Should().Be("typed after the update");
        await _otherDevice.Sync.ExecuteSync();
        (await _otherDevice.Api.GetEntry(into.Id))!.Note["en"].GetPlainText().Should().Be("typed after the update");
        await upgraded.Scope.DisposeAsync();
    }

    private static Entry Word(string form) => new() { Id = Guid.NewGuid(), LexemeForm = { ["en"] = form } };

    private async Task<string> CopyProject(Device device)
    {
        var path = Path.Combine(_projectPath, $"{Guid.NewGuid():N}.sqlite");
        await Execute(device.DbPath, $"VACUUM INTO '{path}'");
        return path;
    }

    /// <summary>An app that doesn't know a change stores it, and nothing of what it does</summary>
    private static Task ReceiveAsOldApp(string path, Device receivedBy) => Execute(path, $"""
        ATTACH '{receivedBy.DbPath}' AS other;
        INSERT INTO Commits SELECT * FROM other.Commits WHERE Id NOT IN (SELECT Id FROM Commits);
        INSERT INTO ChangeEntities SELECT * FROM other.ChangeEntities c WHERE NOT EXISTS (SELECT 1 FROM ChangeEntities o WHERE o.CommitId = c.CommitId);
        UPDATE LocalState SET Value = json_set(Value, '$.Version', 3, '$.Versions', json((SELECT json_group_array(json(v.value)) FROM json_each(Value, '$.Versions') v WHERE v.key <= 3)))
            WHERE Key = 'harmony:modelVersions';
        """);

    private static async Task Execute(string dbPath, string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={dbPath};Pooling=False");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>A project is only upgraded once in a process, so a restart needs a copy of it</summary>
    private async Task<Device> StartApp(string dbPath)
    {
        var project = new CrdtProject(Path.GetFileNameWithoutExtension(dbPath), dbPath);
        var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<CurrentProjectService>().SetupProjectContext(project);
        return new Device(scope, project);
    }

    private async Task<Device> CreateDevice(string code, LexboxServer? server)
    {
        var project = await _services.GetRequiredService<CrdtProjectsService>()
            .CreateProject(new(code, code, server is null ? Guid.NewGuid() : ProjectId, server?.Authority));
        var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<CurrentProjectService>().SetupProjectContext(project);
        return new Device(scope, project);
    }

    private class Device
    {
        private readonly CrdtProject _project;

        public Device(AsyncServiceScope scope, CrdtProject project)
        {
            Scope = scope;
            _project = project;
            OnSyncStatus(status => LastStatus = status);
        }

        public AsyncServiceScope Scope { get; }
        public string DbPath => _project.DbPath;
        public IMiniLcmApi Api => Scope.ServiceProvider.GetRequiredService<IMiniLcmApi>();
        public SyncStatus? LastStatus { get; private set; }
        public SyncService Sync => Scope.ServiceProvider.GetRequiredService<SyncService>();

        public UserProjectRole Role => Scope.ServiceProvider.GetRequiredService<CurrentProjectService>().ProjectData.Role;

        public DataModel Data => Scope.ServiceProvider.GetRequiredService<DataModel>();

        public async Task AddFile()
        {
            using var content = new MemoryStream([1, 2, 3]);
            var response = await Scope.ServiceProvider.GetRequiredService<IMiniLcmApi>()
                .SaveFile(content, new LcmFileMetadata("recording.wav", "audio/wav"));
            response.Result.Should().Be(UploadFileResult.SavedLocally);
        }

        public Task Edit() => Scope.ServiceProvider.GetRequiredService<IMiniLcmApi>()
            .CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = "test" } });

        public async Task<int> CountCommits() =>
            (await Data.GetSyncState()).ClientStates.Sum(c => c.CommitCount);

        public IDisposable OnSyncStatus(Action<SyncStatus> onStatus) => OnEvent<SyncEvent>(e => onStatus(e.Status));

        public IDisposable OnUserChange(Action<string?> onUser) => OnEvent<ProjectRoleChangedEvent>(e => onUser(e.LastUserId));

        public IDisposable OnRoleChange(Action<UserProjectRole> onRole) => OnEvent<ProjectRoleChangedEvent>(e => onRole(e.Role));

        private IDisposable OnEvent<T>(Action<T> onEvent) where T : IFwEvent => Scope.ServiceProvider.GetRequiredService<GlobalEventBus>()
            .OnGlobalEvent.Subscribe(e =>
            {
                if (e is ProjectEvent { Event: T projectEvent } wrapper && wrapper.MatchesProject(_project)) onEvent(projectEvent);
            });
    }

    private class SettableClock : TimeProvider
    {
        public DateTimeOffset? UtcNow { get; set; }
        public override DateTimeOffset GetUtcNow() => UtcNow ?? base.GetUtcNow();
    }

    private class SignedInClientFactory(IServiceProvider provider, IOptions<AuthConfig> options, ILogger<OAuthClientFactory> logger,
        GlobalEventBus eventBus, IHttpMessageHandlerFactory handlerFactory) : OAuthClientFactory(provider, options, logger)
    {
        private static readonly IAccount Account =
            Mock.Of<IAccount>(a => a.Username == "Test User" && a.HomeAccountId == new AccountId("uid.tid", "uid", "tid"));
        private OAuthClient? _client;
        public bool LoggedIn { get; set; } = true;
        /// <summary>Thrown when the app asks for a new token although it still has one</summary>
        public Exception? RenewalFailure { get; set; }
        private int _tokenCount;
        public string CurrentToken => $"token{_tokenCount}";

        public override OAuthClient GetClient(LexboxServer server) => _client ??= new SignedInClient(this, Application(), eventBus, handlerFactory);

        public string NextToken(bool renewal)
        {
            if (renewal && RenewalFailure is not null) throw RenewalFailure;
            _tokenCount++;
            return CurrentToken;
        }

        private IPublicClientApplication Application()
        {
            var application = new Mock<IPublicClientApplication>();
            application.Setup(a => a.GetAccountsAsync()).ReturnsAsync(() => LoggedIn ? [Account] : []);
            application.Setup(a => a.RemoveAsync(It.IsAny<IAccount>())).Callback(() => LoggedIn = false).Returns(Task.CompletedTask);
            return application.Object;
        }
    }

    private class SignedInClient(SignedInClientFactory login, IPublicClientApplication application, GlobalEventBus eventBus, IHttpMessageHandlerFactory handlerFactory)
        : OAuthClient(application, Server, NullLogger<OAuthClient>.Instance, eventBus, handlerFactory)
    {
        internal override Task<AuthenticationResult> AcquireTokenSilentAsync(IAccount account, bool forceRefresh) =>
            Task.FromResult(new AuthenticationResult(login.NextToken(forceRefresh), false, null, DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(1),
                null, account, null, DefaultScopes, Guid.Empty));
    }

    private class FakeLexbox : HttpMessageHandler, IHttpMessageHandlerFactory
    {
        public List<Commit> Commits { get; } = [];
        public List<string> Requests { get; } = [];
        public HttpStatusCode UploadResponse { get; set; } = HttpStatusCode.OK;
        public HttpStatusCode DownloadResponse { get; set; } = HttpStatusCode.OK;
        /// <summary>The answer to a request for the project's sync state</summary>
        public HttpStatusCode StateResponse { get; set; } = HttpStatusCode.OK;
        public HttpStatusCode ListResponse { get; set; } = HttpStatusCode.OK;
        public HashSet<string> RefusedTokens { get; } = [];
        /// <summary>The request that something in between, e.g. a proxy, answers with a page of its own</summary>
        public string? WebPageOn { get; set; }
        /// <summary>The user's role in the project. Null if the project isn't listed.</summary>
        public ProjectRole? Role { get; set; }
        public HttpStatusCode MediaResponse { get; set; } = HttpStatusCode.OK;
        /// <summary>Like a server from before commits were counted</summary>
        public bool OnlyReportsHeads { get; set; }
        public string? LoseConnectionOn { get; set; }
        public Func<Task>? BeforeUploadResponse { get; set; }
        public Func<string, string>? DamageDownload { get; set; }
        public JsonSerializerOptions JsonOptions { get; set; } = null!;

        /// <summary>Like Lexbox after the user was removed from the project, or after it was deleted</summary>
        public void LoseAccess(HttpStatusCode refusal = HttpStatusCode.Unauthorized)
        {
            Role = null;
            DownloadResponse = StateResponse = UploadResponse = refusal;
        }

        public HttpMessageHandler CreateHandler(string name) => this;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var endpoint = request.RequestUri!.Segments[^1];
            Requests.Add(endpoint);
            if (endpoint == LoseConnectionOn) throw new HttpRequestException("The connection was lost");
            if (endpoint == WebPageOn) return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html></html>", Encoding.UTF8, "text/html"), RequestMessage = request };
            if (endpoint != "checkConnection" && RefusedTokens.Contains(request.Headers.Authorization?.Parameter ?? ""))
                return new HttpResponseMessage(HttpStatusCode.Unauthorized) { RequestMessage = request };
            switch (endpoint)
            {
                case "checkConnection":
                    return new HttpResponseMessage(HttpStatusCode.OK);
                case "changes":
                    if (DownloadResponse != HttpStatusCode.OK) return new HttpResponseMessage(DownloadResponse) { RequestMessage = request };
                    var known = (await Read<SyncState>(request)).ClientHeads;
                    var changes = Json(new ChangesResult<Commit>(
                        [.. Commits.Where(c => !known.TryGetValue(c.ClientId, out var head) || c.DateTime.ToUnixTimeMilliseconds() > head)],
                        await State()));
                    if (DamageDownload is not null)
                        changes.Content = new StringContent(DamageDownload(await changes.Content.ReadAsStringAsync(cancellationToken)), Encoding.UTF8, "application/json");
                    return changes;
                case "get":
                    if (StateResponse != HttpStatusCode.OK) return new HttpResponseMessage(StateResponse) { RequestMessage = request };
                    return Json(await State());
                case "add":
                    var commits = await Read<Commit[]>(request);
                    // the server skips commits it already has
                    if (UploadResponse == HttpStatusCode.OK) Commits.AddRange(commits.ExceptBy(Commits.Select(c => c.Id), c => c.Id));
                    if (BeforeUploadResponse is not null) await BeforeUploadResponse();
                    // Refit needs the request to report a refusal
                    return new HttpResponseMessage(UploadResponse) { RequestMessage = request };
                case "media":
                    return MediaResponse == HttpStatusCode.OK
                        ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($"{{\"guid\":\"{Guid.NewGuid()}\"}}", Encoding.UTF8, "application/json") }
                        : new HttpResponseMessage(MediaResponse);
                case "listProjectsV2":
                    if (ListResponse != HttpStatusCode.OK) return new HttpResponseMessage(ListResponse) { RequestMessage = request };
                    return Json(new ListProjectsResult(
                        Role is { } role ? [new FieldWorksLiteProject(ProjectId, "device", "device", true, true, role)] : [], false));
                default:
                    return new HttpResponseMessage(HttpStatusCode.NotFound);
            }
        }

        private async Task<SyncState> State()
        {
            var state = new SyncState(await SIL.Harmony.Core.QueryHelpers.BuildSyncState(
                Commits.Select(c => new SimpleCommit(c.ClientId, c.Id, c.DateTime)).ToAsyncEnumerable()));
            return OnlyReportsHeads ? new SyncState(state.ClientHeads) : state;
        }

        private async Task<T> Read<T>(HttpRequestMessage request) =>
            JsonSerializer.Deserialize<T>(await request.Content!.ReadAsStringAsync(), JsonOptions)!;

        private HttpResponseMessage Json<T>(T value) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(value, JsonOptions), Encoding.UTF8, "application/json")
        };
    }
}
