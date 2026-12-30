using System.Reflection;
using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Application;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Infrastructure;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

/// <summary>Numbers, dates and list items of custom fields: FieldWorks owns them, FW Lite keeps a copy</summary>
[Trait("Category", "Integration")]
public class CustomFieldValueSyncTests(ITestOutputHelper output) : IAsyncLifetime
{
    private readonly SyncFixture _fixture = SyncFixture.Create("custom-values-" + Guid.NewGuid().ToString("N")[..8], nameof(CustomFieldValueSyncTests));
    private FwDataMiniLcmApi FwData => _fixture.FwDataApi;
    private CrdtMiniLcmApi Crdt => _fixture.CrdtApi;
    private LcmCache Cache => FwData.Cache;
    private ISilDataAccessManaged Data => (ISilDataAccessManaged)Cache.DomainDataByFlid;
    private ProjectSnapshot _snapshot = null!;
    private Guid _list;
    private readonly Guid _checked = Guid.NewGuid(), _byTwo = Guid.NewGuid(), _guess = Guid.NewGuid();
    private static readonly Dictionary<string, int> Classes = new()
    {
        [CustomFieldClass.Entry] = LexEntryTags.kClassId, [CustomFieldClass.Sense] = LexSenseTags.kClassId, [CustomFieldClass.ExampleSentence] = LexExampleSentenceTags.kClassId
    };
    private readonly Entry _entry = NewEntry("word");

