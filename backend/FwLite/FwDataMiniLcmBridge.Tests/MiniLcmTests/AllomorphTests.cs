using System.Text.Json;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests.MiniLcmTests;

[Collection(ProjectLoaderFixture.Name)]
public class AllomorphTests(ProjectLoaderFixture fixture) : MiniLcmTestBase
{
    private FwDataMiniLcmApi FwApi => (FwDataMiniLcmApi)BaseApi;
    private LcmCache Cache => FwApi.Cache;

    protected override Task<IMiniLcmApi> NewApi()
    {
        return Task.FromResult<IMiniLcmApi>(fixture.NewProjectApi("allomorph-test", "en", "en"));
    }

    private void Edit(Action action)
    {
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("test", "undo test", Cache.ServiceLocator.ActionHandler, action);
    }

    private async Task<ILexEntry> NewEntry(string lexemeForm, MorphTypeKind morphType = MorphTypeKind.Stem)
    {
        var entry = await Api.CreateEntry(new Entry { LexemeForm = { { "en", lexemeForm } }, MorphType = morphType });
        return FwApi.EntriesRepository.GetObject(entry.Id);
    }

    private T Service<T>() => Cache.ServiceLocator.GetInstance<T>();

    private IMoForm AddAllomorph(ILexEntry entry, string? form, MorphTypeKind morphType, Func<IMoForm> create)
    {
        IMoForm allomorph = null!;
        Edit(() =>
        {
            allomorph = create();
            entry.AlternateFormsOS.Add(allomorph);
            allomorph.MorphTypeRA = MorphType(morphType);
            if (form is not null) allomorph.Form.set_String(Cache.DefaultVernWs, form);
        });
        return allomorph;
    }

    private IMoForm AddStem(ILexEntry entry, string? form, MorphTypeKind morphType = MorphTypeKind.Stem) =>
        AddAllomorph(entry, form, morphType, () => Service<IMoStemAllomorphFactory>().Create());

    private IMoForm AddAffix(ILexEntry entry, string? form, MorphTypeKind morphType) =>
        AddAllomorph(entry, form, morphType, () => Service<IMoAffixAllomorphFactory>().Create());

    private IMoForm AddAffixProcess(ILexEntry entry) =>
        AddAllomorph(entry, null, MorphTypeKind.Suffix, () => Service<IMoAffixProcessFactory>().Create());

    private IMoMorphType MorphType(MorphTypeKind kind) =>
        Service<IMoMorphTypeRepository>().GetObject(LcmHelpers.ToLcmMorphTypeId(kind)!.Value);

    private IPhEnvironment NewEnvironment(string? text)
    {
        IPhEnvironment environment = null!;
        Edit(() =>
        {
            environment = Service<IPhEnvironmentFactory>().Create();
            Cache.LangProject.PhonologicalDataOA.EnvironmentsOS.Add(environment);
            if (text is not null) environment.StringRepresentation = TsStringUtils.MakeString(text, Cache.DefaultVernWs);
        });
        return environment;
    }

    /// <summary>The steps of "Swap Lexeme Form with Allomorph" in FieldWorks.</summary>
    private void SwapWithLexemeForm(ILexEntry entry, IMoForm allomorph)
    {
        Edit(() =>
        {
            entry.AlternateFormsOS.Insert(allomorph.IndexInOwner, entry.LexemeFormOA);
            entry.LexemeFormOA = allomorph;
        });
    }

    private Task<Allomorph[]> Read(ILexEntry entry) => Api.GetAllomorphs(entry.Guid).ToArrayAsync().AsTask();

    private static string[] Forms(Allomorph[] allomorphs) => [.. allomorphs.Select(a => a.Form["en"])];

