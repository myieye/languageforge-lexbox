using System.Data.Common;
using System.Text.Json;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Data;
using LcmCrdt.Merging;
using LcmCrdt.MiniLcmImp;
using LcmCrdt.Tests.Utils;
using LcmCrdt.Utils;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Media;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SystemTextJsonPatch;

namespace LcmCrdt.Tests.Merging;

/// <summary>
/// Ann merges a word into another one, and combines a meaning of each, while Ben works on the merged word without knowing that.
/// What he adds follows the merge by itself, and <see cref="LateEditsOfMerged"/> takes along what he writes in it.
/// </summary>
public class LateWorkOnMergedTests : IAsyncLifetime
{
    private const string Audio = "en-Zxxx-x-audio";
    private const string Late = "LATE";
    private readonly List<MiniLcmApiFixture> _devices = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var device in _devices) await device.DisposeAsync();
    }

    private async Task<MiniLcmApiFixture> AddDevice(MiniLcmApiFixture? server = null)
    {
        var device = MiniLcmApiFixture.Create(seedWs: server is null);
        _devices.Add(device);
        await device.InitializeAsync();
        if (server is not null) await Sync(device, server);
        return device;
    }

    /// <summary>What the app does in a sync.</summary>
    /// <returns>what it tells the user</returns>
    private static async Task<LateEdits[]> Sync(MiniLcmApiFixture device, MiniLcmApiFixture server, bool isOldApp = false)
    {
        var results = await device.DataModel.SyncWith(server.DataModel);
        var late = isOldApp ? new([], []) : await device.GetService<LateEditsOfMerged>().TakeAlong(results.MissingFromLocal, results.MissingFromRemote, withUndated: true);
        if (late.ChangedEntryIds.Length > 0) await device.DataModel.SyncWith(server.DataModel);
        await device.GetService<SyncRepository>().UpdateSyncDate(DateTimeOffset.UtcNow, results.MissingFromLocal.Concat(results.MissingFromRemote).Select(c => c.Id));
        return late.Edits;
    }

    private record Words(Guid Merged, Guid Combined, Guid CombinedExample, Guid Moved, Guid Into, Guid IntoSense, Guid Third, Guid Thread);

    private static readonly Guid Pos = Guid.NewGuid(), Domain = Guid.NewGuid(), Publication = Guid.NewGuid();
    private static readonly Guid EntryField = CustomFieldDefinition.MakeId(CustomFieldClass.Entry, CustomFieldType.RichMultiText, "e");
    private static readonly Guid SenseField = CustomFieldDefinition.MakeId(CustomFieldClass.Sense, CustomFieldType.RichMultiText, "s");

    private static RichString Text(string text) => new(text, "en");

    private static async Task<Words> CreateWords(MiniLcmApiFixture device, bool withTexts)
    {
        var api = device.Api;
        var merged = await api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "merged" }, CitationForm = withTexts ? new() { ["en"] = "old" } : new(), Note = Own("old"), LiteralMeaning = Own("old"),
            Senses = [new() { Id = Guid.NewGuid(), Gloss = { ["en"] = "old" }, Definition = Own("old"), ExampleSentences = [new() { Id = Guid.NewGuid(), Sentence = { ["en"] = Text("example") } }] },
                new() { Id = Guid.NewGuid(), Gloss = { ["en"] = "moved" } }],
        });
        var into = await api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "into" }, CitationForm = withTexts ? new() { ["en"] = "own" } : new(), Note = Own("own"), LiteralMeaning = Own("own"),
            Senses = [new() { Id = Guid.NewGuid(), Gloss = { ["en"] = "own" }, Definition = Own("own") }],
        });
        if (withTexts)
        {
            await api.SetCustomFieldTexts<Entry>(merged.Id, merged.Id, [new(EntryField, "en", Text("old"))]);
            await api.SetCustomFieldTexts<Entry>(into.Id, into.Id, [new(EntryField, "en", Text("own"))]);
        }
        var third = await api.CreateEntry(new Entry { LexemeForm = { ["en"] = Late + " third" } });
        var thread = await api.CreateCommentThread(new() { Id = Guid.NewGuid(), SubjectId = merged.Id, SubjectType = SubjectType.Entry }, new() { Id = Guid.NewGuid(), Text = "comment" });
        return new(merged.Id, merged.Senses[0].Id, merged.Senses[0].ExampleSentences[0].Id, merged.Senses[1].Id, into.Id, into.Senses[0].Id, third.Id, thread.Id);

        RichMultiString Own(string text) => withTexts ? new() { ["en"] = Text(text) } : new();
    }

    private static Task Edit(IMiniLcmApi api, Guid id, Action<UpdateObjectInput<Entry>> set)
    {
        var update = new UpdateObjectInput<Entry>();
        set(update);
        return api.UpdateEntry(id, update);
    }

    private static Task EditSense(IMiniLcmApi api, Guid entryId, Guid id, Action<UpdateObjectInput<Sense>> set)
    {
        var update = new UpdateObjectInput<Sense>();
        set(update);
        return api.UpdateSense(entryId, id, update);
    }

    private static readonly Dictionary<string, Func<IMiniLcmApi, Words, Task>> Work = new()
    {
        ["note"] = (api, w) => Edit(api, w.Merged, u => u.Set(e => e.Note["en"], Text(Late))),
        ["literal meaning"] = (api, w) => Edit(api, w.Merged, u => u.Set(e => e.LiteralMeaning["en"], Text(Late))),
        ["citation form"] = (api, w) => Edit(api, w.Merged, u => u.Set(e => e.CitationForm["en"], Late)),
        ["lexeme form"] = (api, w) => Edit(api, w.Merged, u => u.Set(e => e.LexemeForm["en"], Late)),
        ["recording of the word"] = (api, w) => Edit(api, w.Merged, u => u.Set(e => e.LexemeForm[Audio], new MediaUri(Guid.NewGuid(), Late).ToString())),
        ["custom field of the word"] = (api, w) => api.SetCustomFieldTexts<Entry>(w.Merged, w.Merged, [new(EntryField, "en", Text(Late))]),
        ["gloss, combined meaning"] = (api, w) => EditSense(api, w.Merged, w.Combined, u => u.Set(s => s.Gloss["en"], Late)),
        ["definition, combined meaning"] = (api, w) => EditSense(api, w.Merged, w.Combined, u => u.Set(s => s.Definition["en"], Text(Late))),
        ["part of speech, combined meaning"] = (api, w) => api.SetSensePartOfSpeech(w.Combined, Pos),
        ["custom field, combined meaning"] = (api, w) => api.SetCustomFieldTexts<Sense>(w.Merged, w.Combined, [new(SenseField, "en", Text(Late))]),
        ["gloss, other meaning"] = (api, w) => EditSense(api, w.Merged, w.Moved, u => u.Set(s => s.Gloss["en"], Late)),
        ["new meaning"] = (api, w) => api.CreateSense(w.Merged, new() { Id = Guid.NewGuid(), Gloss = { ["en"] = Late } }),
        ["new example, combined meaning"] = (api, w) => api.CreateExampleSentence(w.Merged, w.Combined, new() { Id = Guid.NewGuid(), Sentence = { ["en"] = Text(Late) } }),
        ["text of an example"] = (api, w) => api.UpdateExampleSentence(w.Merged, w.Combined, w.CombinedExample, new UpdateObjectInput<ExampleSentence>().Set(e => e.Sentence["en"], Text(Late))),
        ["picture, combined meaning"] = (api, w) => api.CreatePicture(w.Merged, w.Combined, new() { Id = Guid.NewGuid(), MediaUri = new(Guid.NewGuid(), Late), Caption = { ["en"] = Text(Late) } }),
        ["semantic domain, combined meaning"] = async (api, w) => await api.AddSemanticDomainToSense(w.Combined, (await api.GetSemanticDomain(Domain))!),
        ["publication"] = (api, w) => api.AddPublication(w.Merged, Publication),
        ["comment on the word"] = (api, w) => api.CreateCommentThread(new() { Id = Guid.NewGuid(), SubjectId = w.Merged, SubjectType = SubjectType.Entry }, new() { Id = Guid.NewGuid(), Text = Late }),
        ["comment on the combined meaning"] = (api, w) => api.CreateCommentThread(new() { Id = Guid.NewGuid(), SubjectId = w.Combined, SubjectType = SubjectType.Sense }, new() { Id = Guid.NewGuid(), Text = Late }),
        ["reply to a comment"] = (api, w) => api.AddUserComment(w.Thread, new() { Id = Guid.NewGuid(), Text = Late }),
        ["component link"] = (api, w) => api.CreateComplexFormComponent(new() { ComplexFormEntryId = w.Merged, ComponentEntryId = w.Third }),
        ["variant link"] = (api, w) => api.CreateVariant(new() { VariantEntryId = w.Third, MainEntryId = w.Merged }),
        ["reviewed mark"] = async (api, w) => await api.MarkReviewed([new(w.Merged, (await api.GetEntryWithReview(w.Merged))!.Review.Seen)]),
    };

    public enum Order
    {
        /// <summary>He typed before she merged, but she hadn't received it. She syncs first</summary>
        TypedFirst_MergeSyncsFirst,
        TypedFirst_WorkSyncsFirst,
        MergedFirst_MergeSyncsFirst,
        MergedFirst_WorkSyncsFirst,
    }

    private MiniLcmApiFixture _server = null!, _ann = null!, _ben = null!;

    private async Task CreateDevices()
    {
        _server = await AddDevice();
        await _server.Api.CreatePartOfSpeech(new() { Id = Pos, Name = { ["en"] = Late } });
        await _server.Api.CreateSemanticDomain(new() { Id = Domain, Code = Late, Name = { ["en"] = Late } });
        await _server.Api.CreatePublication(new() { Id = Publication, Name = { ["en"] = Late } });
        await _server.DataModel.AddChanges(Guid.NewGuid(), [
            new CreateCustomFieldDefinitionChange(EntryField, CustomFieldClass.Entry, CustomFieldType.RichMultiText, "e", "e", null, -1, null, null, true),
            new CreateCustomFieldDefinitionChange(SenseField, CustomFieldClass.Sense, CustomFieldType.RichMultiText, "s", "s", null, -1, null, null, true)]);
        (_ann, _ben) = (await AddDevice(_server), await AddDevice(_server));
        // Comments need an author
        foreach (var device in new[] { _ann, _ben }) await device.GetService<CurrentProjectService>().UpdateLastUser("Name", "id");
    }

    private async Task<Words> CreateSharedWords(bool withTexts = false)
    {
        var words = await CreateWords(_ann, withTexts);
        await Sync(_ann, _server);
        await Sync(_ben, _server);
        return words;
    }

    private async Task SyncAll()
    {
        foreach (var device in new[] { _ann, _ben, _ann }) await Sync(device, _server);
    }

    [Theory]
    [InlineData(Order.TypedFirst_MergeSyncsFirst)]
    [InlineData(Order.TypedFirst_WorkSyncsFirst)]
    [InlineData(Order.MergedFirst_MergeSyncsFirst)]
    [InlineData(Order.MergedFirst_WorkSyncsFirst)]
    public async Task EveryKindOfWork_IsInTheOtherWord_AndInItsOwnAfterAnUndo(Order order)
    {
        await CreateDevices();
        var annFirst = order is Order.TypedFirst_MergeSyncsFirst or Order.MergedFirst_MergeSyncsFirst;
        foreach (var (name, work) in Work)
        foreach (var withTexts in new[] { false, true })
        {
            // These don't meet another text
            if (withTexts && name.StartsWith("new")) continue;
            var words = await CreateSharedWords(withTexts);
            var typedFirst = order is Order.TypedFirst_MergeSyncsFirst or Order.TypedFirst_WorkSyncsFirst;
            if (typedFirst) await work(_ben.Api, words);
            await Merge(_ann.Api, words);
            if (!typedFirst) await work(_ben.Api, words);
            var (first, second) = annFirst ? (_ann, _ben) : (_ben, _ann);
            (await Sync(first, _server)).Should().BeEmpty("nobody knows of both yet");
            var told = await Sync(second, _server);
            await Sync(first, _server);
            var because = $"{name}, with texts there before: {withTexts}";
            // Another form isn't a second headword, and who checked the one word hasn't seen both
            (await Where(_ben.Api, words)).Should().Be(name is "lexeme form" or "reviewed mark" ? "hidden" : "other word", because);
            (await Where(_ann.Api, words)).Should().Be(await Where(_ben.Api, words), because);
            if (name == "lexeme form") told.Should().ContainSingle().Which.Should().BeEquivalentTo(new LateEdits(words.Merged, words.Into, withTexts ? "old" : Late, false, [new(LeftOutEditKind.LexemeForm, Late)]), because);
            else if (told.Length > 0) told.Should().ContainSingle(because).Which.Should().Match<LateEdits>(l => l.TakenAlong && l.LeftOut.Length == 0 && l.EntryId == words.Into && l.MergedEntryId == words.Merged, because);
            (await Sync(_ann, _server)).Should().BeEmpty(because);
            (await Sync(_ben, _server)).Should().BeEmpty(because);

            await _ann.Api.UndoMergeEntries(words.Merged);
            await SyncAll();
            (await Where(_ben.Api, words)).Should().Be("merged word", because);
        }
    }

    [Fact]
    public async Task TheMessageNamesWordsAndTypesInTheFirstWritingSystemOfTheProject()
    {
        await CreateDevices();
        foreach (var type in new[] { WritingSystemType.Vernacular, WritingSystemType.Analysis })
            await _server.Api.CreateWritingSystem(new() { Id = Guid.NewGuid(), Type = type, WsId = "ar", Name = "Arabic", Abbreviation = "ar", Font = "Arial" });
        var (noun, verb) = (Guid.NewGuid(), Guid.NewGuid());
        await _server.Api.CreatePartOfSpeech(new() { Id = noun, Name = { ["ar"] = "ar noun", ["en"] = "noun" } });
        await _server.Api.CreatePartOfSpeech(new() { Id = verb, Name = { ["ar"] = "ar verb", ["en"] = "verb" } });
        var words = await CreateSharedWords(false);
        await Edit(_ann.Api, words.Merged, u => u.Set(e => e.LexemeForm["ar"], "ar merged"));
        await _ann.Api.SetSensePartOfSpeech(words.IntoSense, noun);
        await SyncAll();

        await Merge(_ann.Api, words);
        await _ben.Api.SetSensePartOfSpeech(words.Combined, verb);
        await Sync(_ann, _server);
        var told = await Sync(_ben, _server);

        told.Should().ContainSingle().Which.Should().BeEquivalentTo(new LateEdits(words.Merged, words.Into, "merged", false, [new(LeftOutEditKind.PartOfSpeech, "verb")]));
    }

    [Theory]
    [InlineData("own", "old", "LATE", "own; old", "own; LATE")] // in place of what the merge took over
    [InlineData("own", "old", "LATE", "own", "own; LATE")]
    [InlineData("own", "", "LATE", "own", "own; LATE")]
    [InlineData("", "old", "LATE", "old", "LATE")]
    [InlineData("same", "same", "LATE", "same", "same; LATE")]
    [InlineData("own", "old", "own", "own", "own")]
    [InlineData("guest house", "", "house", "guest house", "guest house; house")]
    [InlineData("guest house", "old", "house", "guest house; old", "guest house; house")]
    [InlineData("own", "old ", "LATE", "own; old", "own; LATE")] // the page that joins texts leaves out the spaces around them
    [InlineData("own", "old", " a;  b ", "own; a; b", "own; a; b")]
    [InlineData("own", "", " ", "own", "own")]
    [InlineData("own", "old", "", "own; old", "own; old")] // as with edits of FieldWorks: nobody knows whether it was meant for both
    public async Task ATextGoesWhereTheMergePutTheOldOne(string own, string old, string edited, string chosen, string expected)
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await SetNote(_ann, words.Into, own);
        await SetNote(_ann, words.Merged, old);
        await SyncAll();
        await Merge(_ann.Api, words, chosen);
        await SetNote(_ben, words.Merged, edited);
        await SyncAll();
        (await Note(_ben, words.Into)).Should().Be(expected);
        await _ben.Api.UndoMergeEntries(words.Merged);
        await SyncAll();
        ((await Note(_ann, words.Into)), (await Note(_ann, words.Merged))).Should().Be((own, edited));
    }

    [Fact]
    public async Task WhatTheMergeLeftOut_DoesNotComeBack_WithAnotherEdit()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await SetNote(_ann, words.Merged, "left out");
        await SyncAll();
        await Merge(_ann.Api, words, "");
        await Edit(_ben.Api, words.Merged, u => u.Set(e => e.LiteralMeaning["en"], Text(Late)));
        await SyncAll();
        var into = (await _ann.Api.GetEntry(words.Into))!;
        (into.Note["en"].GetPlainText(), into.LiteralMeaning["en"].GetPlainText()).Should().Be(("", Late));
    }

    [Fact]
    public async Task WhatTheMergeLeftOut_DoesNotComeBack_WhenBothAreSentTogether()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await SetNote(_ann, words.Merged, "left out");
        await Merge(_ann.Api, words, "");
        (await Sync(_ann, _server)).Should().BeEmpty();
        (await Note(_ann, words.Into)).Should().Be("");
    }

    [Fact]
    public async Task WhatSomebodyTakesOutAgain_StaysOut()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await Merge(_ann.Api, words);
        await SetNote(_ben, words.Merged, Late);
        await Sync(_ann, _server);
        await Sync(_ben, _server);
        (await Note(_ben, words.Into)).Should().Be(Late);
        await SetNote(_ben, words.Into, "");
        await Sync(_ben, _server);
        // Gets the edit, what became of it, and the end of that at once
        await SyncAll();
        await SyncAll();
        (await Note(_ann, words.Into)).Should().Be("");
        (await Note(_ben, words.Into)).Should().Be("");
    }

    /// <summary>An app from before merging sees both words, and does nothing after a sync</summary>
    [Fact]
    public async Task AnOldAppsEdit_IsTakenAlongByWhoeverMerged()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await Merge(_ann.Api, words);
        await Sync(_ann, _server);
        await WriteWithOldApp(_ben, words.Merged, Late);
        await Sync(_ben, _server, isOldApp: true);
        (await Sync(_ann, _server)).Should().ContainSingle();
        await Sync(_ben, _server, isOldApp: true);
        (await Note(_ben, words.Into)).Should().Be(Late);
    }

    /// <summary>The undo takes back what was taken along, not what somebody typed</summary>
    [Theory]
    [InlineData("big cat", "big cat", "big dog")]
    [InlineData("cat", "cat; dog", "dog")]
    public async Task AnUndo_LeavesWhatSomebodyTypedAfterTheMerge(string own, string chosen, string typed)
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await SetNote(_ann, words.Into, own);
        await SetNote(_ann, words.Merged, "dog");
        await Merge(_ann.Api, words, chosen);
        await SetNote(_ann, words.Into, typed);
        await _ann.Api.UndoMergeEntries(words.Merged);
        (await Note(_ann, words.Into)).Should().Be(typed);
    }

    /// <summary>What is taken along is dated later than what somebody wrote in the same field while offline, and an older app can't put that back itself</summary>
    [Theory]
    [InlineData("", "own")]
    [InlineData("first", "first; own")]
    [InlineData("first", "changed")]
    public async Task WhatAnOldAppWroteInTheOtherWord_IsNotReplaced(string before, string written)
    {
        await CreateDevices();
        var cat = await AddDevice(_server);
        var words = await CreateSharedWords();
        await SetNote(_ann, words.Into, before);
        await SyncAll();
        await Sync(cat, _server, isOldApp: true);
        await WriteWithOldApp(cat, words.Into, written);
        await Merge(_ann.Api, words, before);
        await SetNote(_ben, words.Merged, Late);
        await SyncAll();
        (await Note(_ann, words.Into)).Should().Contain(Late);
        await Sync(cat, _server, isOldApp: true);
        await SyncAll();
        await Sync(cat, _server, isOldApp: true);
        foreach (var device in new[] { _ann, _ben, cat })
        {
            (await Note(device, words.Into)).Split("; ").Should().BeEquivalentTo(written.Split("; ").Append(Late));
        }
    }

    /// <summary>Two people write their first text in the merged word at once. Only the later one is left there, but the other one came with the merge</summary>
    [Fact]
    public async Task WhatTheAuthorNeverSaw_IsNotReplaced()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await SetNote(_ann, words.Merged, "seen by Ann");
        await Merge(_ann.Api, words, "seen by Ann");
        await SetNote(_ben, words.Merged, Late);
        await SyncAll();
        (await Note(_ann, words.Into)).Split("; ").Should().BeEquivalentTo("seen by Ann", Late);
    }

    [Fact]
    public async Task ItGoesToTheEndOfAChain()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await Merge(_ann.Api, words);
        var (into, third) = ((await _ann.Api.GetEntry(words.Into))!, (await _ann.Api.GetEntry(words.Third))!);
        await _ann.Api.MergeEntries(into, third, third.Copy());
        await SetNote(_ben, words.Merged, Late);
        await SyncAll();
        (await Note(_ann, words.Third)).Should().Be(Late);
    }

    /// <summary>
    /// Three people write in the same field: one in each word, while the third one merges them. Of two edits the later one wins, and here one of them
    /// is written by a device, so nobody chose that.
    /// </summary>
    [Theory]
    [InlineData("", "", true, "own")]
    [InlineData("", "", false, "own")]
    [InlineData("first", "old", true, "own")]
    [InlineData("first", "old", false, "own")]
    public async Task WhatIsWrittenInTheOtherWordMeanwhile_StaysToo(string before, string old, bool isWrittenFirst, string written)
    {
        await CreateDevices();
        var cat = await AddDevice(_server);
        var words = await CreateSharedWords();
        await SetNote(_ann, words.Into, before);
        await SetNote(_ann, words.Merged, old);
        await SyncAll();
        await Sync(cat, _server);
        if (isWrittenFirst) await SetNote(cat, words.Into, written);
        await Merge(_ann.Api, words, before == "" ? "" : $"{before}; {old}");
        await SetNote(_ben, words.Merged, Late);
        await SyncAll();
        if (!isWrittenFirst) await SetNote(cat, words.Into, written);
        await Sync(cat, _server);
        await SyncAll();
        await Sync(cat, _server);
        foreach (var device in new[] { _ann, _ben, cat }) (await Note(device, words.Into)).Split("; ").Should().BeEquivalentTo(written, Late);
    }

    /// <summary>Of two edits by people the later one wins, as everywhere</summary>
    [Fact]
    public async Task ATextThatWhoeverMergedHasChosen_StaysAsItIs()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await SetNote(_ann, words.Into, "first");
        await SetNote(_ann, words.Merged, "old");
        await SyncAll();
        await SetNote(_ben, words.Into, "own");
        await Merge(_ann.Api, words, "chosen");
        await SyncAll();
        (await Note(_ben, words.Into)).Should().Be("chosen");
    }

    /// <summary>Whoever takes a text out that they saw means it</summary>
    [Fact]
    public async Task WhoeverKnowsTheText_CanReplaceIt()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await SetNote(_ann, words.Merged, "old");
        await SyncAll();
        await Merge(_ann.Api, words, "own; old");
        await SyncAll();
        await Edit(_ann.Api, words.Into, u => u.Set(e => e.LiteralMeaning["en"], Text("something else")));
        await SetNote(_ben, words.Into, "own");
        await Edit(_ann.Api, words.Into, u => u.Set(e => e.LiteralMeaning["en"], Text("and again")));
        await SyncAll();
        (await Note(_ann, words.Into)).Should().Be("own");
    }

    public enum Gone { TheMergedWord, TheOtherWord }

    /// <summary>A delete wins over an edit</summary>
    [Theory]
    [InlineData(Gone.TheMergedWord)]
    [InlineData(Gone.TheOtherWord)]
    public async Task ADeleteOfTheWord_TakesItAlong(Gone gone)
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await SetNote(_ben, words.Merged, Late);
        await Merge(_ann.Api, words);
        if (gone == Gone.TheMergedWord) await _ben.Api.DeleteEntry(words.Merged);
        else await _ann.Api.DeleteEntry(words.Into);
        await SyncAll();
        (await Where(_ann.Api, words)).Should().Be("hidden");
        (await Where(_ben.Api, words)).Should().Be("hidden");
    }

    /// <param name="isTypedFirst">dated earlier than the merge, as if she could have seen it</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WithLexbox_ItIsTakenAlongAfterAnInterruptedSync(bool isTypedFirst)
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await _ben.GetService<CurrentProjectService>().SetProjectSyncOrigin(new Uri("https://localhost"), Guid.NewGuid());
        if (isTypedFirst) await SetNote(_ben, words.Merged, Late);
        await Merge(_ann.Api, words);
        await Sync(_ann, _server);
        if (!isTypedFirst) await SetNote(_ben, words.Merged, Late);
        // The app is closed after this
        await _ben.DataModel.SyncWith(_server.DataModel);
        await SyncAll();
        (await Note(_ann, words.Into)).Should().Be(Late);
    }

    /// <summary>Ann's device receives his edit, and then the connection breaks. No later sync brings it again</summary>
    [Fact]
    public async Task AnEditThatArrivedBeforeTheMergeCouldBeSent_IsTakenAlong()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await _ann.GetService<CurrentProjectService>().SetProjectSyncOrigin(new Uri("https://localhost"), Guid.NewGuid());
        await EditSense(_ben.Api, words.Merged, words.Combined, u => u.Set(s => s.Definition["en"], Text(Late)));
        await Merge(_ann.Api, words);
        await Sync(_ben, _server);
        var received = (await _server.DataModel.GetChanges(await _ann.DataModel.GetSyncState())).MissingFromClient;
        // As CrdtHttpSyncService marks what arrives
        foreach (var commit in received) commit.SetSyncDate(DateTimeOffset.UtcNow.AddSeconds(1));
        await ((ISyncable)_ann.DataModel).AddRangeFromSync(received);
        await SyncAll();
        (await Where(_ben.Api, words)).Should().Be("other word");
    }

    /// <summary>The upload sends what she received nearby, so that isn't only hers although she sent all of it</summary>
    [Fact]
    public async Task WithTheFirstUpload_ItIsTakenAlongAfterAnInterruptedSyncNearby()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await SetNote(_ben, words.Merged, Late);
        await _ben.DataModel.SyncWith(_server.DataModel);
        await Merge(_ann.Api, words);
        // The app is closed after this
        await _ann.DataModel.SyncWith(_server.DataModel);
        var lexbox = MiniLcmApiFixture.Create(seedWs: false);
        _devices.Add(lexbox);
        await lexbox.InitializeAsync();
        (await Sync(_ann, lexbox)).Should().ContainSingle();
        (await Note(_ann, words.Into)).Should().Be(Late);
    }

    /// <summary>His text has the date of his own sync with Lexbox when it comes to her</summary>
    [Fact]
    public async Task WhatWasOnLexboxAlready_IsTakenAlongAfterAnInterruptedSyncNearby()
    {
        await CreateDevices();
        var lexbox = await AddLexbox();
        var words = await CreateSharedWords();
        await SetNote(_ben, words.Merged, Late);
        await Sync(_ben, lexbox);
        await Merge(_ann.Api, words, note: "chosen");
        // The app is closed after this
        await _ann.DataModel.SyncWith(_ben.DataModel);
        await Sync(_ann, lexbox);
        (await Note(_ann, words.Into)).Should().Be("chosen; LATE");
    }

    /// <summary>The merge is dated later than what he wrote in the other word, and replaced it. She had not seen that</summary>
    [Fact]
    public async Task WhatHeWroteInTheOtherWord_IsKeptAfterAnInterruptedSync()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await SetNote(_ann, words.Merged, "of the merged");
        await SyncAll();
        await SetNote(_ben, words.Into, Late);
        await Merge(_ann.Api, words, note: "of the merged");
        await Sync(_ann, _server);
        // The app is closed after this
        await _ben.DataModel.SyncWith(_server.DataModel);
        await Sync(_ben, _server);
        (await Note(_ben, words.Into)).Should().Be("of the merged; LATE");
    }

    /// <summary>He got the merge nearby, and then took a part of its text out. Only the order of arrival says that he knew it</summary>
    [Fact]
    public async Task WhatHeTookOutAfterTheMergeCameNearby_DoesNotComeBackWithLexbox()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await SetNote(_ann, words.Merged, "of the merged");
        await SyncAll();
        await Merge(_ann.Api, words, note: "of the merged");
        await SyncNearby(_ben, _ann);
        await Sync(_ann, _server);
        await SetNote(_ben, words.Into, "his");
        await Sync(_ben, _server);
        (await Note(_ben, words.Into)).Should().Be("his");
    }

    /// <param name="isOnLexbox">whether he has uploaded it before she uploads the merge</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AfterASyncNearby_WhatSheLeftOutOfTheMerge_DoesNotComeBack(bool isOnLexbox)
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await SetNote(_ben, words.Merged, Late);
        await _ben.DataModel.SyncWith(_server.DataModel);
        await _ann.DataModel.SyncWith(_server.DataModel);
        await Merge(_ann.Api, words, note: "chosen");
        await _ann.DataModel.SyncWith(_server.DataModel);
        var lexbox = MiniLcmApiFixture.Create(seedWs: false);
        _devices.Add(lexbox);
        await lexbox.InitializeAsync();
        if (isOnLexbox) await Sync(_ben, lexbox);
        await Sync(_ann, lexbox);
        (await Note(_ann, words.Into)).Should().Be("chosen");
    }

    /// <summary>He had his own text in the third word. Her merge comes first, so his does nothing and that text isn't there</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhatHeMergedIntoAnotherWord_IsTakenAlongToWhereHerMergePutIt(bool sheSyncsFirst)
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await SetNote(_ben, words.Merged, Late);
        await Merge(_ann.Api, words, note: "chosen");
        var (source, target) = ((await _ben.Api.GetEntry(words.Merged))!, (await _ben.Api.GetEntry(words.Third))!);
        var result = target.Copy();
        result.Note = new() { ["en"] = Text(Late) };
        await _ben.Api.MergeEntries(source, target, result);
        foreach (var device in sheSyncsFirst ? new[] { _ann, _ben, _ann } : [_ben, _ann, _ben]) await Sync(device, _server);
        (await Note(_ann, words.Into)).Should().Be("chosen; LATE");
        (await Note(_ben, words.Into)).Should().Be("chosen; LATE");
    }

    /// <summary>Somebody's later edit can arrive before an earlier one, after an upload that failed halfway</summary>
    [Fact]
    public async Task ATextIsTakenAlong_WhenOnlyALaterOneOfTheSameAuthorHadArrivedBeforeTheMerge()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await SetNote(_ben, words.Merged, Late);
        await SetNote(_ben, words.Into, "seen");
        await using var db = await _ben.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var later = (await db.Set<Commit>().AsNoTracking().Include(c => c.ChangeEntities).ToArrayAsync()).MaxBy(c => c.CompareKey)!;
        await ((ISyncable)_ann.DataModel).AddRangeFromSync([later]);
        await Merge(_ann.Api, words);
        await ((ISyncable)_server.DataModel).AddRangeFromSync([.. await db.Set<Commit>().AsNoTracking().Include(c => c.ChangeEntities).ToArrayAsync()]);
        await Sync(_ann, _server);
        (await Note(_ann, words.Into)).Should().Be("seen; LATE");
    }

    /// <summary>He has sent both, and neither is his: he can't know what she saw</summary>
    [Fact]
    public async Task WhatSheLeftOutOfTheMerge_DoesNotComeBackWhenSomebodyElseUploads()
    {
        await CreateDevices();
        var cid = await AddDevice(_server);
        var words = await CreateSharedWords();
        await SetNote(_ben, words.Merged, Late);
        foreach (var device in new[] { _ben, _ann }) await device.DataModel.SyncWith(_server.DataModel);
        await Merge(_ann.Api, words, note: "chosen");
        foreach (var device in new[] { _ann, cid }) await device.DataModel.SyncWith(_server.DataModel);
        var lexbox = await AddLexbox();
        (await Sync(cid, lexbox)).Should().BeEmpty();
        (await Note(cid, words.Into)).Should().Be("chosen");
    }

    /// <summary>Then the merge comes back in one sync with what she had seen before it, and those are stored in no particular order</summary>
    [Theory]
    [InlineData("an edit after the merge", "the merge")]
    [InlineData("the merge", "an edit after the merge", "an edit before the merge")]
    public async Task WhatSheLeftOutOfTheMerge_DoesNotComeBackAfterABackupWasRestored(params string[] storedFirst)
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await SetNote(_ben, words.Merged, Late);
        foreach (var device in new[] { _ben, _ann }) await device.DataModel.SyncWith(_server.DataModel);
        await SetNote(_ann, words.Third, "before");
        await Merge(_ann.Api, words, note: "chosen");
        await SetNote(_ann, words.Third, "after");
        await _ann.DataModel.SyncWith(_server.DataModel);
        var restored = MiniLcmApiFixture.Create(seedWs: false);
        _devices.Add(restored);
        await restored.InitializeAsync();
        var annsId = _ann.GetService<CurrentProjectService>().ProjectData.ClientId;
        await using var db = await restored.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        await db.ProjectData.ExecuteUpdateAsync(u => u.SetProperty(p => p.ClientId, annsId));
        await restored.GetService<CurrentProjectService>().GetProjectData(forceRefresh: true);
        await restored.DataModel.SyncWith(_server.DataModel);

        var own = (await db.Set<Commit>().Include(c => c.ChangeEntities).Where(c => c.ClientId == annsId).ToArrayAsync()).OrderBy(c => c.CompareKey).ToArray();
        var merge = Array.FindIndex(own, c => c.ChangeEntities.Any(e => e.Change is MergeChange<Entry>));
        for (var i = 0; i < storedFirst.Length; i++)
        {
            var id = own[merge + storedFirst[i] switch { "an edit after the merge" => 1, "an edit before the merge" => -1, _ => 0 }].Id;
            await db.Database.ExecuteSqlAsync($"UPDATE Commits SET rowid = {i - 10} WHERE Id = {id}");
        }
        await Sync(restored, await AddLexbox());
        (await Note(restored, words.Into)).Should().Be("chosen");
    }

    /// <summary>Her merge is on Lexbox already, and then somebody nearby has what an older app wrote</summary>
    [Fact]
    public async Task AnEditFromAnOldApp_IsTakenAlongAfterAnInterruptedSyncNearby()
    {
        await CreateDevices();
        var lexbox = await AddLexbox();
        var words = await CreateSharedWords();
        await Sync(_ann, lexbox);
        await WriteWithOldApp(_ben, words.Merged, Late);
        await _ben.DataModel.SyncWith(_server.DataModel);
        await Merge(_ann.Api, words);
        await Sync(_ann, lexbox);
        // The app is closed after this
        await _ann.DataModel.SyncWith(_server.DataModel);
        await Sync(_ben, lexbox, isOldApp: true);
        await Sync(_ann, lexbox);
        (await Note(_ann, words.Into)).Should().Be(Late);
    }

    /// <summary>What the app does in a sync with a device nearby</summary>
    private static async Task<LateEdits[]> SyncNearby(MiniLcmApiFixture device, MiniLcmApiFixture host)
    {
        var results = await device.DataModel.SyncWith(host.DataModel);
        var late = await device.GetService<LateEditsOfMerged>().TakeAlong(results.MissingFromLocal, results.MissingFromRemote);
        if (late.ChangedEntryIds.Length > 0) await device.DataModel.SyncWith(host.DataModel);
        return late.Edits;
    }

    /// <summary>It gets its sync date after the merge, but was there before</summary>
    [Fact]
    public async Task WhatSheLeftOutOfTheMerge_DoesNotComeBackWhenSheSyncsNearbyAfterLexbox()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await SetNote(_ann, words.Merged, Late);
        await SyncNearby(_ann, _ben);
        await Merge(_ann.Api, words, note: "chosen");
        await Task.Delay(1100);
        await Sync(_ann, _server);
        var told = await SyncNearby(_ann, _ben);
        ((await Note(_ann, words.Into)), told.Length).Should().Be(("chosen", 0));
    }

    /// <summary>Then he sends nothing, and his text without a sync date looks as if his app had been closed after a sync</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhatSheLeftOutOfTheMerge_DoesNotComeBackWhenSheUploadsWhatHeGaveHer(bool heStarts)
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await SetNote(_ben, words.Merged, Late);
        await (heStarts ? SyncNearby(_ben, _ann) : SyncNearby(_ann, _ben));
        await Merge(_ann.Api, words, note: "chosen");
        await Sync(_ann, _server);
        var told = await Sync(_ben, _server);
        ((await Note(_ben, words.Into)), told.Length).Should().Be(("chosen", 0));
    }

    /// <param name="isKnown">whether she had seen what he wrote in the other word</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhatSheReplacedInTheOtherWord_DoesNotComeBackWhenSheUploadsWhatHeGaveHer(bool isKnown)
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await SetNote(_ann, words.Merged, "of the merged");
        await SyncAll();
        await SetNote(_ben, words.Into, Late);
        if (isKnown) await SyncNearby(_ben, _ann);
        await Merge(_ann.Api, words, note: "of the merged");
        await Sync(_ann, _server);
        await Sync(_ben, _server);
        // Otherwise nobody chose
        (await Note(_ben, words.Into)).Should().BeOneOf(isKnown ? ["of the merged"] : ["LATE; of the merged", "of the merged; LATE"]);
    }

    [Fact]
    public async Task WhatSheLeftOutOfTheMerge_DoesNotComeBackWhenTheClockWasAhead()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await SetNote(_ben, words.Merged, Late);
        await Sync(_ben, _server);
        var received = (await _ann.DataModel.SyncWith(_server.DataModel)).MissingFromLocal;
        await _ann.GetService<SyncRepository>().UpdateSyncDate(DateTimeOffset.UtcNow.AddDays(1), received.Select(c => c.Id));
        await Merge(_ann.Api, words, note: "chosen");
        await Sync(_ann, _server);
        (await Note(_ann, words.Into)).Should().Be("chosen");
    }

    private async Task<MiniLcmApiFixture> AddLexbox()
    {
        var lexbox = MiniLcmApiFixture.Create(seedWs: false);
        _devices.Add(lexbox);
        await lexbox.InitializeAsync();
        return lexbox;
    }

    /// <summary>
    /// A team with a project on Lexbox that syncs without it. Nothing gets a sync date there, so all of it still counts as not sent
    /// </summary>
    [Fact]
    public async Task WithoutLexboxForAWhile_OnlyOneWrites_AndOnlyOnce()
    {
        await CreateDevices();
        var cat = await AddDevice(_server);
        var words = await CreateSharedWords();
        await Sync(cat, _server);
        MiniLcmApiFixture[] devices = [_ann, _ben, cat];
        foreach (var device in devices) await device.GetService<CurrentProjectService>().SetProjectSyncOrigin(new Uri("https://localhost"), Guid.NewGuid());
        await Merge(_ann.Api, words);
        await SetNote(_ben, words.Merged, Late);
        await Edit(_ben.Api, words.Merged, u => u.Set(e => e.LexemeForm["en"], Late));
        await SyncNearby(_ann);
        // Neither of the two is hers
        (await SyncNearby(cat)).Should().BeEmpty();
        (await SyncNearby(_ben)).Should().ContainSingle();
        (await Note(_ben, words.Into)).Should().Be(Late);

        // It doesn't belong there after all
        await SetNote(_ben, words.Into, "");
        (await SyncNearby(_ben)).Should().BeEmpty();
        for (var i = 0; i < 2; i++) foreach (var device in devices)
        {
            (await SyncNearby(device)).Should().BeEmpty("he was told already");
            (await Note(device, words.Into)).Should().Be("");
        }
        // Then Lexbox can be reached
        foreach (var device in devices)
        {
            await Sync(device, _server);
            (await Note(device, words.Into)).Should().Be("");
        }

        Task<LateEdits[]> SyncNearby(MiniLcmApiFixture device) => LateWorkOnMergedTests.SyncNearby(device, _server);
    }

    /// <summary>A first download or upload has all words in it</summary>
    [Fact]
    public async Task ManyWordsAtOnce_TakeNoTime()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await Merge(_ann.Api, words);
        await _ann.Api.BulkCreateEntries(Enumerable.Range(0, 3000).Select(i => new Entry { LexemeForm = { ["en"] = $"word {i}" }, Senses = [new() { Gloss = { ["en"] = "gloss" } }] }).ToAsyncEnumerable());
        var sent = (await _ann.DataModel.SyncWith(_server.DataModel)).MissingFromRemote;
        var received = (await _ben.DataModel.SyncWith(_server.DataModel)).MissingFromLocal;
        foreach (var (device, r, s) in new[] { (_ann, Array.Empty<Commit>(), sent), (_ben, received, []) })
        {
            var time = System.Diagnostics.Stopwatch.StartNew();
            (await device.GetService<LateEditsOfMerged>().TakeAlong(r, s)).ChangedEntryIds.Should().BeEmpty();
            time.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5));
        }
    }

    /// <summary>It took 28 seconds with 42,000 commits when it read again what the sync had just brought or sent</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFirstDownloadOrUpload_DoesNotReadTheHistoryAgain(bool isUpload)
    {
        const int count = 100;
        var rows = new RowCounter();
        var device = MiniLcmApiFixture.Create(seedWs: isUpload, configureServices: s => s.ConfigureDbContext<LcmCrdtDbContext>(o => o.AddInterceptors(rows)));
        _devices.Add(device);
        await device.InitializeAsync();
        var lexbox = MiniLcmApiFixture.Create(seedWs: !isUpload);
        _devices.Add(lexbox);
        await lexbox.InitializeAsync();
        var author = isUpload ? device : lexbox;
        for (var i = 0; i < count; i++) await author.Api.CreateEntry(new() { LexemeForm = { ["en"] = $"word {i}" } });
        var results = await device.DataModel.SyncWith(lexbox.DataModel);
        (isUpload ? results.MissingFromRemote : results.MissingFromLocal).Length.Should().BeGreaterThanOrEqualTo(count);

        rows.OfHistory = 0;
        await device.GetService<LateEditsOfMerged>().TakeAlong(results.MissingFromLocal, results.MissingFromRemote, withUndated: true);
        rows.OfHistory.Should().BeLessThan(5);

        // An interrupted sync leaves them to the next one, which has to read them
        await device.GetService<LateEditsOfMerged>().TakeAlong([], [], withUndated: true);
        rows.OfHistory.Should().BeGreaterThanOrEqualTo(count);
    }

    /// <summary>Counts what is read of commits and their changes, but not a list of only their ids</summary>
    private class RowCounter : DbCommandInterceptor
    {
        public int OfHistory { get; set; }

        public override InterceptionResult DataReaderDisposing(DbCommand command, DataReaderDisposingEventData eventData, InterceptionResult result)
        {
            if (command.CommandText.Contains("ChangeEntities") || command.CommandText.Contains("\"Metadata\"")) OfHistory += eventData.ReadCount;
            return result;
        }
    }

    /// <summary>He took his text along to the second word. She saw it there, and left it out when she merged that into the third one</summary>
    [Fact]
    public async Task WhatTheSecondMergeOfAChainLeftOut_StaysOut()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await Merge(_ann.Api, words);
        await SetNote(_ben, words.Merged, Late);
        await SyncNearby(_ben, _ann);
        (await Note(_ann, words.Into)).Should().Be(Late);
        await MergeIntoThird(words);
        await Sync(_ann, _server);
        await Sync(_ben, _server);
        await SyncAll();
        ((await Note(_ann, words.Third)), (await Note(_ben, words.Third))).Should().Be(("", ""));
    }

    /// <summary>She didn't know that he had taken it along to the second word</summary>
    [Fact]
    public async Task WhatTheSecondMergeOfAChainDidNotKnow_IsInTheThird()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await Merge(_ann.Api, words);
        await Sync(_ann, _server);
        await SetNote(_ben, words.Merged, Late);
        // The app is closed before the second half of this sync, so only he has it in the second word
        var results = await _ben.DataModel.SyncWith(_server.DataModel);
        (await _ben.GetService<LateEditsOfMerged>().TakeAlong(results.MissingFromLocal, results.MissingFromRemote, withUndated: true)).ChangedEntryIds.Should().Equal(words.Into);
        await MergeIntoThird(words);
        await Sync(_ann, _server);
        await Sync(_ben, _server);
        await SyncAll();
        ((await Note(_ann, words.Third)), (await Note(_ben, words.Third))).Should().Be((Late, Late));
    }

    private async Task MergeIntoThird(Words words)
    {
        var third = (await _ann.Api.GetEntry(words.Third))!;
        await _ann.Api.MergeEntries((await _ann.Api.GetEntry(words.Into))!, third, third, new Dictionary<Guid, Guid>());
    }

    /// <summary>A sync can come between looking at the two and merging them. She never saw what it brought</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhatArrivedAfterSheLooked_IsTakenAlong(bool isInMeaning)
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        var (source, target) = ((await _ann.Api.GetEntry(words.Merged))!, (await _ann.Api.GetEntry(words.Into))!);
        if (isInMeaning) await EditSense(_ben.Api, words.Merged, words.Combined, u => u.Set(s => s.Gloss["en"], Late));
        else await SetNote(_ben, words.Merged, Late);
        await Sync(_ben, _server);
        await Sync(_ann, _server);
        await _ann.Api.MergeEntries(source, target, target, new Dictionary<Guid, Guid> { [words.Combined] = words.IntoSense });
        await SyncAll();
        var into = (await _ben.Api.GetEntry(words.Into))!;
        (isInMeaning ? into.Senses.Single(s => s.Id == words.IntoSense).Gloss["en"] : into.Note["en"].GetPlainText()).Should().Contain(Late);
    }

    /// <summary>The same for a custom text, where she left out what she saw</summary>
    [Fact]
    public async Task ACustomTextThatArrivedAfterSheLooked_IsTakenAlong()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await _ann.Api.SetCustomFieldTexts<Entry>(words.Merged, words.Merged, [new(EntryField, "en", Text("seen"))]);
        await SyncAll();
        var (source, target) = ((await _ann.Api.GetEntry(words.Merged))!, (await _ann.Api.GetEntry(words.Into))!);
        source.CustomFields.Should().NotBeNull();
        await _ben.Api.SetCustomFieldTexts<Entry>(words.Merged, words.Merged, [new(EntryField, "en", Text(Late))]);
        await Sync(_ben, _server);
        await Sync(_ann, _server);
        await _ann.Api.MergeEntries(source, target, target, customTextsChosen: true);
        await SyncAll();
        (await _ben.Api.GetEntry(words.Into))!.CustomFields!.Texts[EntryField]["en"].GetPlainText().Should().Be(Late);
    }

    /// <summary>The sync says that it worked, and the commits get their date. The next one has nothing new to send or receive</summary>
    [Theory]
    [InlineData("Commits")]
    [InlineData("Snapshots")]
    public async Task WhenTakingAlongFails_TheNextSyncDoesIt(string table)
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await Merge(_ann.Api, words);
        await Sync(_ann, _server);
        await SetNote(_ben, words.Merged, Late);
        var results = await _ben.DataModel.SyncWith(_server.DataModel);
        await using var db = await _ben.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