    private static Entry NewEntry(string word) => new()
    {
        Id = Guid.NewGuid(), LexemeForm = { ["en"] = word },
        Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "gloss of " + word }, ExampleSentences = [new ExampleSentence { Id = Guid.NewGuid() }] }]
    };

    private static Guid[] Objects(Entry entry) => [entry.Id, entry.Senses[0].Id, entry.Senses[0].ExampleSentences[0].Id];

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        await FwData.CreateEntry(_entry.Copy());
        FwData.ReadCustomFieldValues = true;
        Do(() =>
        {
            var list = Cache.ServiceLocator.GetInstance<ICmPossibilityListFactory>().CreateUnowned("Reliability", Cache.DefaultAnalWs);
            _list = list.Guid;
            var items = Cache.ServiceLocator.GetInstance<ICmPossibilityFactory>();
            var parent = items.Create(_checked, list);
            parent.Name.set_String(Cache.DefaultAnalWs, "checked");
            parent.Description.set_String(Cache.DefaultAnalWs, "A long description that must stay in FieldWorks");
            items.Create(_byTwo, parent).Name.set_String(Cache.DefaultAnalWs, "by two people");
            items.Create(_guess, list).Abbreviation.set_String(Cache.DefaultAnalWs, "?");
        });
        foreach (var classId in Classes.Values)
        {
            AddField(classId, CellarPropertyType.Integer);
            AddField(classId, CellarPropertyType.GenDate);
            AddField(classId, CellarPropertyType.ReferenceAtomic, _list);
            AddField(classId, CellarPropertyType.ReferenceCollection, _list);
        }
    }

    public Task DisposeAsync() => _fixture.DisposeAsync();

    private void Do(Action action) => NonUndoableUnitOfWorkHelper.Do(Cache.ActionHandlerAccessor, action);

    private void AddField(int classId, CellarPropertyType type, Guid list = default, string? name = null) => Do(new FieldDescription(Cache)
    {
        Class = classId, Name = name ?? type.ToString(), Userlabel = type.ToString(), HelpString = "", Type = type, ListRootId = list, DstCls = list == default ? 0 : CmPossibilityTags.kClassId
    }.UpdateCustomField);

    private void SetInFieldWorks(Guid id, int number, int date, Guid? one, params Guid[] many) => Do(() =>
    {
        var obj = Cache.ServiceLocator.GetObject(id);
        int Flid(CellarPropertyType type) => Cache.MetaDataCacheAccessor.GetFieldId2(obj.ClassID, type.ToString(), true);
        int Hvo(Guid item) => Cache.ServiceLocator.GetObject(item).Hvo;
        Data.SetInt(obj.Hvo, Flid(CellarPropertyType.Integer), number);
        Data.SetGenDate(obj.Hvo, Flid(CellarPropertyType.GenDate), new GenDate(date));
        Data.SetObjProp(obj.Hvo, Flid(CellarPropertyType.ReferenceAtomic), one is null ? 0 : Hvo(one.Value));
        var items = Flid(CellarPropertyType.ReferenceCollection);
        Data.Replace(obj.Hvo, items, 0, Data.get_VecSize(obj.Hvo, items), [.. many.Select(Hvo)], many.Length);
    });

    private void SetAll(int number, int date, Guid? one, params Guid[] many)
    {
        foreach (var id in Objects(_entry)) SetInFieldWorks(id, number, date, one, many);
    }

    /// <summary>For the word, its sense and its example: number date one many</summary>
    private async Task<string[]> Read(IMiniLcmApi api, Entry? which = null)
    {
        var entry = await api.GetEntry((which ?? _entry).Id);
        if (entry is null) return [];
        var names = new Dictionary<Guid, string> { [_checked] = "checked", [_byTwo] = "by two", [_guess] = "guess" };
        string Describe(string @class, CustomFieldValues? values)
        {
            Guid Id(string type, CellarPropertyType name) => CustomFieldDefinition.MakeId(@class, type, name.ToString());
            string Items(string type, CellarPropertyType name) => string.Join("+", (values?.Items?.GetValueOrDefault(Id(type, name)) ?? []).Select(i => names[i]).Order());
            return $"{values?.Numbers?.GetValueOrDefault(Id("Integer", CellarPropertyType.Integer)) ?? 0} {values?.Numbers?.GetValueOrDefault(Id("GenDate", CellarPropertyType.GenDate)) ?? 0} [{Items("RA", CellarPropertyType.ReferenceAtomic)}] [{Items("RC", CellarPropertyType.ReferenceCollection)}]";
        }
        return [Describe("LexEntry", entry.CustomFields), Describe("LexSense", entry.Senses[0].CustomFields), Describe("LexExampleSentence", entry.Senses[0].ExampleSentences[0].CustomFields)];
    }

    private async Task BothHave(string expected)
    {
        (await Read(FwData)).Should().Equal([expected, expected, expected], "FieldWorks should have them");
        (await Read(Crdt)).Should().Equal([expected, expected, expected], "FW Lite should have them");
    }

    private async Task Import()
    {
        await _fixture.SyncService.Import(Crdt, FwData);
        _snapshot = await _fixture.RegenerateAndGetSnapshot();
    }

    private async Task<(int Crdt, int FwData)> Sync()
    {
        var result = await _fixture.SyncService.Sync(Crdt, FwData, _snapshot);
        _snapshot = await _fixture.RegenerateAndGetSnapshot();
        return (result.CrdtChanges, result.FwdataChanges);
    }

    /// <summary>All custom field values as liblcm holds them, also what it can't read any more</summary>
    private string[] InFieldWorks()
    {
        var values = (Dictionary<Tuple<ICmObject, int>, object>)typeof(LcmCache).GetFields(BindingFlags.NonPublic | BindingFlags.Instance)
            .Single(f => f.FieldType == typeof(Dictionary<Tuple<ICmObject, int>, object>)).GetValue(Cache)!;
        return [.. values.Select(v => $"{v.Key.Item1.Guid} {v.Key.Item2} " + v.Value switch
        {
            ICmObject item => item.Guid.ToString(),
            ICmObjectId id => id.Guid.ToString(),
            ILcmVector items => string.Join(",", items.ToGuidArray()),
            var other => other?.ToString()
        }).Order()];
    }

    [Fact]
    public async Task Import_BringsAll_AndFieldWorksStaysAsItIs()
    {
        SetAll(7, 195002032, _byTwo, _checked, _guess);
        var before = InFieldWorks();

        await Import();

        await BothHave("7 195002032 [by two] [checked+guess]");
        var items = await Crdt.GetListItems().ToArrayAsync();
        items.Should().BeEquivalentTo([
            new ListItem { Id = _checked, ListId = _list, Name = new() { ["en"] = "checked" } },
            new ListItem { Id = _byTwo, ListId = _list, ParentId = _checked, Name = new() { ["en"] = "by two people" } },
            new ListItem { Id = _guess, ListId = _list, Name = [], Abbreviation = { ["en"] = "?" } }
        ]);
        (await Crdt.GetCustomFieldDefinitions().ToArrayAsync()).Should().HaveCount(12).And.OnlyContain(f => f.ValuesAreSynced);
        (await Sync()).Should().Be((0, 0));
        InFieldWorks().Should().Equal(before);
    }

    [Fact]
    public async Task AProjectThatOnlyKnewTheNames_GetsTheValuesWithOneSync()
    {
        await Import();
        SetAll(7, 195002032, _byTwo, _checked, _guess);
        // As the version before this one stored the fields
        foreach (var field in await Crdt.GetCustomFieldDefinitions().ToArrayAsync()) await Crdt.UpdateCustomFieldDefinition(field with { ValuesAreSynced = false });
        await Crdt.CopyCustomFieldValues([], new Dictionary<Guid, CustomFieldValues>());
        _snapshot = await _fixture.RegenerateAndGetSnapshot();
        var before = InFieldWorks();

        // 12 fields, 3 items, 4 values of 3 objects
        (await Sync()).Should().Be((12 + 3 + 12, 0));

        await BothHave("7 195002032 [by two] [checked+guess]");
        (await Sync()).Should().Be((0, 0));
        InFieldWorks().Should().Equal(before);
    }

    [Fact]
    public async Task ChangesInFieldWorks_Arrive()
    {
        SetAll(7, 195002032, _byTwo, _checked, _guess);
        await Import();

        SetAll(-1, -100000001, _guess, _byTwo, _checked);
        (await Sync()).Should().Be((12, 0));
        await BothHave("-1 -100000001 [guess] [by two+checked]");

        SetAll(0, 0, null);
        (await Sync()).Should().Be((12, 0));
        await BothHave("0 0 [] []");
        (await Sync()).Should().Be((0, 0));
    }

    [Fact]
    public async Task ARenamedItem_IsOneChange()
    {
        SetAll(0, 0, _checked, _checked);
        await Import();
        Do(() => Cache.ServiceLocator.GetInstance<ICmPossibilityRepository>().GetObject(_checked).Name.set_String(Cache.DefaultAnalWs, "verified"));

        (await Sync()).Should().Be((1, 0));

        (await Crdt.GetListItems().SingleAsync(i => i.Id == _checked)).Name["en"].Should().Be("verified");
        await BothHave("0 0 [checked] [checked]");
    }

    /// <summary>liblcm leaves the id of the deleted item in the field with room for one, where its own ways to read and clear it throw</summary>
    [Fact]
    public async Task ADeletedItem_IsGone_AndSoIsTheOneBelowIt()
    {
        SetAll(7, 0, _byTwo, _byTwo, _guess);
        await Import();
        Do(() => Cache.ServiceLocator.GetInstance<ICmPossibilityRepository>().GetObject(_checked).Delete());

        // Only the two items: deleting them takes them out of the values
        (await Sync()).Should().Be((2, 0));

        await BothHave("7 0 [] [guess]");
        InFieldWorks().Should().Contain(v => v.Contains(_byTwo.ToString()), "otherwise this doesn't test the item that liblcm leaves behind");
        (await Sync()).Should().Be((0, 0));
        await Crdt.UpdateEntry(_entry.Id, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm["en"], "edited"));
        (await Sync()).Should().Be((0, 1));
    }

    [Fact]
    public async Task AListThatFwLiteHasAsObjects_IsNotCopied()
    {
        var noun = Guid.NewGuid();
        await FwData.CreatePartOfSpeech(new PartOfSpeech { Id = noun, Name = { ["en"] = "special noun" } });
        AddField(LexSenseTags.kClassId, CellarPropertyType.ReferenceAtomic, Cache.LangProject.PartsOfSpeechOA.Guid, "Pos");
        Do(() =>
        {
            var sense = Cache.ServiceLocator.GetObject(_entry.Senses[0].Id);
            Data.SetObjProp(sense.Hvo, Cache.MetaDataCacheAccessor.GetFieldId2(sense.ClassID, "Pos", true), Cache.ServiceLocator.GetObject(noun).Hvo);
        });

        await Import();

        var field = CustomFieldDefinition.MakeId("LexSense", "RA", "Pos");
        (await Crdt.GetEntry(_entry.Id))!.Senses[0].CustomFields!.Items![field].Should().Equal(noun);
        (await Crdt.GetListItems().CountAsync()).Should().Be(3, "only the items of the other list");
        (await Sync()).Should().Be((0, 0));

        await Crdt.DeletePartOfSpeech(noun);
        output.WriteLine($"part of speech deleted in FW Lite: {await Sync()}, then {await Sync()}, then {await Sync()}");
        ((await Crdt.GetEntry(_entry.Id))!.Senses[0].CustomFields!.Items?.ContainsKey(field)).Should().NotBeTrue();
        (await Sync()).Should().Be((0, 0));
    }

    [Fact]
    public async Task AWordRestoredAfterItsDeleteWasSynced_HasItsValuesOnBothSides()
    {
        SetAll(7, 195002032, _byTwo, _checked, _guess);
        await Import();
        var word = (await Crdt.GetEntry(_entry.Id))!;
        await Crdt.DeleteEntry(_entry.Id);
        await Sync();
        (await FwData.GetEntry(_entry.Id)).Should().BeNull();

        await _fixture.Services.GetRequiredService<EntryRestoreService>().RestoreEntry(word.Id);
        output.WriteLine($"{await Sync()}");

        await BothHave("7 195002032 [by two] [checked+guess]");
        (await Sync()).Should().Be((0, 0));
    }

    [Fact]
    public async Task ADryRun_WritesNothing_AndSaysWhatItWouldWrite()
    {
        await Import();
        SetAll(7, 0, _byTwo);
        var result = await _fixture.SyncService.SyncDryRun(Crdt, FwData, _snapshot);
        result.CrdtChanges.Should().Be(6);
        (await Read(Crdt)).Should().Equal("0 0 [] []", "0 0 [] []", "0 0 [] []");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WordsMergedInFwLite(bool itemWasDeleted)
    {
        var other = NewEntry("other");
        await FwData.CreateEntry(other.Copy());
        foreach (var id in Objects(_entry)) SetInFieldWorks(id, 7, 195002032, _byTwo, _byTwo);
        foreach (var id in Objects(other)) SetInFieldWorks(id, 0, 0, null, _guess);
        await Import();
        if (itemWasDeleted)
        {
            Do(() => Cache.ServiceLocator.GetInstance<ICmPossibilityRepository>().GetObject(_byTwo).Delete());
            await Sync();
        }

        await Crdt.MergeEntries((await Crdt.GetEntry(_entry.Id))!, (await Crdt.GetEntry(other.Id))!, (await Crdt.GetEntry(other.Id))!,
            new Dictionary<Guid, Guid> { [_entry.Senses[0].Id] = other.Senses[0].Id });
        output.WriteLine("merged: " + string.Join(" / ", await Read(Crdt, other)));
        for (var i = 0; i < 3; i++)
        {
            try { output.WriteLine($"sync {i}: {await Sync()}"); }
            catch (Exception e) { output.WriteLine($"sync {i} THROWS {e}"); break; }
            output.WriteLine("  FieldWorks: " + string.Join(" / ", await Read(FwData, other)));
            output.WriteLine("  FW Lite:    " + string.Join(" / ", await Read(Crdt, other)));
        }
        (await Read(Crdt, other)).Should().Equal(await Read(FwData, other));
        // liblcm can't merge a word whose single list item is gone, so the sync leaves it there with what it had
        foreach (var api in new IMiniLcmApi[] { FwData, Crdt })
        {
            var merged = await api.GetEntry(_entry.Id);
            output.WriteLine($"  still there in {api.GetType().Name}: {merged is not null}, {merged?.CustomFields?.Numbers?.Count} numbers, {merged?.Senses.Count} senses");
            (merged is not null).Should().Be(itemWasDeleted);
        }
    }
}