    [Fact]
    public async Task ReadsEveryField()
    {
        var entry = await NewEntry("in", MorphTypeKind.Prefix);
        var labial = NewEnvironment("/ _ [Labial]");
        var liquid = NewEnvironment("/ _ l");
        var allomorph = (IMoAffixAllomorph)AddAffix(entry, "im", MorphTypeKind.Prefix);
        Edit(() =>
        {
            allomorph.Form.set_String(Cache.WritingSystemFactory.GetWsFromStr("es"), "in");
            allomorph.IsAbstract = true;
            labial.Name.set_String(Cache.DefaultAnalWs, "before a labial");
            allomorph.PhoneEnvRC.Add(labial);
            allomorph.PhoneEnvRC.Add(liquid);
        });

        var actual = await Read(entry);

        actual.Should().BeEquivalentTo(
        [
            new Allomorph
            {
                Id = entry.LexemeFormOA.Guid,
                EntryId = entry.Guid,
                IsLexemeForm = true,
                Form = { { "en", "in" } },
                MorphType = MorphTypeKind.Prefix,
                Kind = AllomorphKind.Affix,
            },
            new Allomorph
            {
                Id = allomorph.Guid,
                EntryId = entry.Guid,
                Form = { { "en", "im" }, { "es", "in" } },
                MorphType = MorphTypeKind.Prefix,
                Kind = AllomorphKind.Affix,
                IsAbstract = true,
                Environments = 
                [
                    new() { Id = labial.Guid, Text = "/ _ [Labial]", Name = { { "en", "before a labial" } } },
                    new() { Id = liquid.Guid, Text = "/ _ l" },
                ],
            },
        ]);
    }

    [Fact]
    public async Task AnInfixHasItsPositionsAmongItsEnvironments()
    {
        var entry = await NewEntry("um", MorphTypeKind.Infix);
        var position = NewEnvironment("/ [C] _");
        var environment = NewEnvironment("/ _ [V]");
        var infix = (IMoAffixAllomorph)AddAffix(entry, "im", MorphTypeKind.Infix);
        Edit(() =>
        {
            infix.PhoneEnvRC.Add(environment);
            infix.PositionRS.Add(position);
            infix.PositionRS.Add(environment); // FieldWorks allows the same one in both, and twice
            infix.PositionRS.Add(position);
        });

        (await Read(entry))[1].Environments.Select(env => env.Text).Should().BeEquivalentTo("/ _ [V]", "/ [C] _");
    }

