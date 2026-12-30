using System.Runtime.CompilerServices;
using FwLiteProjectSync.Tests.Fixtures;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// When a list item is deleted, liblcm mostly leaves its id in custom fields with room for one item, and saves it. Whatever reads or clears the field throws from then on.
/// The words are A(a1:ea) and B(b1:eb). "gone" is the deleted item, and "good" one that is still there.
/// </summary>
[Trait("Category", "Integration")]
public class MergeWithDeletedListItemTests(SyncFixture fixture) : MergeSyncTestsBase(fixture)
{
    private const string FieldName = "Item";
    private Guid _gone, _good;
    private LcmCache Cache => FwData.Cache;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        Do(() =>
        {
            var list = Create<ICmPossibilityListFactory>().CreateUnowned(FieldName, Cache.DefaultAnalWs);
            _gone = Create<ICmPossibilityFactory>().Create(Guid.NewGuid(), list).Guid;
            _good = Create<ICmPossibilityFactory>().Create(Guid.NewGuid(), list).Guid;
            foreach (var classId in new[] { LexEntryTags.kClassId, LexSenseTags.kClassId, LexExampleSentenceTags.kClassId, MoFormTags.kClassId })
            {
                if (Create<IFwMetaDataCacheManaged>().FieldExists(classId, FieldName, false)) continue;
                new FieldDescription(Cache)
                {
                    Class = classId, Name = FieldName, Userlabel = FieldName, HelpString = "", Type = CellarPropertyType.ReferenceAtomic, DstCls = CmPossibilityTags.kClassId, ListRootId = list.Guid
                }.UpdateCustomField();
            }
        });
        await CreateEntry(FwData, "A", Sense("a1", "ea"));
        await CreateEntry(FwData, "B", Sense("b1", "eb"));
    }

    private void Do(Action action) => NonUndoableUnitOfWorkHelper.Do(Cache.ActionHandlerAccessor, action);

    private ICmObject Object(string name) => name.StartsWith("form ") ? LexEntry(name["form ".Length..]).LexemeFormOA : Cache.ServiceLocator.GetObject(Id(name));

    private int Field(ICmObject obj) => Cache.MetaDataCacheAccessor.GetFieldId2(obj.ClassID, FieldName, true);

    /// <param name="fromFile">as liblcm has it after it loads a file, until something reads the field</param>
    private void Set(string name, string item, bool fromFile = true)
    {
        if (item == "none") return;
        var (obj, value) = (Object(name), Cache.ServiceLocator.GetObject(item == "gone" ? _gone : _good));
        Do(() => Cache.DomainDataByFlid.SetObjProp(obj.Hvo, Field(obj), value.Hvo));
        if (fromFile) CustomProperties(Cache)[new(obj, Field(obj))] = value.Id;
    }

    private void DeleteItem() => Do(() => Cache.DomainDataByFlid.DeleteObj(Cache.ServiceLocator.GetObject(_gone).Hvo));

    [UnsafeAccessor(UnsafeAccessorKind.Field)]
    private static extern ref Dictionary<Tuple<ICmObject, int>, object> CustomProperties(LcmCache cache);

    public static TheoryData<string, string, string, bool, bool> Merges()
    {
        var data = new TheoryData<string, string, string, bool, bool>();
        foreach (var on in new[] { "entry", "sense", "form" })
        {
            foreach (var (merged, kept) in new[] { ("gone", "none"), ("none", "gone"), ("gone", "good"), ("good", "gone"), ("gone", "gone") })
            {
                data.Add(on, merged, kept, true, true);
                data.Add(on, merged, kept, false, true);
            }
            data.Add(on, "good", "gone", true, false);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Merges))]
    public async Task AMergeInLite_IsRepeated_AndAGoodItemStays(string on, string merged, string kept, bool fromFile, bool deletedBeforeTheMerge)
    {
        var (from, into) = on switch { "entry" => ("A", "B"), "sense" => ("a1", "b1"), _ => ("form A", "form B") };
        // Other forms aren't merged
        if (on == "form") Do(() => LexEntry("A").LexemeFormOA.Form.VernacularDefaultWritingSystem = TsStringUtils.MakeString("B", Cache.DefaultVernWs));
        Set(from, merged, fromFile);
        Set(into, kept, fromFile);
        var remaining = Object(into);
        await Import();
        if (deletedBeforeTheMerge) DeleteItem();
        await MergeInLite("A", "B", ("a1", "b1"));
        if (!deletedBeforeTheMerge) DeleteItem();

        (await SyncTwice()).Should().Be("B(b1:eb:ea)");

        // It would throw if the id were still there
        var item = Cache.DomainDataByFlid.get_ObjectProp(remaining.Hvo, Field(remaining));
        (item == 0 ? "none" : Cache.ServiceLocator.GetObject(item).Guid == _good ? "good" : "?").Should().Be(merged == "good" || kept == "good" ? "good" : "none");
    }

    /// <summary>The sync itself deletes the item, before it repeats the merge</summary>
    [Theory]
    [InlineData("a1")]
    [InlineData("b1")]
    public async Task AnItemThatIsDeletedInLite_DoesntStopAMerge(string sense)
    {
        _gone = Guid.NewGuid();
        await FwData.CreatePartOfSpeech(new PartOfSpeech { Id = _gone, Name = { ["en"] = "part of speech" } });
        Set(sense, "gone", fromFile: false);
        await Import();
        await Crdt.DeletePartOfSpeech(_gone);
        await MergeInLite("A", "B", ("a1", "b1"));

        (await SyncTwice()).Should().Be("B(b1:eb:ea)");
    }

    [Fact]
    public async Task SuchAMerge_CanBeUndoneInLite()
    {
        foreach (var name in new[] { "A", "a1", "B", "b1" }) Set(name, "gone");
        await Import();
        DeleteItem();
        await MergeInLite("A", "B", ("a1", "b1"));
        (await SyncTwice()).Should().Be("B(b1:eb:ea)");

        await Crdt.UndoMergeEntries(Id("A"));

        (await SyncTwice()).Should().Be("A(a1:ea) B(b1:eb)");
    }

    /// <summary>These don't read the field</summary>
    [Fact]
    public async Task EditsMovesAndDeletes_AreSynced()
    {
        foreach (var name in new[] { "A", "a1", "ea", "form A", "B", "b1", "eb" }) Set(name, "gone");
        await Import();
        DeleteItem();

        await Edit(Crdt, "A", entry =>
        {
            entry.LexemeForm["en"] = "edited";
            entry.Senses[0].Gloss["en"] = "edited";
            entry.Senses[0].ExampleSentences[0].Sentence["en"] = new RichString("edited", "en");
        });
        (await SyncTwice()).Should().Be("A(a1:ea) B(b1:eb)");
        await Crdt.MoveSense(Id("B"), Id("a1"), new(Id("b1"), null), MoveKind.Reparent);
        (await SyncTwice()).Should().Be("A() B(b1:eb a1:ea)");
        await Crdt.MoveExampleSentence(Id("B"), Id("b1"), Id("ea"), new(Id("eb"), null), MoveKind.Reparent);
        (await SyncTwice()).Should().Be("A() B(b1:eb:ea a1)");
        await Crdt.DeleteExampleSentence(Id("B"), Id("b1"), Id("eb"));
        await Crdt.DeleteSense(Id("B"), Id("a1"));
        await Crdt.DeleteEntry(Id("A"));
        (await SyncTwice()).Should().Be("B(b1:ea)");
    }
}