#pragma warning disable EF1002, EF1003 // a fixed name
        await db.Database.ExecuteSqlRawAsync("CREATE TRIGGER Fails BEFORE INSERT ON " + table + " BEGIN SELECT RAISE(FAIL, 'test'); END");
#pragma warning restore EF1002, EF1003
        try
        {
            await _ben.GetService<LateEditsOfMerged>().TakeAlong(results.MissingFromLocal, results.MissingFromRemote, withUndated: true);
        }
        catch (DbUpdateException)
        {
            // The app goes on, too
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("DROP TRIGGER Fails");
            await _ben.GetService<SyncRepository>().UpdateSyncDate(DateTimeOffset.UtcNow, results.MissingFromLocal.Concat(results.MissingFromRemote).Select(c => c.Id));
        }
        (await Note(_ben, words.Into)).Should().NotContain(Late);

        (await Sync(_ben, _server)).Should().ContainSingle();
        (await Note(_ben, words.Into)).Should().Be(Late);
        (await Sync(_ben, _server)).Should().BeEmpty("it is done");
    }

    /// <summary>She merged them and never syncs again, or the server did. His app shows both words until it is updated</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhatAnOldAppWrote_IsTakenAlongOnceItIsUpdated(bool sheStillSyncs)
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await Merge(_ann.Api, words);
        await Sync(_ann, _server);
        await WriteWithOldApp(_ben, words.Merged, Late);
        await Sync(_ben, _server, isOldApp: true);
        if (sheStillSyncs) await Sync(_ann, _server);
        (await Note(_server, words.Into) == Late).Should().Be(sheStillSyncs);
        // His app has never done this before
        await _ben.DataModel.RemoveLocalState("lateEditsOfMerged");

        (await Sync(_ben, _server)).Length.Should().Be(sheStillSyncs ? 0 : 1);
        (await Note(_server, words.Into)).Should().Be(Late);

        // Only once
        await SetNote(_ben, words.Into, "");
        await Sync(_ben, _server);
        (await Note(_ben, words.Into)).Should().Be("");
    }

    /// <summary>It went to the end of a chain, and was left out when that was merged again. None of the words before had it</summary>
    [Fact]
    public async Task WhatAnOldAppWrote_DoesNotComeBack_WhenALaterMergeLeftItOut()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        var last = await _ann.Api.CreateEntry(new() { LexemeForm = { ["en"] = "last" } });
        await Merge(_ann.Api, words);
        await MergeIntoThird(words);
        await Sync(_ann, _server);
        await WriteWithOldApp(_ben, words.Merged, Late);
        await Sync(_ben, _server, isOldApp: true);
        await Sync(_ann, _server);
        (await Note(_ann, words.Third)).Should().Be(Late);
        await _ann.Api.MergeEntries((await _ann.Api.GetEntry(words.Third))!, last, last, new Dictionary<Guid, Guid>());
        await Sync(_ann, _server);
        await _ben.DataModel.RemoveLocalState("lateEditsOfMerged");

        (await Sync(_ben, _server)).Should().BeEmpty();
        (await Note(_ben, last.Id)).Should().Be("");
    }

    /// <summary>Her app can't read a text when she merges, and is updated before the merge is sent</summary>
    [Fact]
    public async Task ATextThatHerAppCouldNotReadYet_IsTakenAlongAfterTheUpdate()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await SetNote(_ben, words.Merged, Late);
        await Sync(_ben, _server);
        await Sync(_ann, _server);
        await using var db = await _ann.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var type = JsonPatchChange<Entry>.TypeName;
        (await db.Database.ExecuteSqlAsync($"UPDATE ChangeEntities SET Change = replace(Change, {type}, 'ChangeFromTheFuture'), AuthoredModelVersion = AuthoredModelVersion + 1 WHERE EntityId = {words.Merged} AND instr(Change, {Late}) > 0")).Should().Be(1);
        await _ann.DataModel.RegenerateSnapshots();
        (await Note(_ann, words.Merged)).Should().NotContain(Late);
        await Merge(_ann.Api, words);

        await db.Database.ExecuteSqlAsync($"UPDATE ChangeEntities SET Change = replace(Change, 'ChangeFromTheFuture', {type}), AuthoredModelVersion = AuthoredModelVersion - 1 WHERE instr(Change, 'ChangeFromTheFuture') > 0");
        await _ann.DataModel.RegenerateSnapshots();
        await SyncAll();

        foreach (var device in _devices) (await Note(device, words.Into)).Should().Contain(Late);
    }

    /// <summary>A merge of two meanings by itself, as FieldWorks makes them, says what was seen too. What it did with their texts comes with the sync</summary>
    [Fact]
    public async Task WhatWasInAMeaningBeforeItWasCombinedByItself_IsNotTakenAlong()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await EditSense(_ann.Api, words.Merged, words.Combined, u => u.Set(s => s.Gloss["en"], "left out"));
        await _ann.GetService<CrdtMergeApi>().SubmitCombineSenses(words.Combined, words.IntoSense);
        (await Sync(_ann, _server)).Should().BeEmpty();
        (await _ann.Api.GetSense(words.Into, words.IntoSense))!.Gloss["en"].Should().Be("own");
    }

    private static async Task SetNote(MiniLcmApiFixture device, Guid id, string text)
    {
        var before = (await device.Api.GetEntry(id))!;
        await device.Api.UpdateEntry(before, before with { Note = text == "" ? new() : new() { ["en"] = Text(text) } });
    }

    private static async Task WriteWithOldApp(MiniLcmApiFixture device, Guid id, string note)
    {
        var commit = await device.DataModel.AddChanges(device.GetService<CurrentProjectService>().ProjectData.ClientId, [new JsonPatchChange<Entry>(id, (JsonPatchDocument<Entry>)new UpdateObjectInput<Entry>().Set(e => e.Note["en"], Text(note)).Patch)]);
        await using var db = await device.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        await db.Set<ChangeEntity<IChange>>().Where(c => c.CommitId == commit.Id).ExecuteUpdateAsync(u => u.SetProperty(c => c.AuthoredModelVersion, LcmCrdtKernel.LateEditsModelVersion - 1));
    }

    private static async Task<string> Note(MiniLcmApiFixture device, Guid id) => (await device.Api.GetEntry(id))!.Note["en"].GetPlainText();

    /// <summary>Otherwise people wonder about an edit in their name that they didn't make</summary>
    [Fact]
    public async Task Activity_NamesTheMergedWord_WithTheTextsThatWereKeptFromIt()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await Merge(_ann.Api, words);
        await SetNote(_ben, words.Merged, Late);
        await EditSense(_ben.Api, words.Merged, words.Combined, u => u.Set(s => s.Gloss["en"], "late gloss"));
        await SyncAll();
        // One that comes later has nothing to do with it
        await MergeThird(words);
        await SyncAll();
        (await KeptFrom(_ann)).Should().Equal("merged", "merged");
        (await _ann.GetService<HistoryService>().GetHistory(words.Into)).Where(h => h.Metadata[CommitHelpers.TakenAlongProp] is not null).Select(h => h.Info.KeptFrom?.Headword)
            .Should().Equal("merged");
    }

    [Fact]
    public async Task AReviewedWordNeedsAnotherLook_AlsoWhenTheReviewersOwnDeviceKeptTheText()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await Merge(_ann.Api, words);
        await _ann.Api.MarkReviewed([new(words.Into, (await _ann.Api.GetEntryWithReview(words.Into))!.Review.Seen)]);
        await SetNote(_ben, words.Merged, Late);
        // His edit arrives first, so her device writes it into the word
        await Sync(_ben, _server);
        await Sync(_ann, _server);
        await SyncAll();
        (await Note(_ann, words.Into)).Should().Contain(Late);

        foreach (var device in new[] { _ann, _ben })
        {
            (await device.Api.GetEntryWithReview(words.Into))!.Review.State.Should().Be(ReviewState.ChangedSince);
            var kept = (await device.GetService<HistoryService>().ChangesSinceReview(words.Into)).Where(a => a.Metadata[CommitHelpers.TakenAlongProp] is not null);
            kept.Should().ContainSingle().Which.Changes.Should().ContainSingle().Which.Info.KeptFrom!.Headword.Should().Be("merged");
        }
    }

    [Fact]
    public async Task Activity_NamesNoMergedWord_WhenTwoMeaningsOfOneWordWereCombined()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await _ann.GetService<CrdtMergeApi>().SubmitCombineSenses(words.Combined, words.Moved);
        await EditSense(_ben.Api, words.Merged, words.Combined, u => u.Set(s => s.Gloss["en"], "late gloss"));
        await SyncAll();
        (await KeptFrom(_ann)).Should().Equal([null]);
    }

    [Fact]
    public async Task SomebodyWhoMayNotWriteAnyMore_WritesAndHearsNothing()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await Merge(_ann.Api, words);
        await SetNote(_ben, words.Merged, Late);
        await _ben.GetService<CurrentProjectService>().UpdateUserRole(UserProjectRole.Observer);
        await Sync(_ann, _server);
        (await Sync(_ben, _server)).Should().BeEmpty();
        (await KeptFrom(_ben)).Should().BeEmpty();
    }

    [Fact]
    public async Task Activity_NamesTheRightWord_WhenTwoWereMerged()
    {
        await CreateDevices();
        var words = await CreateSharedWords();
        await Merge(_ann.Api, words);
        await MergeThird(words);
        await SetNote(_ben, words.Merged, Late);
        await SyncAll();
        (await KeptFrom(_ann)).Should().Equal("merged");
        await using var db = await _ann.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        // Stored for good
        (await db.Set<Commit>().AsNoTracking().ToArrayAsync()).Select(c => c.Metadata["TakenAlong"]).Where(id => id is not null).Should().Equal(words.Merged.ToString());
    }

    private async Task MergeThird(Words words)
    {
        var into = (await _ann.Api.GetEntry(words.Into))!;
        await _ann.Api.MergeEntries((await _ann.Api.GetEntry(words.Third))!, into, into, new Dictionary<Guid, Guid>());
    }

    private static async Task<string?[]> KeptFrom(MiniLcmApiFixture device)
    {
        var activity = await device.GetService<HistoryService>().ProjectActivity();
        activity.Where(a => !a.Metadata.ExtraMetadata.ContainsKey("TakenAlong")).SelectMany(a => a.Changes).Should().AllSatisfy(c => c.Info.KeptFrom.Should().BeNull());
        return [.. activity.Where(a => a.Metadata.ExtraMetadata.ContainsKey("TakenAlong")).Select(a => a.Changes.Select(c => c.Info.KeptFrom?.Headword).Distinct().Single())];
    }

    /// <param name="note">what she chooses, instead of both texts</param>
    private static async Task Merge(IMiniLcmApi api, Words words, string? note = null)
    {
        var (source, target) = ((await api.GetEntry(words.Merged))!, (await api.GetEntry(words.Into))!);
        var result = target.Copy();
        // What the page suggests: both texts
        if (note is null && source.Note.Count > 0)
        {
            result.Note = new() { ["en"] = Text("own; old") };
            result.LiteralMeaning = new() { ["en"] = Text("own; old") };
            result.Senses[0].Gloss = new() { ["en"] = "own; old" };
            result.Senses[0].Definition = new() { ["en"] = Text("own; old") };
        }
        if (note is not null) result.Note = note == "" ? new() : new() { ["en"] = Text(note) };
        await api.MergeEntries(source, target, result, new Dictionary<Guid, Guid> { [words.Combined] = words.IntoSense });
    }

    private static async Task<string> Where(IMiniLcmApi api, Words words)
    {
        List<string> found = [];
        if (await Has(words.Into)) found.Add("other word");
        if (await Has(words.Merged)) found.Add("merged word");
        return found.Count == 0 ? "hidden" : string.Join(" and ", found);

        async Task<bool> Has(Guid id)
        {
            if (await api.GetEntry(id) is not { } entry) return false;
            if (JsonSerializer.Serialize(entry).Contains(Late)) return true;
            if (JsonSerializer.Serialize(await api.GetEntryComments(id)).Contains(Late)) return true;
            return (await api.GetEntryWithReview(id))!.Review.ReviewedAt is not null;
        }
    }
}