    [Fact]
    public async Task NoSuchEntry()
    {
        (await Api.GetAllomorphs(Guid.NewGuid()).ToArrayAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task ListsTheLexemeFormFirstAndThenFieldWorksOrder()
    {
        var entry = await NewEntry("m");
        AddStem(entry, "z");
        AddStem(entry, "a");
        var last = AddStem(entry, "k");
        Forms(await Read(entry)).Should().Equal("m", "z", "a", "k");

        Edit(() => entry.AlternateFormsOS.Insert(0, last));

        Forms(await Read(entry)).Should().Equal("m", "k", "z", "a");
    }

    [Fact]
    public async Task ListsFormsWithoutTextOrWithTheSameText()
    {
        var entry = await NewEntry("word");
        AddStem(entry, null);
        AddStem(entry, "word");
        AddStem(entry, "word");

        var allomorphs = await Read(entry);

        allomorphs.Should().HaveCount(4);
        allomorphs[1].Form.Values.Should().BeEmpty();
        allomorphs[1].Kind.Should().Be(AllomorphKind.Stem);
    }

    [Fact]
    public async Task ListsAnAffixProcess()
    {
        var entry = await NewEntry("ed", MorphTypeKind.Suffix);
        AddAffixProcess(entry);

        var process = (await Read(entry))[1];

        process.Kind.Should().Be(AllomorphKind.AffixProcess);
        process.MorphType.Should().Be(MorphTypeKind.Suffix);
        process.Form.Values.Should().BeEmpty();
        process.Environments.Should().BeEmpty();
    }

    [Fact]
    public async Task ListsBothHalvesOfACircumfix()
    {
        var entry = await NewEntry("ge...t", MorphTypeKind.Circumfix);
        AddAffix(entry, "ge", MorphTypeKind.Prefix);
        AddAffix(entry, "t", MorphTypeKind.Suffix);

        var allomorphs = await Read(entry);

        allomorphs.Select(a => a.MorphType).Should().Equal(MorphTypeKind.Circumfix, MorphTypeKind.Prefix, MorphTypeKind.Suffix);
        Forms(allomorphs)[1..].Should().Equal("ge", "t");
    }

    [Fact]
    public async Task EachFormHasItsOwnMorphType()
    {
        var entry = await NewEntry("word", MorphTypeKind.Root);
        AddStem(entry, "bound", MorphTypeKind.BoundRoot);
        AddAffix(entry, "suffix", MorphTypeKind.Suffix);
        var untyped = AddStem(entry, "untyped");
        Edit(() => untyped.MorphTypeRA = null);

        var allomorphs = await Read(entry);

        allomorphs.Select(a => a.MorphType).Should()
            .Equal(MorphTypeKind.Root, MorphTypeKind.BoundRoot, MorphTypeKind.Suffix, MorphTypeKind.Unknown);
        allomorphs.Select(a => a.Kind).Should()
            .Equal(AllomorphKind.Stem, AllomorphKind.Stem, AllomorphKind.Affix, AllomorphKind.Stem);
    }

    [Fact]
    public async Task EntryWithoutALexemeForm()
    {
        var entry = await NewEntry("word");
        AddStem(entry, "first");
        AddStem(entry, "second");
        Edit(() => entry.LexemeFormOA = null);

        var allomorphs = await Read(entry);

        Forms(allomorphs).Should().Equal("first", "second");
        allomorphs.Should().NotContain(a => a.IsLexemeForm);

        Edit(() => entry.AlternateFormsOS.Clear());
        (await Read(entry)).Should().BeEmpty();
    }

    [Fact]
    public async Task EnvironmentWithoutText()
    {
        var entry = await NewEntry("word");
        var environment = NewEnvironment(null);
        var allomorph = (IMoStemAllomorph)AddStem(entry, "form");
        Edit(() => allomorph.PhoneEnvRC.Add(environment));

        (await Read(entry))[1].Environments.Should().ContainSingle().Which.Should().BeEquivalentTo(new AllomorphEnvironment { Id = environment.Guid });
    }

    [Fact]
    public async Task SwapWithTheLexemeForm_KeepsTheIds()
    {
        var entry = await NewEntry("old");
        AddStem(entry, "first");
        var swapped = AddStem(entry, "new");
        AddStem(entry, "last");
        var before = await Read(entry);

        SwapWithLexemeForm(entry, swapped);

        var after = await Read(entry);
        Forms(after).Should().Equal("new", "first", "old", "last");
        after.Select(a => a.Id).Should().Equal(before[2].Id, before[1].Id, before[0].Id, before[3].Id);
        after.Select(a => a.IsLexemeForm).Should().Equal(true, false, false, false);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChangeFromStemToAffix_GivesTheFormANewId(bool lexemeForm)
    {
        var entry = await NewEntry("word");
        var environment = NewEnvironment("/ _ a");
        AddStem(entry, "first");
        var second = (IMoStemAllomorph)AddStem(entry, "second");
        AddStem(entry, "last");
        Edit(() => second.PhoneEnvRC.Add(environment));
        var before = await Read(entry);
        var index = lexemeForm ? 0 : 2;
        var old = lexemeForm ? entry.LexemeFormOA : second;

        Edit(() =>
        {
            var affix = Service<IMoAffixAllomorphFactory>().Create();
            entry.ReplaceMoForm(old, affix);
            affix.MorphTypeRA = MorphType(MorphTypeKind.Suffix);
        });

        var after = await Read(entry);
        Forms(after).Should().Equal("word", "first", "second", "last");
        after[index].Id.Should().NotBe(before[index].Id);
        after[index].Kind.Should().Be(AllomorphKind.Affix);
        after[index].MorphType.Should().Be(MorphTypeKind.Suffix);
        after[2].Environments.Should().ContainSingle().And.BeEquivalentTo(before[2].Environments);
        after.Where((_, i) => i != index).Should().BeEquivalentTo(before.Where((_, i) => i != index));
    }

    [Theory]
    [InlineData("im")]
    [InlineData("im-")] // as the list shows it
    [InlineData("IM")]
    [InlineData("ı́m")]
    public async Task SearchFindsAWordByItsAllomorphs(string query)
    {
        var entry = await NewEntry("in", MorphTypeKind.Prefix);
        AddAffix(entry, "il", MorphTypeKind.Prefix);
        AddAffix(entry, query == "ı́m" ? "ı́m" : "im", MorphTypeKind.Prefix);
        var other = await NewEntry("in", MorphTypeKind.Prefix);
        AddAffix(other, null, MorphTypeKind.Prefix);
        AddAffixProcess(other);

        (await Api.SearchEntries(query).ToArrayAsync()).Should().ContainSingle().Which.Id.Should().Be(entry.Guid);
        (await Api.CountEntries(query)).Should().Be(1);
        (await Api.GetEntryIndex(entry.Guid, query)).Should().Be(0);
    }

    [Fact]
    public async Task SearchPutsAWordThatIsTheQueryBeforeOneThatHasItAsAnAllomorph()
    {
        var withAllomorph = await NewEntry("go");
        AddStem(withAllomorph, "went");
        var word = await NewEntry("went");

        var found = await Api.SearchEntries("went", new QueryOptions(new SortOptions(SortField.SearchRelevance))).ToArrayAsync();

        found.Select(e => e.Id).Should().Equal(word.Guid, withAllomorph.Guid);
    }

    [Fact]
    public async Task SearchDoesNotLookAtTheRecordingOfAnAllomorph()
    {
        await Api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = "en-Zxxx-x-audio", Name = "audio", Abbreviation = "audio", Font = "Arial", Type = WritingSystemType.Vernacular });
        var allomorph = AddStem(await NewEntry("go"), null);
        Edit(() => allomorph.Form.set_String(Cache.WritingSystemFactory.GetWsFromStr("en-Zxxx-x-audio"), "went.wav"));

        (await Api.SearchEntries("went").ToArrayAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task SavingAnEntryLeavesItsAllomorphsUntouched()
    {
        var entry = await NewEntry("word");
        var environment = NewEnvironment("/ _ a");
        var allomorph = (IMoStemAllomorph)AddStem(entry, "form", MorphTypeKind.BoundStem);
        AddStem(entry, null);
        AddAffixProcess(entry);
        Edit(() => allomorph.PhoneEnvRC.Add(environment));
        var allomorphs = await Read(entry);
        var before = (await Api.GetEntry(entry.Guid))!;
        var after = before.Copy();
        after.LexemeForm["en"] = "edited";
        after.CitationForm["en"] = "citation";
        after.MorphType = MorphTypeKind.Phrase;
        after.Senses.Add(new Sense { Id = Guid.NewGuid(), Gloss = { { "en", "gloss" } } });

        await Api.UpdateEntry(before, after);

        var saved = await Read(entry);
        saved[0].Form["en"].Should().Be("edited");
        saved[0].Id.Should().Be(allomorphs[0].Id);
        saved[1..].Should().BeEquivalentTo(allomorphs[1..], options => options.WithStrictOrdering());
    }

    [Fact]
    public async Task AnEntryDoesNotHoldItsAllomorphs()
    {
        var entry = await NewEntry("word");
        AddStem(entry, "alternate");

        var json = JsonSerializer.Serialize(await Api.GetEntry(entry.Guid));

        json.Should().Contain("word").And.NotContain("alternate");
    }
}
