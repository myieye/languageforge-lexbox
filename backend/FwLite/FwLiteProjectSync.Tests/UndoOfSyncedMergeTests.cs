using FwDataMiniLcmBridge.Tests.MiniLcmTests;
using FwLiteProjectSync.Tests.Fixtures;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Application;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// A(a1) is merged into B(b1) in FW Lite, the meanings are combined, FieldWorks gets that, and then it is undone.
/// Compares every field that liblcm knows, so that nothing but what the app warns about can be lost without anyone noticing.
/// </summary>
[Trait("Category", "Integration")]
public class UndoOfSyncedMergeTests(SyncFixture fixture) : MergeSyncTestsBase(fixture)
{
    private static readonly CellarPropertyType[] Texts = [CellarPropertyType.String, CellarPropertyType.MultiUnicode, CellarPropertyType.MultiString];
    private static readonly CellarPropertyType[] OneValue = [CellarPropertyType.Integer, CellarPropertyType.GenDate, CellarPropertyType.ReferenceAtomic];
    private const CellarPropertyType Items = CellarPropertyType.ReferenceCollection, Paragraphs = CellarPropertyType.OwningAtomic;

    private ICmPossibilityList _list = null!;

    private LcmCache Cache => FwData.Cache;
    private IFwMetaDataCacheManaged MetaData => Create<IFwMetaDataCacheManaged>();
    private ISilDataAccessManaged Data => Create<ISilDataAccessManaged>();

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        CreateCustomFields(Texts);
        FwData.Do(() => _list = Create<ICmPossibilityListFactory>().CreateUnowned("Items", Cache.DefaultAnalWs));
        foreach (var classId in new[] { LexEntryTags.kClassId, LexSenseTags.kClassId })
        foreach (var type in OneValue.Append(Items).Append(Paragraphs))
        {
            if (MetaData.FieldExists(classId, type.ToString(), false)) continue;
            FwData.Do(new FieldDescription(Cache)
            {
                Class = classId, Name = type.ToString(), Userlabel = type.ToString(), HelpString = "", Type = type,
                DstCls = type == Paragraphs ? StTextTags.kClassId : type is CellarPropertyType.ReferenceAtomic or Items ? CmPossibilityTags.kClassId : 0,
                ListRootId = type is CellarPropertyType.ReferenceAtomic or Items ? _list.Guid : Guid.Empty
            }.UpdateCustomField);
        }
        await CreateEntry(FwData, "A", Sense("a1", "ea"));
        await CreateEntry(FwData, "B", Sense("b1", "eb"));
        await CreateEntry(FwData, "C", Sense("c1", "ec"));
    }

    /// <summary>Everything the two words can have. The number tells the values of the two apart.</summary>
    private void Fill(string entry, string sense, int number)
    {
        var ws = Cache.DefaultAnalWs;
        foreach (var obj in new ICmObject[] { LexEntry(entry), LexSense(sense) }) FwData.Do(() =>
        {
            int Flid(CellarPropertyType type) => MetaData.GetFieldId2(obj.ClassID, type.ToString(), true);
            ITsString Text(string text) => TsStringUtils.MakeString($"{text} of {number}", ws);
            Data.SetInt(obj.Hvo, Flid(CellarPropertyType.Integer), number);
            Data.SetGenDate(obj.Hvo, Flid(CellarPropertyType.GenDate), new GenDate(GenDate.PrecisionType.Exact, 1, 1, 1900 + number, true));
            Data.SetObjProp(obj.Hvo, Flid(CellarPropertyType.ReferenceAtomic), Item());
            Data.Replace(obj.Hvo, Flid(Items), 0, 0, [Item()], 1);
            Data.SetString(obj.Hvo, Flid(CellarPropertyType.String), Text("string"));
            Data.SetMultiStringAlt(obj.Hvo, Flid(CellarPropertyType.MultiUnicode), ws, Text("unicode"));
            Data.SetMultiStringAlt(obj.Hvo, Flid(CellarPropertyType.MultiString), ws, Text("multistring"));
            var paragraphs = (IStText)Cache.ServiceLocator.GetObject(Data.MakeNewObject(StTextTags.kClassId, obj.Hvo, Flid(Paragraphs), -2));
            paragraphs.AddNewTextPara(null).Contents = Text("paragraph");

            int Item()
            {
                return Create<ICmPossibilityFactory>().Create(Guid.NewGuid(), _list).Hvo;
            }
        });
        FwData.Do(() =>
        {
            var (e, s) = (LexEntry(entry), LexSense(sense));
            foreach (var text in new IMultiStringAccessor[] { e.Bibliography, e.Restrictions, e.SummaryDefinition, e.Comment, e.LiteralMeaning,
                s.AnthroNote, s.Bibliography, s.DiscourseNote, s.EncyclopedicInfo, s.GeneralNote, s.GrammarNote, s.PhonologyNote, s.Restrictions, s.SemanticsNote, s.SocioLinguisticsNote })
            {
                text.set_String(ws, TsStringUtils.MakeString($"text of {number}", ws));
            }
            s.Source = TsStringUtils.MakeString($"source of {number}", ws);
            s.ScientificName = TsStringUtils.MakeString($"name of {number}", ws);
            s.StatusRA = NewItem(Cache.LangProject.StatusOA ??= NewList());
            s.SenseTypeRA = NewItem(Cache.LangProject.LexDbOA.SenseTypesOA ??= NewList());
            s.UsageTypesRC.Add(NewItem(Cache.LangProject.LexDbOA.UsageTypesOA ??= NewList()));
            s.DomainTypesRC.Add(NewItem(Cache.LangProject.LexDbOA.DomainTypesOA ??= NewList()));
            s.AnthroCodesRC.Add(NewAnthroItem());
            e.PronunciationsOS.Add(Create<ILexPronunciationFactory>().Create());
            e.EtymologyOS.Add(Create<ILexEtymologyFactory>().Create());
            s.ExtendedNoteOS.Add(Create<ILexExtendedNoteFactory>().Create());

            ICmPossibilityList NewList() => Create<ICmPossibilityListFactory>().Create();
            ICmPossibility NewItem(ICmPossibilityList list)
            {
                var item = Create<ICmPossibilityFactory>().Create();
                list.PossibilitiesOS.Add(item);
                return item;
            }
            ICmAnthroItem NewAnthroItem()
            {
                var item = Create<ICmAnthroItemFactory>().Create();
                (Cache.LangProject.AnthroListOA ??= NewList()).PossibilitiesOS.Add(item);
                return item;
            }
        });
    }

    /// <summary>The field and each value in it</summary>
    private HashSet<(string Field, string Value)> Values(ICmObject obj)
    {
        var values = new HashSet<(string, string)>();
        foreach (var flid in MetaData.GetFields(obj.ClassID, true, (int)CellarPropertyTypeFilter.All))
        {
            var (name, type) = (MetaData.GetFieldName(flid), (CellarPropertyType)MetaData.GetFieldType(flid));
            // The form becomes an allomorph, and the grammatical info follows the part of speech
            if (MetaData.get_IsVirtual(flid) || name is "DateModified" or "DateCreated" or "HomographNumber" or "LexemeForm" or "MorphoSyntaxAnalyses" or "MorphoSyntaxAnalysis") continue;
            switch (type)
            {
                case CellarPropertyType.Integer: Add(Data.get_IntProp(obj.Hvo, flid) is var number and not 0 ? number.ToString() : null); break;
                case CellarPropertyType.Boolean: Add(Data.get_BooleanProp(obj.Hvo, flid) ? "yes" : null); break;
                case CellarPropertyType.GenDate: Add(Data.get_GenDateProp(obj.Hvo, flid) is { IsEmpty: false } d ? d.ToString() : null); break;
                case CellarPropertyType.String: Add(Data.get_StringProp(obj.Hvo, flid)?.Text); break;
                case CellarPropertyType.MultiString or CellarPropertyType.MultiUnicode:
                    var texts = Data.get_MultiStringProp(obj.Hvo, flid);
                    for (var i = 0; i < texts.StringCount; i++) Add(texts.GetStringFromIndex(i, out _).Text);
                    break;
                case CellarPropertyType.OwningAtomic or CellarPropertyType.ReferenceAtomic:
                    if (Data.get_ObjectProp(obj.Hvo, flid) is var hvo and not 0) AddObject(hvo);
                    break;
                case CellarPropertyType.OwningCollection or CellarPropertyType.OwningSequence or CellarPropertyType.ReferenceCollection or CellarPropertyType.ReferenceSequence:
                    foreach (var item in Data.VecProp(obj.Hvo, flid)) AddObject(item);
                    break;
            }

            void Add(string? value)
            {
                if (!string.IsNullOrEmpty(value)) values.Add((name, value));
            }
            void AddObject(int hvo)
            {
                var item = Cache.ServiceLocator.GetObject(hvo);
                if (item is IStText text) foreach (var paragraph in text.ParagraphsOS) Add(((IStTxtPara)paragraph).Contents.Text);
                else Add(item.Guid.ToString());
            }
        }
        return values;
    }

    /// <summary>What A or a1 had, and what none of the two has any more</summary>
    private static string[] Lost(HashSet<(string Field, string Value)> before, params HashSet<(string Field, string Value)>[] after) =>
        [.. before.Where(v => !after.Any(a => a.Any(other => other.Field == v.Field && other.Value.Contains(v.Value)))).Select(v => v.Field).Distinct().Order()];

    /// <summary>The note beside the undo names these: there is room for one value, and FW Lite doesn't know the field</summary>
    private static readonly string[] OneValueOfEntry = [.. OneValue.Select(type => type.ToString()).Order()];
    private static readonly string[] OneValueOfSense = [.. OneValueOfEntry, "SenseType", "Status"];

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public async Task OnlyAFieldWithOneValueIsLost_AndOnlyIfBothHadOne(bool bothHadValues, bool combined)
    {
        Fill("A", "a1", 1);
        if (bothHadValues) Fill("B", "b1", 2);
        await AddPicture(FwData, "a1", "p");
        await AddPicture(FwData, "b1", "q");
        await VariantLink(FwData, "C", "A", "a1", "a comment");
        await Import();
        await Comment("A", "tA");
        await Comment("a1", "ta1");
        var (shown, a, a1, b, b1) = (await ShouldBeInSync(), Values(LexEntry("A")), Values(LexSense("a1")), Values(LexEntry("B")), Values(LexSense("b1")));
        a.Count.Should().BeGreaterThan(12);
        a1.Count.Should().BeGreaterThan(22);

        await MergeInLite("A", "B", combined ? [("a1", "b1")] : []);
        await SyncTwice();
        await Crdt.UndoMergeEntries(Id("A"));

        (await SyncTwice()).Should().Be(shown);
        var (nowA, nowB, nowA1, nowB1) = (Values(LexEntry("A")), Values(LexEntry("B")), Values(LexSense("a1")), Values(LexSense("b1")));
        Lost(a, nowA, nowB).Should().Equal(bothHadValues ? OneValueOfEntry : []);
        Lost(a1, nowA1, nowB1).Should().Equal(bothHadValues && combined ? OneValueOfSense : []);
        Lost(b, nowB).Should().BeEmpty();
        Lost(b1, nowB1).Should().BeEmpty();
        (await SubjectOf("tA")).Should().Be("A");
        (await SubjectOf("ta1")).Should().Be("a1");
        (await Entry(FwData, "C")).VariantOf.Single().Comment["en"].GetPlainText().Should().Be("a comment");
    }
}
