namespace LcmCrdt.Tests.MiniLcmTests;

public class QueryEntryTests : QueryEntryTestsBase
{
    private readonly MiniLcmApiFixture _fixture = new();

    protected override async Task<IMiniLcmApi> NewApi()
    {
        await _fixture.InitializeAsync();
        var api = _fixture.Api;
        return api;
    }

    }

        // Written to the table directly, where custom fields are never null
        var entries = ids.Select(id => new Entry { Id = id, LexemeForm = { ["en"] = faker.Name.FirstName() }, CustomFields = new() }).ToArray();
    [Fact]
    public async Task SearchEntries_DoesNotMatchAudioWritingSystemValues()
    {
        const string audioWs = "en-Zxxx-x-audio";
        new WritingSystemId(audioWs).IsAudio.Should().BeTrue("the whole test is vacuous unless this is an audio writing system");
        await Api.CreateWritingSystem(new WritingSystem
        {
            Id = Guid.NewGuid(),
            Type = WritingSystemType.Vernacular,
            WsId = audioWs,
            Name = "English Audio",
            Abbreviation = "en-a",
            Font = "Arial"
        });
        var id = Guid.NewGuid();
        await Api.CreateEntry(new Entry
        {
            Id = id,
            // the audio value is a media URI whose only text ("-", "lexbox", ...) is not real dictionary content
            LexemeForm = { ["en"] = "cool entry", [audioWs] = "sil-media://lexbox.org/2354c80a-ac85-46af-8873-66916a3417a0" },
        });

        // guard against a vacuous test: the entry is findable via its real (non-audio) content
        (await Api.SearchEntries("cool").ToArrayAsync()).Should().Contain(e => e.Id == id);

        // non-FTS path (< 3 chars): "-" only appears in the audio media URI
        (await Api.SearchEntries("-").ToArrayAsync()).Should().NotContain(e => e.Id == id);

        // FTS path (>= 3 chars): "lexbox" only appears in the audio media URI
        (await Api.SearchEntries("lexbox").ToArrayAsync()).Should().NotContain(e => e.Id == id);
    }

    private async Task SetCurrentUser(string userId, string? name = null)
    {
        var projectService = _fixture.GetService<CurrentProjectService>();
        await projectService.UpdateLastUser(name ?? userId, userId);
        await projectService.UpdateUserRole(UserProjectRole.Editor);
    }

    [Fact]
    public async Task CanFilterEntriesWithComments()
    {
        await SetCurrentUser("user1");
        await Api.CreateCommentThread(CommentTests.NewThread(subjectId:appleId), CommentTests.NewComment());

        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "CommentThreads!=null" }))
            .ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Apple);
    }

    [Fact]
    public async Task CanFilterEntriesWithUnreadComments()
    {
        await SetCurrentUser("user1");
        var firstComment = CommentTests.NewComment();
        var commentThread = await Api.CreateCommentThread(CommentTests.NewThread(subjectId:appleId), firstComment);
        _fixture.DbContext.UnreadComments.Add(new() { CommentThreadId = commentThread.Id, CommentId = firstComment.Id });
        await _fixture.DbContext.SaveChangesAsync();

        await Api.CreateCommentThread(CommentTests.NewThread(subjectId:peachId), CommentTests.NewComment());
        //comments are created read, this one should not show up

        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "UnreadComments!=null" }))
            .ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Apple);
    }

    [Fact]
    public async Task CanFilterEntriesWithOpenCommentThreads()
    {
        await SetCurrentUser("user1");
        await Api.CreateCommentThread(CommentTests.NewThread(subjectId: appleId), CommentTests.NewComment());
        var closedThread = await Api.CreateCommentThread(CommentTests.NewThread(subjectId: peachId), CommentTests.NewComment());
        await Api.SetCommentThreadStatus(closedThread.Id, ThreadStatus.Closed);

        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "OpenCommentThreads!=null" }))
            .ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Apple);
    }

    public override async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _fixture.DisposeAsync();
    }
}

public class NullAndEmptyQueryEntryTests : NullAndEmptyQueryEntryTestsBase
{
    private readonly MiniLcmApiFixture _fixture = new();

    protected override async Task<IMiniLcmApi> NewApi()
    {
        await _fixture.InitializeAsync();
        var api = _fixture.Api;
        return api;
    }

    public override async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _fixture.DisposeAsync();
    }
}
