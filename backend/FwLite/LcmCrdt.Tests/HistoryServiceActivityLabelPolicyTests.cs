using LcmCrdt.Changes;
using LcmCrdt.Changes.Comments;
using SystemTextJsonPatch;

namespace LcmCrdt.Tests;

/// <summary>
/// Pins down the label policy described on <see cref="ActivityChangeInfoResolver"/> with one test per behavior:
/// identifying labels track the newest known state (so they drift as the data changes), comment snippets quote
/// the written text (so they never drift), plus the sense-numbering quirk the policy causes.
/// </summary>
public class HistoryServiceActivityLabelPolicyTests : HistoryServiceActivityTestsBase
{
    [Fact]
    public async Task ProjectActivity_ChangeInfo_IdentifyingLabels_TrackCurrentState_EvenAfterDelete()
    {
        var entryId = await CreateEntry("run");
        var rename = new JsonPatchDocument<Entry>();
        rename.Replace(e => e.LexemeForm["en"], "jog");
        await DataModel.AddChange(ClientId, new JsonPatchChange<Entry>(entryId, rename), Meta());

        var renamed = await Service.ProjectActivity(0, 100, new ActivityQuery());
        // The change that created the entry as "run" now names it by its current headword.
        renamed.Should().Contain(a => a.Changes.Any(c => c.Entity.Change is CreateEntryChange) && a.Changes[0].Info.EntryHeadword() == "jog" && a.Changes[0].Info.EntryHomographNumber() == 0 && a.Changes[0].Info.Sense == null);

        await DataModel.AddChange(ClientId, new SIL.Harmony.Changes.DeleteChange<Entry>(entryId), Meta());

        var deleted = await Service.ProjectActivity(0, 100, new ActivityQuery());
        // Deletion has no effect: the label recovered from the last snapshot is the renamed one.
        deleted.Should().Contain(a => a.Changes.Any(c => c.Entity.Change is CreateEntryChange) && a.Changes[0].Info.EntryHeadword() == "jog" && a.Changes[0].Info.EntryHomographNumber() == 0 && a.Changes[0].Info.Sense == null);
    }

    [Fact]
    public async Task ProjectActivity_ChangeInfo_CommentSnippets_QuoteWrittenText_NeverDrift()
    {
        var entryId = await CreateEntry("run");
        var threadId = await AddCommentThread(entryId, SubjectType.Entry);
        var commentId = await AddComment(threadId, "original words");
        await DataModel.AddChange(ClientId, new EditUserCommentChange(commentId, "second words", DateTimeOffset.UtcNow), Meta());
        await DataModel.AddChange(ClientId, new EditUserCommentChange(commentId, "third words", DateTimeOffset.UtcNow), Meta());

        var activities = await Service.ProjectActivity(0, 100, new ActivityQuery());
        activities.Should().Contain(a => a.Changes.Any(c => c.Entity.Change is CreateUserCommentChange)
            && a.Changes[0].Info.TargetText() == "original words");
        activities.Should().Contain(a => a.Changes.Any(c => c.Entity.Change is EditUserCommentChange)
            && a.Changes[0].Info.TargetText() == "second words");
        activities.Should().Contain(a => a.Changes.Any(c => c.Entity.Change is EditUserCommentChange)
            && a.Changes[0].Info.TargetText() == "third words");
    }

    [Fact]
    public async Task ProjectActivity_ChangeInfo_NamesInTheFirstWritingSystem_AsTheRestOfTheApp()
    {
        await Fixture.Api.CreateWritingSystem(new() { Id = Guid.NewGuid(), WsId = "seh", Type = WritingSystemType.Vernacular, Name = "Sena", Abbreviation = "Seh", Font = "Arial" });
        await Fixture.Api.CreateWritingSystem(new() { Id = Guid.NewGuid(), WsId = "fr", Type = WritingSystemType.Analysis, Name = "French", Abbreviation = "Fr", Font = "Arial" });
        // A FieldWorks project can have the names of its lists in a vernacular writing system too
        static MultiString Both(string vernacular, string analysis) => new() { ["seh"] = vernacular, ["fr"] = analysis };

        await DataModel.AddChange(ClientId, new CreatePublicationChange(Guid.NewGuid(), Both("Bukhu", "Livre")), Meta());
        await DataModel.AddChange(ClientId, new CreateSemanticDomainChange(new SemanticDomain { Id = Guid.NewGuid(), Code = "5.2", Name = Both("Cakudya", "Nourriture") }), Meta());
        var entryId = Guid.NewGuid();
        await DataModel.AddChange(ClientId, new CreateEntryChange(new Entry { Id = entryId, LexemeForm = Both("nyumba", "maison") }), Meta());
        await DataModel.AddChange(ClientId, new CreateSenseChange(new Sense { Id = Guid.NewGuid(), Gloss = Both("nyumba", "maison") }, entryId), Meta());

        var infos = (await Service.ProjectActivity(0, 4)).Select(a => a.Changes[0].Info).ToArray();
        infos.Select(i => i.ObjectName ?? $"{i.EntryHeadword()}/{i.TargetText()}").Should().Equal("nyumba/maison", "nyumba/", "5.2 Nourriture", "Livre");

        // What a restore had to leave out
        var writingSystems = await Fixture.Api.GetWritingSystems();
        ActivityChangeInfoResolver.PlainName(new Publication { Id = Guid.NewGuid(), Name = Both("Bukhu", "Livre") }, writingSystems).Should().Be("Livre");
        ActivityChangeInfoResolver.PlainName(new Entry { LexemeForm = Both("nyumba", "maison") }, writingSystems).Should().Be("nyumba");
    }
}
