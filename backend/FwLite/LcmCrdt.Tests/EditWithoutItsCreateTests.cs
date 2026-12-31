using LcmCrdt.Changes;
using LcmCrdt.Tests.Utils;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SystemTextJsonPatch;

namespace LcmCrdt.Tests;

/// <summary>
/// An edit can arrive without the commit that created the word, e.g. when the author's clock was set back in between, or when
/// only one file of a shared folder is here yet.
/// </summary>
public class EditWithoutItsCreateTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = MiniLcmApiFixture.Create();
    private readonly DateTimeOffset _start = DateTimeOffset.UtcNow.AddHours(1);
    private readonly Guid _wordId = Guid.NewGuid();
    private readonly Guid _otherId = Guid.NewGuid();

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    private Task Sync(params Commit[] commits) => ((ISyncable)_fixture.DataModel).AddRangeFromSync(commits);

    private async Task<string?> Word(Guid id) => (await _fixture.Api.GetEntry(id))?.LexemeForm["en"];

    private Commit Create(Guid id, int minute, string word) =>
        SyncedCommit.Create(_start.AddMinutes(minute), new CreateEntryChange(new Entry { Id = id, LexemeForm = { ["en"] = word } }));

    private Commit Edit() => SyncedCommit.Create(_start.AddMinutes(1),
        new JsonPatchChange<Entry>(_wordId, new JsonPatchDocument<Entry>().Replace(e => e.LexemeForm["en"], "edited")));

    [Fact]
    public async Task OtherWordsArrive_AndTheEditIsAppliedOnceTheWordIsHere()
    {
        await Sync(Edit(), Create(_otherId, 2, "other"));

        (await Word(_otherId)).Should().Be("other");
        (await Word(_wordId)).Should().BeNull();

        await Sync(Create(_wordId, 0, "created"));

        (await Word(_wordId)).Should().Be("edited");
        (await Word(_otherId)).Should().Be("other");
        await _fixture.DataModel.RegenerateSnapshots();
        (await Word(_wordId)).Should().Be("edited", "a rebuild gives the same");
    }

    [Fact]
    public async Task AWordThatWasDeletedMeanwhileStaysDeleted()
    {
        await Sync(SyncedCommit.Create(_start.AddMinutes(1), new DeleteChange<Entry>(_wordId)));

        await Sync(Create(_wordId, 0, "created"));

        (await Word(_wordId)).Should().BeNull();
    }
}
