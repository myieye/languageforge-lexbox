using System.Xml.Linq;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.MiniLcmTests;
using FwLiteProjectSync.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// The same as <see cref="MergeWithDeletedListItemTests"/>, but with a project that is saved and opened again, so nothing has read the fields or loaded the items.
/// Each word has a sense, a headword and an allomorph, and each of those has a field for one item and one for several.
/// </summary>
[Trait("Category", "Integration")]
public class MergeWithDeletedListItemInFileTests : IAsyncLifetime
{
    private static readonly Dictionary<string, CellarPropertyType> _fields = new()
    {
        ["One"] = CellarPropertyType.ReferenceAtomic,
        ["Several"] = CellarPropertyType.ReferenceCollection,
    };
    private readonly SyncFixture _fixture = SyncFixture.Create("leftover-" + Guid.NewGuid().ToString("N")[..8], "MergeWithDeletedListItemInFile", mockFwProjectLoader: false);
    private readonly Dictionary<string, Guid> _items = [];
    private readonly Dictionary<string, Guid> _words = [];
    private FwDataMiniLcmApi _fwData = null!;
    private LcmCache Cache => _fwData.Cache;

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        _fwData = _fixture.FwDataApi;
        _fwData.Do(() =>
        {
            var list = Get<ICmPossibilityListFactory>().CreateUnowned("Items", Cache.DefaultAnalWs);
            foreach (var name in new[] { "gone", "good", "other" }) _items[name] = Get<ICmPossibilityFactory>().Create(Guid.NewGuid(), list).Guid;
            foreach (var classId in new[] { LexEntryTags.kClassId, LexSenseTags.kClassId, MoFormTags.kClassId })
            {
                foreach (var (name, type) in _fields)
                {
                    new FieldDescription(Cache) { Class = classId, Name = name, Userlabel = name, HelpString = "", Type = type, DstCls = CmPossibilityTags.kClassId, ListRootId = list.Guid }.UpdateCustomField();
                }
            }
        });
    }

    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    private T Get<T>() where T : class => Cache.ServiceLocator.GetInstance<T>();

    private ILexEntry Word(string name) => _fwData.EntriesRepository.GetObject(_words[name]);

    private static ICmObject[] Parts(ILexEntry word) => [word, word.SensesOS[0], word.LexemeFormOA, word.AlternateFormsOS[0]];

    private async Task Create(string name, string? one, params string[] several)
    {
        var entry = await _fwData.CreateEntry(new() { LexemeForm = { { "en", name } }, Senses = [new Sense { Gloss = { { "en", name } } }] });
        _words[name] = entry.Id;
        _fwData.Do(() =>
        {
            var word = Word(name);
            // Merged with the one of the other word
            word.AlternateFormsOS.Add(Get<IMoStemAllomorphFactory>().Create());
            word.AlternateFormsOS[0].Form.VernacularDefaultWritingSystem = TsStringUtils.MakeString("allomorph", Cache.DefaultVernWs);
            word.AlternateFormsOS[0].MorphTypeRA = word.LexemeFormOA.MorphTypeRA;
            word.LexemeFormOA.Form.VernacularDefaultWritingSystem = TsStringUtils.MakeString(name is "A" or "B" ? "headword" : name, Cache.DefaultVernWs);
            foreach (var part in Parts(word))
            {
                if (one is not null) Cache.DomainDataByFlid.SetObjProp(part.Hvo, Field(part, "One"), Hvo(one));
                Cache.DomainDataByFlid.Replace(part.Hvo, Field(part, "Several"), 0, 0, [.. several.Select(Hvo)], several.Length);
            }
        });

        int Hvo(string item) => Cache.ServiceLocator.GetObject(_items[item]).Hvo;
    }

    private int Field(ICmObject part, string name) => Cache.MetaDataCacheAccessor.GetFieldId2(part.ClassID, name, true);

    private async Task SaveAndOpenAgain()
    {
        _fwData.Save();
        var factory = _fixture.Services.GetRequiredService<FwDataFactory>();
        await factory.CloseProjectAsync(_fwData.Project);
        _fwData = factory.GetFwDataMiniLcmApi(_fwData.Project, false);
    }

    private async Task DeleteItemAndOpenAgain()
    {
        await SaveAndOpenAgain();
        _fwData.Do(() => Cache.DomainDataByFlid.DeleteObj(Cache.ServiceLocator.GetObject(_items["gone"]).Hvo));
        await SaveAndOpenAgain();
    }

    private Dictionary<string, string> File() => XDocument.Load(_fwData.Project.FilePath).Root!.Elements("rt").ToDictionary(e => e.Attribute("guid")!.Value, e => e.ToString());

    private async Task Merge(string source, string into)
    {
        var (from, to) = ((await _fwData.GetEntry(_words[source]))!, (await _fwData.GetEntry(_words[into]))!);
        await _fwData.MergeEntries(from, to, to, new Dictionary<Guid, Guid> { [from.Senses[0].Id] = to.Senses[0].Id });
    }

    /// <summary>The names of the items in each field, as saved</summary>
    private string[] Saved(ICmObject part)
    {
        var fields = XElement.Parse(File()[part.Guid.ToString()]).Elements("Custom").ToDictionary(e => e.Attribute("name")!.Value,
            e => string.Join(' ', e.Elements("objsur").Select(o => _items.Single(i => i.Value.ToString() == o.Attribute("guid")!.Value).Key)));
        return [.. _fields.Keys.Select(name => fields.GetValueOrDefault(name, ""))];
    }

    [Theory]
    [InlineData("gone", null, "")]
    [InlineData("good", "gone", "good")]
    [InlineData("gone", "good", "good")]
    [InlineData("good", "other", "other")]
    public async Task OnlyTheDeletedItemIsLost(string? merged, string? kept, string expected)
    {
        await Create("A", merged, "gone", "good");
        await Create("B", kept, "other", "gone");
        await Create("untouched", "gone", "gone", "good");
        await DeleteItemAndOpenAgain();
        var before = File();
        if (merged == "gone") before[_words["A"].ToString()].Should().Contain(_items["gone"].ToString(), "otherwise this tests nothing");
        var untouched = Parts(Word("untouched")).Select(p => p.Guid.ToString()).ToArray();

        await Merge("A", "B");
        await SaveAndOpenAgain();

        Word("B").AlternateFormsOS.Should().ContainSingle();
        foreach (var part in Parts(Word("B")))
        {
            var saved = Saved(part);
            saved[0].Should().Be(expected, part.ClassName);
            saved[1].Split(' ').Should().BeEquivalentTo("good", "other");
        }
        var after = File();
        foreach (var id in untouched) after[id].Should().Be(before[id]);
    }

    [Fact]
    public async Task ARefusedMerge_ChangesNothingInTheFile()
    {
        await Create("A", "gone", "good");
        await Create("B", "good", "other");
        await Create("C", "good");
        // MergeObject throws for this kind of field
        _fwData.Do(() =>
        {
            var field = Get<IFwMetaDataCacheManaged>().AddCustomField("LexEntry", "Refused", CellarPropertyType.OwningAtomic, LexPronunciationTags.kClassId);
            foreach (var name in new[] { "A", "C" }) Cache.DomainDataByFlid.MakeNewObject(LexPronunciationTags.kClassId, Word(name).Hvo, field, -2);
        });
        await DeleteItemAndOpenAgain();
        var before = File();

        foreach (var name in new[] { "A", "C" })
        {
            var merge = () => Merge(name, "B");
            await merge.Should().ThrowAsync<Exception>();
        }
        await SaveAndOpenAgain();

        var after = File();
        after.Keys.Should().BeEquivalentTo(before.Keys);
        foreach (var (id, text) in before) after[id].Should().Be(text);
    }
}
