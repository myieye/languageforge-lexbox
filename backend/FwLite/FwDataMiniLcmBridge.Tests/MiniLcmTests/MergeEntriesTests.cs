using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Media;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Application;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.Text;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests.MiniLcmTests;

[Collection(ProjectLoaderFixture.Name)]
public class MergeEntriesTests(ProjectLoaderFixture fixture) : MergeEntriesTestsBase
{
    protected override Task<IMiniLcmApi> NewApi()
    {
        return Task.FromResult<IMiniLcmApi>(fixture.NewProjectApi("merge-entries-test", "en", "en"));
    }

    private FwDataMiniLcmApi FwDataApi => (FwDataMiniLcmApi)BaseApi;
    private LcmCache Cache => FwDataApi.Cache;
    private ILexEntry Lex(Entry entry) => FwDataApi.EntriesRepository.GetObject(entry.Id);
    private ILexSense Lex(Sense sense) => FwDataApi.SenseRepository.GetObject(sense.Id);
    private static string FormOf(ILexEntry entry) => entry.LexemeFormOA.Form.VernacularDefaultWritingSystem.Text;
    private static string[] Allomorphs(ILexEntry entry) => [.. entry.AlternateFormsOS.Select(f => f.Form.VernacularDefaultWritingSystem.Text)];
    private T Create<T>() where T : class => Cache.ServiceLocator.GetInstance<T>();

    /// <summary>FieldWorks doesn't store it, but another window can still have the merged entry open</summary>
    [Fact]
    public async Task WhereAnEntryWent_IsKnownWhileTheProjectIsOpen()
    {
        var last = await CreateEntry("last");
        FwDataApi.GetMergedInto(Source.Id).Should().BeNull();

        await Merge();
        FwDataApi.GetMergedInto(Source.Id).Should().Be(Target.Id);
        FwDataApi.GetMergedInto(Target.Id).Should().BeNull();

        var target = (await Api.GetEntry(Target.Id))!;
        await Api.MergeEntries(target, last, last.Copy());
        FwDataApi.GetMergedInto(Source.Id).Should().Be(last.Id);
        FwDataApi.GetMergedInto(Target.Id).Should().Be(last.Id);

        await Api.DeleteEntry(last.Id);
        FwDataApi.GetMergedInto(Source.Id).Should().BeNull("nothing of it is left anywhere, so it can be added again");
    }

    /// <summary>
    /// Known failure, to be fixed where merging is built: MergeObject compares the grammatical info of both entries,
    /// and liblcm can't compare a derivation step, which LIFT imports can create, with what comes after it
    /// </summary>
    [Fact]
    public async Task MergingIntoAnEntryWithADerivationStep_StillFails()
    {
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("test", "undo test", Cache.ActionHandlerAccessor, () =>
        {
            var sense = Lex(Target.Senses[0]);
            var step = Create<IMoDerivStepMsaFactory>().Create();
            sense.Entry.MorphoSyntaxAnalysesOC.Add(step);
            sense.MorphoSyntaxAnalysisRA = step;
        });

        var merge = () => Merge();
        await merge.Should().ThrowAsync<NotImplementedException>().WithMessage("*EqualsMsa*");
    }

    /// <summary>From a window that doesn't know about the merge, e.g. because the project was closed since</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task AddingAMergedEntryAgain_TakesNothingFromTheOther(int combined)
    {
        var compound = await CreateEntry("compound");
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(compound, Source));
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(compound, Source, Source.Senses[1].Id));
        var picture = await Api.CreatePicture(Source.Id, Source.Senses[0].Id, new() { Id = Guid.NewGuid(), MediaUri = MediaUri.NotFound });
        await Reload();
        await Merge(null, [.. Source.Senses.Take(combined).Select(s => (s, Target.Senses[0]))]);
        var merged = await Api.GetEntry(Target.Id);

        var restored = await Api.CreateEntry(Source.Copy(), new CreateEntryOptions(LeaveOutExistingParts: true));

        (await Api.GetEntry(Target.Id)).Should().BeEquivalentTo(merged);
        // A combined sense is gone, so it comes back, but its examples and pictures are in the other one
        restored.Senses.Select(s => s.Id).Should().Equal(Source.Senses.Take(combined).Select(s => s.Id));
        restored.Senses.Should().OnlyContain(s => s.ExampleSentences.Count == 0 && s.Pictures.Count == 0);
        merged!.Senses.SelectMany(s => s.Pictures).Should().ContainSingle(p => p.Id == picture.Id);
        var links = (await Api.GetEntry(compound.Id))!.Components;
        links.Should().Contain(c => c.ComponentEntryId == Target.Id).And.Contain(c => c.ComponentEntryId == Source.Id && c.ComponentSenseId == null);
    }

    [Fact]
    public async Task MergedBothWays_AfterAddingTheFirstOneAgain()
    {
        await Merge();
        await Api.CreateEntry(new() { Id = Source.Id, LexemeForm = { { "en", "source" } } });
        FwDataApi.GetMergedInto(Source.Id).Should().BeNull();
        await Reload();
        await Api.MergeEntries(Target, Source, Source.Copy());

        FwDataApi.GetMergedInto(Target.Id).Should().Be(Source.Id);
        await Api.DeleteEntry(Source.Id);
        FwDataApi.GetMergedInto(Target.Id).Should().BeNull();
        FwDataApi.GetMergedInto(Source.Id).Should().BeNull();
    }

    /// <summary>What MiniLcm doesn't know is why this isn't a delete</summary>
    [Fact]
    public async Task WhatOnlyFieldWorksKnows_GoesAlong()
    {
        var other = await CreateEntry("other", Sense("o1"));
        FwDataApi.Do(() =>
        {
            var source = Lex(Source);
            var allomorph = Create<IMoStemAllomorphFactory>().Create();
            source.AlternateFormsOS.Add(allomorph);
            allomorph.Form.SetVernacularDefaultWritingSystem("allomorph");
            source.PronunciationsOS.Add(Create<ILexPronunciationFactory>().Create());
            source.EtymologyOS.Add(Create<ILexEtymologyFactory>().Create());
            Cache.LangProject.LexDbOA.ReferencesOA ??= Create<ICmPossibilityListFactory>().Create();
            var type = Create<ILexRefTypeFactory>().Create();
            Cache.LangProject.LexDbOA.ReferencesOA.PossibilitiesOS.Add(type);
            type.MappingType = (int)LexRefTypeTags.MappingTypes.kmtSensePair;
            var relation = Create<ILexReferenceFactory>().Create();
            type.MembersOC.Add(relation);
            relation.TargetsRS.Add(Lex(Source.Senses[0]));
            relation.TargetsRS.Add(Lex(other.Senses[0]));
        });

        await Merge(null, (Source.Senses[0], Target.Senses[0]));

        var target = Lex(Target);
        FormOf(target).Should().Be("target");
        Allomorphs(target).Should().BeEquivalentTo("source", "allomorph");
        target.PronunciationsOS.Should().ContainSingle();
        target.EtymologyOS.Should().ContainSingle();
        Lex(other.Senses[0]).LexSenseReferences.Single().TargetsRS.Should().BeEquivalentTo([Lex(Target.Senses[0]), Lex(other.Senses[0])]);
    }

    [Fact]
    public async Task ChoosingTheOtherHeadword_KeepsBothForms()
    {
        var form = Lex(Source).LexemeFormOA;

        await Merge(result => result.LexemeForm["en"] = "source");

        FormOf(Lex(Target)).Should().Be("source");
        Lex(Target).LexemeFormOA.Should().Be(form, "texts point to it");
        Allomorphs(Lex(Target)).Should().Equal("target");
    }

    /// <summary>The page for merging says which forms become an allomorph, and which texts are lost</summary>
    [Theory]
    [InlineData("target", "cible", "source", "but")]
    [InlineData("source", "but", "target", "cible")]
    [InlineData("target", "but", "source", "but")]
    [InlineData("source", "cible", "target", "cible")]
    public async Task TheOtherLexemeForm_IsAnAllomorphInAllItsWritingSystems(string english, string french, string otherEnglish, string otherFrench)
    {
        await Api.CreateWritingSystem(new() { Id = Guid.NewGuid(), Type = WritingSystemType.Vernacular, WsId = "fr", Name = "French", Abbreviation = "fr", Font = "Arial" });
        await Api.UpdateEntry(Target.Id, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm["fr"], "cible"));
        await Api.UpdateEntry(Source.Id, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm["fr"], "but"));
        await Reload();

        await Merge(result =>
        {
            result.LexemeForm["en"] = english;
            result.LexemeForm["fr"] = french;
        });

        var handle = FwDataApi.GetWritingSystemHandle("fr", WritingSystemType.Vernacular);
        var allomorph = Lex(Target).AlternateFormsOS.Should().ContainSingle().Subject;
        (allomorph.Form.VernacularDefaultWritingSystem.Text, allomorph.Form.get_String(handle).Text).Should().Be((otherEnglish, otherFrench));
        (FormOf(Lex(Target)), Lex(Target).LexemeFormOA.Form.get_String(handle).Text).Should().Be((english, french));
    }

    /// <summary>
    /// An allomorph of the entry that goes can be spelled like the headword that stays in the first writing system only.
    /// The headword gets the texts that were chosen for it, so what the allomorph has beyond them has to stay somewhere.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("cible")]
    [InlineData("but")]
    public async Task AnAllomorphSpelledLikeTheHeadword_KeepsItsOtherSpelling(string? headwordInFrench)
    {
        await Api.CreateWritingSystem(new() { Id = Guid.NewGuid(), Type = WritingSystemType.Vernacular, WsId = "fr", Name = "French", Abbreviation = "fr", Font = "Arial" });
        var french = FwDataApi.GetWritingSystemHandle("fr", WritingSystemType.Vernacular);
        if (headwordInFrench is not null)
        {
            await Api.UpdateEntry(Target.Id, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm["fr"], headwordInFrench));
            await Reload();
        }
        FwDataApi.Do(() =>
        {
            var allomorph = Create<IMoStemAllomorphFactory>().Create();
            Lex(Source).AlternateFormsOS.Add(allomorph);
            allomorph.Form.SetVernacularDefaultWritingSystem("target");
            allomorph.Form.set_String(french, TsStringUtils.MakeString("cible", french));
            allomorph.MorphTypeRA = Lex(Target).LexemeFormOA.MorphTypeRA;
        });

        await Merge();

        var target = Lex(Target);
        IMoForm[] forms = [target.LexemeFormOA, .. target.AlternateFormsOS];
        forms.Select(f => f.Form.get_String(french).Text).Should().Contain("cible");
        FormOf(target).Should().Be("target");
        target.LexemeFormOA.Form.get_String(french).Text.Should().Be(headwordInFrench);
        // Only one that says nothing else is the headword again
        forms.Count(f => f.Form.VernacularDefaultWritingSystem.Text == "target").Should().Be(headwordInFrench == "cible" ? 1 : 2);
    }

    /// <summary>It can have text in another language only. FLEx fills that form then, and a replay of a real project showed that we made another one</summary>
    [Fact]
    public async Task ATargetWithoutAHeadword_KeepsItsFormObject()
    {
        var form = Lex(Target).LexemeFormOA;
        FwDataApi.Do(() => form.Form.SetVernacularDefaultWritingSystem(""));

        await Merge(result => result.LexemeForm["en"] = "source");

        Lex(Target).LexemeFormOA.Should().Be(form);
        FormOf(Lex(Target)).Should().Be("source");
        Lex(Target).AlternateFormsOS.Should().BeEmpty();
    }

    /// <summary>MergeObject throws when the entry that goes has such a field</summary>
    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    [InlineData(true, true, false)]
    public async Task ACustomFieldWithSeveralParagraphs_IsKept(bool sourceHasIt, bool targetHasIt, bool sameForm)
    {
        var fields = new[] { "LexEntry", "LexSense", "MoForm" }.ToDictionary(name => name, name =>
            Create<IFwMetaDataCacheManaged>().AddCustomField(name, "Long text", CellarPropertyType.OwningAtomic, StTextTags.kClassId));
        // The same form or allomorph, so that these are merged too
        if (sameForm) await Api.UpdateEntry(Source.Id, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm["en"], "target"));
        else FwDataApi.Do(() =>
        {
            var allomorph = Create<IMoStemAllomorphFactory>().Create();
            Lex(Target).AlternateFormsOS.Add(allomorph);
            allomorph.Form.SetVernacularDefaultWritingSystem("source");
            allomorph.MorphTypeRA = Lex(Source).LexemeFormOA.MorphTypeRA;
        });
        IMoForm FormThatStays() => sameForm ? Lex(Target).LexemeFormOA : Lex(Target).AlternateFormsOS.Single();
        FwDataApi.Do(() =>
        {
            foreach (var (entry, name) in new[] { (sourceHasIt ? Source : null, "source"), (targetHasIt ? Target : null, "target") })
            {
                if (entry is null) continue;
                AddText(Lex(entry), fields["LexEntry"], name);
                AddText(Lex(entry.Senses[0]), fields["LexSense"], name);
                AddText(entry == Source ? Lex(entry).LexemeFormOA : FormThatStays(), fields["MoForm"], name);
            }
        });

        await Merge(null, (Source.Senses[0], Target.Senses[0]));

        string[] expected = [.. targetHasIt ? ["target 1", "target 2"] : Array.Empty<string>(), .. sourceHasIt ? ["source 1", "source 2"] : Array.Empty<string>()];
        Paragraphs(Lex(Target), fields["LexEntry"]).Should().Equal(expected);
        Paragraphs(Lex(Target.Senses[0]), fields["LexSense"]).Should().Equal(expected);
        Paragraphs(FormThatStays(), fields["MoForm"]).Should().Equal(expected);

        void AddText(ICmObject owner, int field, string name)
        {
            var text = (IStText)Cache.ServiceLocator.GetObject(Cache.DomainDataByFlid.MakeNewObject(StTextTags.kClassId, owner.Hvo, field, -2));
            foreach (var i in new[] { 1, 2 }) text.AddNewTextPara(null).Contents = TsStringUtils.MakeString($"{name} {i}", Cache.DefaultAnalWs);
        }

        IEnumerable<string> Paragraphs(ICmObject owner, int field) =>
            ((IStText)Cache.ServiceLocator.GetObject(Cache.DomainDataByFlid.get_ObjectProp(owner.Hvo, field))).ParagraphsOS.OfType<IStTxtPara>().Select(p => p.Contents.Text);
    }

    /// <summary>MergeObject leaves out dates and formatted single lines</summary>
    [Theory]
    [InlineData(CellarPropertyType.String)]
    [InlineData(CellarPropertyType.MultiUnicode)]
    [InlineData(CellarPropertyType.MultiString)]
    [InlineData(CellarPropertyType.Integer)]
    [InlineData(CellarPropertyType.GenDate)]
    [InlineData(CellarPropertyType.ReferenceAtomic)]
    [InlineData(CellarPropertyType.ReferenceCollection)]
    public async Task ACustomField_IsKept(CellarPropertyType type)
    {
        var fields = new[] { "LexEntry", "LexSense", "MoForm" }.ToDictionary(name => name, name =>
            Create<IFwMetaDataCacheManaged>().AddCustomField(name, "Custom " + type, type, type is CellarPropertyType.ReferenceAtomic or CellarPropertyType.ReferenceCollection ? CmPossibilityTags.kClassId : 0));
        var data = Create<ISilDataAccessManaged>();
        var item = Cache.LangProject.LexDbOA.VariantEntryTypesOA.PossibilitiesOS[0];
        await Api.UpdateEntry(Source.Id, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm["en"], "target"));
        var ws = Cache.DefaultAnalWs;
        FwDataApi.Do(() =>
        {
            Set(Lex(Source), fields["LexEntry"]);
            Set(Lex(Source.Senses[0]), fields["LexSense"]);
            Set(Lex(Source).LexemeFormOA, fields["MoForm"]);
        });

        await Merge(null, (Source.Senses[0], Target.Senses[0]));

        IsSet(Lex(Target), fields["LexEntry"]).Should().BeTrue();
        IsSet(Lex(Target.Senses[0]), fields["LexSense"]).Should().BeTrue();
        IsSet(Lex(Target).LexemeFormOA, fields["MoForm"]).Should().BeTrue();

        void Set(ICmObject o, int field)
        {
            switch (type)
            {
                case CellarPropertyType.String: data.SetString(o.Hvo, field, TsStringUtils.MakeString("text", ws)); break;
                case CellarPropertyType.MultiUnicode or CellarPropertyType.MultiString: data.SetMultiStringAlt(o.Hvo, field, ws, TsStringUtils.MakeString("text", ws)); break;
                case CellarPropertyType.Integer: data.SetInt(o.Hvo, field, 7); break;
                case CellarPropertyType.GenDate: data.SetGenDate(o.Hvo, field, new GenDate(GenDate.PrecisionType.Exact, 1, 2, 2003, true)); break;
                case CellarPropertyType.ReferenceAtomic: data.SetObjProp(o.Hvo, field, item.Hvo); break;
                default: data.Replace(o.Hvo, field, 0, 0, [item.Hvo], 1); break;
            }
        }

        bool IsSet(ICmObject o, int field) => type switch
        {
            CellarPropertyType.String => data.get_StringProp(o.Hvo, field).Text == "text",
            CellarPropertyType.MultiUnicode or CellarPropertyType.MultiString => data.get_MultiStringAlt(o.Hvo, field, ws).Text == "text",
            CellarPropertyType.Integer => data.get_IntProp(o.Hvo, field) == 7,
            CellarPropertyType.GenDate => data.get_GenDateProp(o.Hvo, field).Year == 2003,
            CellarPropertyType.ReferenceAtomic => data.get_ObjectProp(o.Hvo, field) == item.Hvo,
            _ => data.VecProp(o.Hvo, field).Contains(item.Hvo),
        };
    }

    /// <summary>FieldWorks joins them. What the user changed in the result wins, as for the other texts. If the user saw them all, nothing else is added</summary>
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task ACustomText_CanBeChosen(bool sawAll, bool knowsSource)
    {
        FwDataApi.ReadCustomFieldValues = true;
        var metaData = Create<IFwMetaDataCacheManaged>();
        foreach (var name in new[] { "chosen", "joined" }) metaData.AddCustomField("LexEntry", name, CellarPropertyType.String, 0);
        metaData.AddCustomField("LexSense", "chosen", CellarPropertyType.String, 0);
        Guid Field(string @class, string name) => CustomFieldDefinition.MakeId(@class, CustomFieldType.SingleText, name);
        var (chosen, joined, ofSense) = (Field(CustomFieldClass.Entry, "chosen"), Field(CustomFieldClass.Entry, "joined"), Field(CustomFieldClass.Sense, "chosen"));
        foreach (var (entry, text) in new[] { (Source, "one"), (Target, "two") })
        {
            var value = new RichString(text, "en");
            await Api.SetCustomFieldTexts<Entry>(entry.Id, entry.Id, [new(chosen, "en", value), new(joined, "en", value)]);
            await Api.SetCustomFieldTexts<Sense>(entry.Id, entry.Senses[0].Id, [new(ofSense, "en", value)]);
        }
        await Reload();

        var result = Target.Copy();
        result.CustomFields!.Texts[chosen]["en"] = new RichString("three", "en");
        result.Senses[0].CustomFields!.Texts.Remove(ofSense);
        // Then the user didn't see its texts, whatever the caller says
        if (!knowsSource) Source.CustomFields = null;
        var merged = await Api.MergeEntries(Source, Target, result, new Dictionary<Guid, Guid> { [Source.Senses[0].Id] = Target.Senses[0].Id }, sawAll);

        merged.CustomFields!.Texts.ToDictionary(t => t.Key, t => t.Value["en"].GetPlainText()).Should()
            .Equal(new Dictionary<Guid, string> { [chosen] = "three", [joined] = sawAll && knowsSource ? "two" : "two one" });
        merged.Senses[0].CustomFields!.Texts.Should().BeEmpty();
    }

    [Fact]
    public async Task ACustomLineInBoth_IsJoinedOnce()
    {
        var field = Create<IFwMetaDataCacheManaged>().AddCustomField("LexEntry", "Custom line", CellarPropertyType.MultiString, 0);
        var data = Cache.DomainDataByFlid;
        FwDataApi.Do(() =>
        {
            foreach (var (entry, text) in new[] { (Source, "source"), (Target, "target") })
                data.SetMultiStringAlt(Lex(entry).Hvo, field, Cache.DefaultAnalWs, TsStringUtils.MakeString(text, Cache.DefaultAnalWs));
        });

        await Merge();

        data.get_MultiStringAlt(Lex(Target).Hvo, field, Cache.DefaultAnalWs).Text.Should().Be("target source");
    }

    public enum Related { TheTwo, SourceAndOther, BothAndOther }

    public static IEnumerable<object[]> Relations() =>
        from type in Enum.GetValues<LexRefTypeTags.MappingTypes>() from related in Enum.GetValues<Related>() select new object[] { type, related };

    /// <summary>Relations between the two, or that both have, are what a merge makes strange</summary>
    [Theory]
    [MemberData(nameof(Relations))]
    public async Task Relations_StayWithTheOtherWord(LexRefTypeTags.MappingTypes mapping, Related related)
    {
        var other = await CreateEntry("other", Sense("o1"));
        ILexReference relation = null!;
        FwDataApi.Do(() =>
        {
            Cache.LangProject.LexDbOA.ReferencesOA ??= Create<ICmPossibilityListFactory>().Create();
            var type = Create<ILexRefTypeFactory>().Create();
            Cache.LangProject.LexDbOA.ReferencesOA.PossibilitiesOS.Add(type);
            type.MappingType = (int)mapping;
            relation = Create<ILexReferenceFactory>().Create();
            type.MembersOC.Add(relation);
            Entry[] entries = related switch { Related.TheTwo => [Target, Source], Related.SourceAndOther => [Source, other], _ => [Source, Target, other] };
            var ofEntries = mapping.ToString().StartsWith("kmtEntry") && !mapping.ToString().Contains("OrSense");
            foreach (var entry in entries) relation.TargetsRS.Add(ofEntries ? Lex(entry) : Lex(entry.Senses[0]));
        });

        await Merge(null, (Source.Senses[0], Target.Senses[0]));

        if (related == Related.TheTwo) return;
        relation.IsValidObject.Should().BeTrue();
        // In a relation of all three, liblcm leaves the remaining one twice, as it does in FLEx
        relation.TargetsRS.Select(t => ((t as ILexEntry) ?? ((ILexSense)t).Entry).Guid).Distinct().Should().BeEquivalentTo([Target.Id, other.Id]);
    }

    /// <summary>LibLCM puts the remaining sense in the place of the other, so a reversal entry of both would name it twice, also after the merge is undone</summary>
    [Fact]
    public async Task AReversalEntryOfBothSenses_NamesTheRemainingOneOnce()
    {
        var other = Lex((await CreateEntry("other", Sense("o1"))).Senses[0]);
        var (source, target) = (Lex(Source.Senses[0]), Lex(Target.Senses[0]));
        IReversalIndexEntry NewReversalEntry(params ILexSense[] senses)
        {
            var index = Create<IReversalIndexRepository>().FindOrCreateIndexForWs(Cache.DefaultAnalWs);
            var entry = Create<IReversalIndexEntryFactory>().Create();
            index.EntriesOC.Add(entry);
            foreach (var sense in senses) entry.SensesRS.Add(sense);
            return entry;
        }
        IReversalIndexEntry sourceFirst = null!, targetFirst = null!, onlySource = null!;
        FwDataApi.Do(() =>
        {
            sourceFirst = NewReversalEntry(source, other, target);
            targetFirst = NewReversalEntry(target, other, source);
            onlySource = NewReversalEntry(other, source);
        });

        await Merge(null, (Source.Senses[0], Target.Senses[0]));

        sourceFirst.SensesRS.Should().Equal(other, target);
        targetFirst.SensesRS.Should().Equal(target, other);
        onlySource.SensesRS.Should().Equal(other, target);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AComplexFormOfBoth_HasTheRemainingOneOnce(bool ofSenses)
    {
        var complexForm = await CreateEntry("complex form", Sense("c1"));
        var third = await CreateEntry("third", Sense("t1"));
        ILexEntryRef sourceFirst = null!, targetFirst = null!;
        ICmObject source = ofSenses ? Lex(Source.Senses[0]) : Lex(Source), target = ofSenses ? Lex(Target.Senses[0]) : Lex(Target);
        ILexEntryRef NewRef(params ICmObject[] components)
        {
            var entryRef = Create<ILexEntryRefFactory>().Create();
            Lex(complexForm).EntryRefsOS.Add(entryRef);
            entryRef.RefType = LexEntryRefTags.krtComplexForm;
            foreach (var component in components) entryRef.ComponentLexemesRS.Add(component);
            entryRef.PrimaryLexemesRS.Clear();
            entryRef.PrimaryLexemesRS.Add(source);
            entryRef.ShowComplexFormsInRS.Clear();
            entryRef.ShowComplexFormsInRS.Add(target);
            entryRef.ShowComplexFormsInRS.Add(source);
            return entryRef;
        }
        FwDataApi.Do(() =>
        {
            sourceFirst = NewRef(source, Lex(third), target);
            targetFirst = NewRef(target, Lex(third), source);
        });

        await Merge(null, (Source.Senses[0], Target.Senses[0]));

        sourceFirst.ComponentLexemesRS.Should().Equal(Lex(third), target);
        targetFirst.ComponentLexemesRS.Should().Equal(target, Lex(third));
        foreach (var entryRef in new[] { sourceFirst, targetFirst })
        {
            entryRef.PrimaryLexemesRS.Should().Equal(target);
            entryRef.ShowComplexFormsInRS.Should().Equal(target);
        }
    }

    /// <summary>The form of the other word becomes an allomorph, and the word then seems to have the morph type of that</summary>
    [Fact]
    public async Task AFormWithoutAMorphType_GetsTheChosenOne()
    {
        FwDataApi.Do(() => Lex(Target).LexemeFormOA.MorphTypeRA = null);
        await Reload();

        await Merge(result => result.MorphType = MorphTypeKind.Stem);

        Lex(Target).LexemeFormOA.MorphTypeRA.Guid.Should().Be(MoMorphTypeTags.kguidMorphStem);
    }

    private ILexEntryRef NewComplexFormRef(Entry complexForm, string comment, ILexEntryType type, params Entry[] components)
    {
        var entryRef = Create<ILexEntryRefFactory>().Create();
        Lex(complexForm).EntryRefsOS.Add(entryRef);
        entryRef.RefType = LexEntryRefTags.krtComplexForm;
        entryRef.ComplexEntryTypesRS.Add(type);
        entryRef.Summary.set_String(Cache.DefaultAnalWs, comment);
        foreach (var component in components) entryRef.ComponentLexemesRS.Add(Lex(component));
        return entryRef;
    }

    private (ILexEntryType One, ILexEntryType Two) NewComplexFormTypes()
    {
        var types = Cache.LangProject.LexDbOA.ComplexEntryTypesOA.PossibilitiesOS;
        var (one, two) = (Create<ILexEntryTypeFactory>().Create(Guid.NewGuid()), Create<ILexEntryTypeFactory>().Create(Guid.NewGuid()));
        types.Add(one);
        types.Add(two);
        return (one, two);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AComponentOfBoth_IsThereOnce(bool sourceHasAnother)
    {
        var both = await CreateEntry("both");
        var another = await CreateEntry("another");
        ILexEntryType one = null!, two = null!;
        FwDataApi.Do(() =>
        {
            (one, two) = NewComplexFormTypes();
            NewComplexFormRef(Source, "source", one, sourceHasAnother ? [both, another] : [both]);
            NewComplexFormRef(Target, "target", two, both);
        });

        await Merge();

        var refs = Lex(Target).ComplexFormEntryRefs.ToArray();
        refs.SelectMany(r => r.ComponentLexemesRS).Should().Equal(sourceHasAnother ? [Lex(both), Lex(another)] : [Lex(both)]);
        refs.SelectMany(r => r.ComplexEntryTypesRS).Should().Equal(two, one);
        refs.Select(r => r.Summary.AnalysisDefaultWritingSystem.Text).Should().Equal(sourceHasAnother ? ["target", "source"] : ["target; source"]);
    }

    /// <summary>FLEx shows the complex form as a subentry of its primary components, and refers to it from those it is shown in</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AComponentInTwoRefs_IsStillShownAsInBoth(bool componentOfBoth)
    {
        var other = await CreateEntry("other");
        ILexEntryRef kept = null!;
        FwDataApi.Do(() =>
        {
            var (one, two) = NewComplexFormTypes();
            kept = componentOfBoth ? NewComplexFormRef(Target, "same", two, other) : NewComplexFormRef(other, "same", two, Target);
            kept.PrimaryLexemesRS.Clear();
            kept.ShowComplexFormsInRS.Clear();
            var gone = componentOfBoth ? NewComplexFormRef(Source, "same", one, other) : NewComplexFormRef(other, "same", one, Source);
            Set(gone.PrimaryLexemesRS, gone.ComponentLexemesRS[0]);
            Set(gone.ShowComplexFormsInRS, gone.ComponentLexemesRS[0]);
        });

        await Merge();

        var component = componentOfBoth ? Lex(other) : Lex(Target);
        kept.ComponentLexemesRS.Should().Equal(component);
        kept.PrimaryLexemesRS.Should().Equal(component);
        kept.ShowComplexFormsInRS.Should().Equal(component);
        kept.Summary.AnalysisDefaultWritingSystem.Text.Should().Be("same");

        static void Set(ILcmReferenceSequence<ICmObject> list, ICmObject item)
        {
            list.Clear();
            list.Add(item);
        }
    }

    [Fact]
    public async Task AComplexFormOfBothInTwoRefs_HasTheRemainingOneOnce()
    {
        var complexForm = await CreateEntry("complex form");
        ILexEntryType one = null!, two = null!;
        FwDataApi.Do(() =>
        {
            (one, two) = NewComplexFormTypes();
            NewComplexFormRef(complexForm, "source", one, Source);
            NewComplexFormRef(complexForm, "target", two, Target);
        });

        await Merge();

        var entryRef = Lex(complexForm).ComplexFormEntryRefs.Should().ContainSingle().Subject;
        entryRef.ComponentLexemesRS.Should().Equal(Lex(Target));
        entryRef.ComplexEntryTypesRS.Should().Equal(two, one);
        entryRef.Summary.AnalysisDefaultWritingSystem.Text.Should().Be("target; source");
    }

    /// <summary>
    /// MergeObject refuses this kind of field, after the texts were moved. Taking that back leaves an empty mark for the text that the target had got,
    /// and with it liblcm can't delete the target
    /// </summary>
    [Fact]
    public async Task ARefusedMerge_LeavesBothAsTheyWere()
    {
        var metaData = Create<IFwMetaDataCacheManaged>();
        var longText = metaData.AddCustomField("LexEntry", "Long text", CellarPropertyType.OwningAtomic, StTextTags.kClassId);
        var refused = metaData.AddCustomField("LexEntry", "Refused", CellarPropertyType.OwningAtomic, LexPronunciationTags.kClassId);
        var data = Cache.DomainDataByFlid;
        FwDataApi.Do(() =>
        {
            var text = (IStText)Cache.ServiceLocator.GetObject(data.MakeNewObject(StTextTags.kClassId, Lex(Source).Hvo, longText, -2));
            text.AddNewTextPara(null).Contents = TsStringUtils.MakeString("source", Cache.DefaultAnalWs);
            data.MakeNewObject(LexPronunciationTags.kClassId, Lex(Source).Hvo, refused, -2);
        });

        await FluentActions.Awaiting(() => Merge()).Should().ThrowAsync<Exception>();

        (await Api.GetEntry(Source.Id)).Should().BeEquivalentTo(Source);
        (await Api.GetEntry(Target.Id)).Should().BeEquivalentTo(Target);
        ((IStText)Cache.ServiceLocator.GetObject(data.get_ObjectProp(Lex(Source).Hvo, longText))).ParagraphsOS.Should().ContainSingle();
        await Api.DeleteEntry(Target.Id);
        await Api.DeleteEntry(Source.Id);
    }

    [Fact]
    public async Task ASenseCanBecomePartOfItsOwnSubsense()
    {
        FwDataApi.Do(() => Lex(Target.Senses[0]).SensesOS.Add(Lex(Target.Senses[1])));

        await Merge(null, (Target.Senses[0], Target.Senses[1]));

        Lex(Target).SensesOS.Select(s => s.Guid).Should().Equal(Target.Senses[1].Id, Source.Senses[0].Id, Source.Senses[1].Id);
        Lex(Target.Senses[1]).SensesOS.Should().BeEmpty();
        Lex(Target.Senses[1]).ExamplesOS.Should().HaveCount(2);
    }

    /// <summary>FieldWorks can hold two links of a variant in one, and they share its types</summary>
    [Fact]
    public async Task TypesOfARepeatedVariant_DontGoToAnotherLinkOfTheSameRef()
    {
        var (variant, other) = (await CreateEntry("variant"), await CreateEntry("other"));
        FwDataApi.AddVariantRef(variant.Id, [LexEntryTypeTags.kguidLexTypSpellingVar], Target.Id, other.Id);
        FwDataApi.AddVariantRef(variant.Id, [LexEntryTypeTags.kguidLexTypDialectalVar], Source.Id);
        await Reload();

        await Merge();

        var links = (await Api.GetEntry(variant.Id))!.VariantOf;
        links.Single(v => v.MainEntryId == Target.Id).Types.Should().HaveCount(2);
        links.Single(v => v.MainEntryId == other.Id).Types.Should().ContainSingle().Which.Id.Should().Be(LexEntryTypeTags.kguidLexTypSpellingVar);
    }

    /// <summary>Texts point to a form, a sense and its grammatical info</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LinksFromTexts_GoAlong(bool otherClassOfForm)
    {
        await Api.UpdateEntry(Source.Id, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm["en"], "target"));
        IWfiMorphBundle bundle = null!;
        FwDataApi.Do(() =>
        {
            if (otherClassOfForm)
            {
                var suffix = Create<IMoAffixAllomorphFactory>().Create();
                Lex(Source).LexemeFormOA = suffix;
                suffix.Form.SetVernacularDefaultWritingSystem("target");
                suffix.MorphTypeRA = Create<IMoMorphTypeRepository>().GetObject(MoMorphTypeTags.kguidMorphSuffix);
            }
            var word = Create<IWfiWordformFactory>().Create(TsStringUtils.MakeString("target", Cache.DefaultVernWs));
            var analysis = Create<IWfiAnalysisFactory>().Create();
            word.AnalysesOC.Add(analysis);
            bundle = Create<IWfiMorphBundleFactory>().Create();
            analysis.MorphBundlesOS.Add(bundle);
            bundle.MorphRA = Lex(Source).LexemeFormOA;
            bundle.SenseRA = Lex(Source.Senses[1]);
            bundle.MsaRA = Lex(Source.Senses[1]).MorphoSyntaxAnalysisRA;
        });

        await FwDataApi.MergeEntries(Source, Target, Target, new Dictionary<Guid, Guid> { [Source.Senses[1].Id] = Target.Senses[0].Id });

        bundle.SenseRA.Should().Be(Lex(Target.Senses[0]));
        bundle.MsaRA.Should().NotBeNull().And.Be(Lex(Target.Senses[0]).MorphoSyntaxAnalysisRA);
        bundle.MorphRA.Should().NotBeNull();
        bundle.MorphRA!.Owner.Should().Be(Lex(Target));
    }

    public enum FormInText { OfAVariant, Allomorph }

    /// <summary>liblcm clears words with the form of another entry when a sense moves, which this isn't</summary>
    [Theory]
    [InlineData(FormInText.OfAVariant, false)]
    [InlineData(FormInText.OfAVariant, true)]
    [InlineData(FormInText.Allomorph, false)]
    [InlineData(FormInText.Allomorph, true)]
    public async Task WordsOfTextsWithAnotherForm_KeepIt(FormInText kind, bool combine)
    {
        var variant = await CreateEntry("went");
        await Api.CreateVariant(new() { VariantEntryId = variant.Id, MainEntryId = Source.Id });
        IMoForm form = null!;
        IWfiMorphBundle bundle = null!;
        FwDataApi.Do(() =>
        {
            if (kind == FormInText.OfAVariant) form = Lex(variant).LexemeFormOA;
            else
            {
                Lex(Source).AlternateFormsOS.Add(form = Create<IMoStemAllomorphFactory>().Create());
                form.Form.SetVernacularDefaultWritingSystem("allomorph");
            }
            bundle = CreateBundle(Lex(Source.Senses[1]).MorphoSyntaxAnalysisRA);
            bundle.MorphRA = form;
            bundle.SenseRA = Lex(Source.Senses[1]);
        });

        await Merge(null, combine ? [(Source.Senses[1], Target.Senses[0])] : []);

        var sense = Lex(combine ? Target.Senses[0] : Source.Senses[1]);
        bundle.MorphRA.Should().Be(form);
        form.Owner.Should().Be(kind == FormInText.OfAVariant ? Lex(variant) : Lex(Target));
        bundle.SenseRA.Should().Be(sense);
        bundle.MsaRA.Should().NotBeNull().And.Be(sense.MorphoSyntaxAnalysisRA);
        bundle.MsaRA!.Owner.Should().Be(Lex(Target));
        Allomorphs(Lex(Target)).Should().BeEquivalentTo(kind == FormInText.OfAVariant ? ["source"] : ["source", "allomorph"]);
    }

    public enum StillNeededBy { ASense, ARule, Nothing }

    /// <summary>Projects have senses with the grammatical info of another entry. What MiniLcm doesn't know of it has to come along too</summary>
    [Theory]
    [InlineData(StillNeededBy.ASense, false, false)]
    [InlineData(StillNeededBy.ASense, false, true)]
    [InlineData(StillNeededBy.ASense, true, false)]
    [InlineData(StillNeededBy.ASense, true, true)]
    [InlineData(StillNeededBy.ARule, false, false)]
    [InlineData(StillNeededBy.ARule, false, true)]
    [InlineData(StillNeededBy.ARule, true, false)]
    [InlineData(StillNeededBy.ARule, true, true)]
    [InlineData(StillNeededBy.Nothing, false, false)]
    [InlineData(StillNeededBy.Nothing, false, true)]
    [InlineData(StillNeededBy.Nothing, true, false)]
    [InlineData(StillNeededBy.Nothing, true, true)]
    public async Task GrammaticalInfoOfAnotherEntry_ComesAlongWithAllOfIt(StillNeededBy neededBy, bool isAffix, bool ofTheSource)
    {
        var other = await CreateEntry("other", Sense("o1"));
        var users = (ofTheSource ? Source : Target).Senses;
        IMoStratum stratum = null!;
        ICmPossibility exception = null!;
        IMoInflAffixSlot[] slots = [];
        IMoMorphSynAnalysis info = null!;
        IWfiMorphBundle wordWithoutSense = null!;
        FwDataApi.Do(() =>
        {
            var morphology = Cache.LangProject.MorphologicalDataOA;
            morphology.StrataOS.Add(stratum = Create<IMoStratumFactory>().Create());
            morphology.ProdRestrictOA ??= Create<ICmPossibilityListFactory>().Create();
            morphology.ProdRestrictOA.PossibilitiesOS.Add(exception = Create<ICmPossibilityFactory>().Create());
            var partOfSpeech = Create<IPartOfSpeechFactory>().Create();
            Cache.LangProject.PartsOfSpeechOA.PossibilitiesOS.Add(partOfSpeech);
            slots = [Create<IMoInflAffixSlotFactory>().Create(), Create<IMoInflAffixSlotFactory>().Create()];
            foreach (var slot in slots) partOfSpeech.AffixSlotsOC.Add(slot);
            if (isAffix)
            {
                var affixInfo = Create<IMoInflAffMsaFactory>().Create();
                Lex(other).MorphoSyntaxAnalysesOC.Add(info = affixInfo);
                affixInfo.PartOfSpeechRA = partOfSpeech;
                foreach (var slot in slots) affixInfo.SlotsRC.Add(slot);
                affixInfo.FromProdRestrictRC.Add(exception);
            }
            else
            {
                var stemInfo = Create<IMoStemMsaFactory>().Create();
                Lex(other).MorphoSyntaxAnalysesOC.Add(info = stemInfo);
                stemInfo.PartOfSpeechRA = partOfSpeech;
                stemInfo.StratumRA = stratum;
                stemInfo.ProdRestrictRC.Add(exception);
            }
            foreach (var sense in users) Lex(sense).MorphoSyntaxAnalysisRA = info;
            if (neededBy == StillNeededBy.ASense) Lex(other.Senses[0]).MorphoSyntaxAnalysisRA = info;
            if (neededBy == StillNeededBy.ARule)
            {
                var rule = Create<IMoMorphAdhocProhibFactory>().Create();
                morphology.AdhocCoProhibitionsOC.Add(rule);
                rule.FirstMorphemeRA = info;
            }
            wordWithoutSense = CreateBundle(info);
        });

        await Merge();

        var target = Lex(Target);
        var result = Lex(users[0]).MorphoSyntaxAnalysisRA;
        result.Owner.Should().Be(target);
        Lex(users[1]).MorphoSyntaxAnalysisRA.Should().Be(result);
        if (isAffix)
        {
            ((IMoInflAffMsa)result).SlotsRC.Should().BeEquivalentTo(slots);
            ((IMoInflAffMsa)result).FromProdRestrictRC.Should().Equal(exception);
        }
        else
        {
            ((IMoStemMsa)result).StratumRA.Should().Be(stratum);
            ((IMoStemMsa)result).ProdRestrictRC.Should().Equal(exception);
        }
        wordWithoutSense.MsaRA.Should().Be(neededBy == StillNeededBy.Nothing ? result : info);
        Lex(other).MorphoSyntaxAnalysesOC.Contains(info).Should().Be(neededBy != StillNeededBy.Nothing);
        Lex(other).MorphoSyntaxAnalysesOC.Should().OnlyContain(m => m.IsValidObject);
        if (neededBy == StillNeededBy.ASense) Lex(other.Senses[0]).MorphoSyntaxAnalysisRA.Should().Be(info);
    }

    private IWfiMorphBundle CreateBundle(IMoMorphSynAnalysis grammaticalInfo)
    {
        var word = Create<IWfiWordformFactory>().Create();
        var analysis = Create<IWfiAnalysisFactory>().Create();
        word.AnalysesOC.Add(analysis);
        var bundle = Create<IWfiMorphBundleFactory>().Create();
        analysis.MorphBundlesOS.Add(bundle);
        bundle.MsaRA = grammaticalInfo;
        return bundle;
    }

    /// <summary>
    /// LibLCM joins grammatical info that differs only in its stratum, also when both belong to the entry that stays.
    /// Which of the two it deletes depends on their random ids, so this has several pairs.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LinksFromTextsWithoutASense_KeepTheirGrammaticalInfo(bool bothInTheTarget)
    {
        const int pairs = 8;
        var senses = new List<Sense>();
        for (var i = 0; i < pairs; i++)
        {
            senses.Add(await Api.CreateSense(Target.Id, Sense($"kept {i}")));
            senses.Add(await Api.CreateSense(bothInTheTarget ? Target.Id : Source.Id, Sense($"other {i}")));
        }
        var bundles = new List<(IWfiMorphBundle Bundle, Sense Sense)>();
        FwDataApi.Do(() =>
        {
            var stratum = Create<IMoStratumFactory>().Create();
            Cache.LangProject.MorphologicalDataOA.StrataOS.Add(stratum);
            foreach (var pair in senses.Chunk(2))
            {
                var partOfSpeech = Create<IPartOfSpeechFactory>().Create();
                Cache.LangProject.PartsOfSpeechOA.PossibilitiesOS.Add(partOfSpeech);
                foreach (var sense in pair)
                {
                    var info = Create<IMoStemMsaFactory>().Create();
                    Lex(sense).Entry.MorphoSyntaxAnalysesOC.Add(info);
                    info.PartOfSpeechRA = partOfSpeech;
                    if (sense == pair[0]) info.StratumRA = stratum;
                    Lex(sense).MorphoSyntaxAnalysisRA = info;
                    var word = Create<IWfiWordformFactory>().Create();
                    var analysis = Create<IWfiAnalysisFactory>().Create();
                    word.AnalysesOC.Add(analysis);
                    var bundle = Create<IWfiMorphBundleFactory>().Create();
                    analysis.MorphBundlesOS.Add(bundle);
                    bundle.MsaRA = info;
                    bundles.Add((bundle, sense));
                }
            }
        });

        await Merge();

        bundles.Should().AllSatisfy(b => b.Bundle.MsaRA.Should().NotBeNull().And.Be(Lex(b.Sense).MorphoSyntaxAnalysisRA));
    }

    public enum NamedInfo { OfNoSense, OfASenseToo, OfAnotherSense }

    /// <summary>LibLCM deletes repeated info once no sense uses it. When no sense did, only the first word that names it is taken along</summary>
    [Theory]
    [InlineData(NamedInfo.OfNoSense, false)]
    [InlineData(NamedInfo.OfNoSense, true)]
    [InlineData(NamedInfo.OfASenseToo, false)]
    [InlineData(NamedInfo.OfASenseToo, true)]
    [InlineData(NamedInfo.OfAnotherSense, false)]
    [InlineData(NamedInfo.OfAnotherSense, true)]
    public async Task AllWordsKeepTheirGrammaticalInfo_WhenRepeatedInfoIsJoined(NamedInfo kind, bool isAffix)
    {
        const int entries = 2, pairs = 4, words = 3;
        var bundles = new List<(IWfiMorphBundle Bundle, ILexSense? Sense, IPartOfSpeech PartOfSpeech, bool HasException)>();
        ICmPossibility exception = null!;
        FwDataApi.Do(() =>
        {
            var morphology = Cache.LangProject.MorphologicalDataOA;
            morphology.ProdRestrictOA ??= Create<ICmPossibilityListFactory>().Create();
            morphology.ProdRestrictOA.PossibilitiesOS.Add(exception = Create<ICmPossibilityFactory>().Create());
            for (var pair = 0; pair < pairs; pair++)
            {
                var partOfSpeech = Create<IPartOfSpeechFactory>().Create();
                Cache.LangProject.PartsOfSpeechOA.PossibilitiesOS.Add(partOfSpeech);
                var slot = Create<IMoInflAffixSlotFactory>().Create();
                partOfSpeech.AffixSlotsOC.Add(slot);
                // The last pair differs, so both have to stay
                for (var i = 0; i < entries; i++)
                {
                    var entry = Lex(i == 0 ? Target : Source);
                    var hasException = pair == pairs - 1 && i == 0;
                    var info = AddInfo(entry, partOfSpeech, slot, hasException ? exception : null);
                    if (kind == NamedInfo.OfASenseToo)
                    {
                        var sense = Create<ILexSenseFactory>().Create();
                        entry.SensesOS.Add(sense);
                        sense.MorphoSyntaxAnalysisRA = info;
                    }
                    for (var word = 0; word < words; word++)
                    {
                        var bundle = CreateBundle(info);
                        if (kind == NamedInfo.OfAnotherSense) bundle.SenseRA = entry.SensesOS[0];
                        bundles.Add((bundle, bundle.SenseRA, partOfSpeech, hasException));
                    }
                }
            }
        });

        await Merge();

        bundles.Should().AllSatisfy(b =>
        {
            b.Bundle.MsaRA.Should().NotBeNull();
            b.Bundle.MsaRA!.Owner.Should().Be(Lex(Target));
            b.Bundle.MsaRA.GetPartOfSpeech().Should().Be(b.PartOfSpeech);
            b.Bundle.SenseRA.Should().Be(b.Sense);
            var exceptions = isAffix ? ((IMoInflAffMsa)b.Bundle.MsaRA).FromProdRestrictRC : ((IMoStemMsa)b.Bundle.MsaRA).ProdRestrictRC;
            exceptions.Should().Equal(b.HasException ? [exception] : []);
        });
        bundles.Select(b => b.Bundle.MsaRA).Distinct().Should().HaveCount(pairs + 1);

        IMoMorphSynAnalysis AddInfo(ILexEntry entry, IPartOfSpeech partOfSpeech, IMoInflAffixSlot slot, ICmPossibility? exceptionFeature)
        {
            if (isAffix)
            {
                var affix = Create<IMoInflAffMsaFactory>().Create();
                entry.MorphoSyntaxAnalysesOC.Add(affix);
                affix.PartOfSpeechRA = partOfSpeech;
                affix.SlotsRC.Add(slot);
                if (exceptionFeature is not null) affix.FromProdRestrictRC.Add(exceptionFeature);
                return affix;
            }
            var stem = Create<IMoStemMsaFactory>().Create();
            entry.MorphoSyntaxAnalysesOC.Add(stem);
            stem.PartOfSpeechRA = partOfSpeech;
            if (exceptionFeature is not null) stem.ProdRestrictRC.Add(exceptionFeature);
            return stem;
        }
    }

    /// <summary>The two meanings are one now, so a word that names only the grammatical info of either has that of the one that stays</summary>
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public async Task CombiningMeanings_KeepsTheGrammaticalInfoOfWordsWithoutASense(bool withinOneEntry, bool different, bool chooseThatOfTheOther)
    {
        var into = await Api.CreateSense(Target.Id, Sense("into", Noun));
        var from = await Api.CreateSense(withinOneEntry ? Target.Id : Source.Id, Sense("from", different ? Verb : Noun));
        var other = await Api.CreateSense(Target.Id, Sense("other", Verb));
        await Reload();
        var words = new List<IWfiMorphBundle>();
        var wordOfOther = null as IWfiMorphBundle;
        FwDataApi.Do(() =>
        {
            // Exception features tell their info apart from that of the other senses
            var exceptions = Cache.LangProject.MorphologicalDataOA.ProdRestrictOA ??= Create<ICmPossibilityListFactory>().Create();
            var ofOther = Create<ICmPossibilityFactory>().Create();
            var ofBoth = Create<ICmPossibilityFactory>().Create();
            exceptions.PossibilitiesOS.Add(ofOther);
            exceptions.PossibilitiesOS.Add(ofBoth);
            foreach (var sense in new[] { into, from, other })
            {
                var info = Create<IMoStemMsaFactory>().Create();
                Lex(sense).Entry.MorphoSyntaxAnalysesOC.Add(info);
                info.PartOfSpeechRA = Lex(sense).MorphoSyntaxAnalysisRA.GetPartOfSpeech();
                info.ProdRestrictRC.Add(sense == other ? ofOther : ofBoth);
                Lex(sense).MorphoSyntaxAnalysisRA = info;
                if (sense == other) wordOfOther = CreateBundle(info);
                else words.AddRange([CreateBundle(info), CreateBundle(info)]);
            }
        });
        await Reload();
        var chosen = Target.Senses.Single(s => s.Id == into.Id).Copy();
        if (chooseThatOfTheOther) (chosen.PartOfSpeech, chosen.PartOfSpeechId) = (Verb, Verb.Id);

        if (withinOneEntry) await FwDataApi.CombineSenses(from.Id, into.Id, chosen);
        else await Merge(result => result.Senses[result.Senses.FindIndex(s => s.Id == into.Id)] = chosen, (from, into));

        var kept = Lex(into).MorphoSyntaxAnalysisRA;
        kept.GetPartOfSpeechId().Should().Be(chooseThatOfTheOther ? Verb.Id : Noun.Id);
        words.Should().AllSatisfy(w => w.MsaRA.Should().Be(kept));
        wordOfOther!.MsaRA.Should().Be(Lex(other).MorphoSyntaxAnalysisRA);
    }

    /// <summary>A known limit, as in FieldWorks itself. The merge page says so</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CombiningMeanings_KeepsOneStatusAndTypeAndInflectionClass(bool bothHaveOne)
    {
        var into = await Api.CreateSense(Target.Id, Sense("into", bothHaveOne ? Noun : null));
        var from = await Api.CreateSense(Source.Id, Sense("from", Noun));
        ICmObject[] before = [];
        FwDataApi.Do(() =>
        {
            foreach (var sense in bothHaveOne ? new[] { from, into } : [from])
            {
                var info = (IMoStemMsa)Lex(sense).MorphoSyntaxAnalysisRA;
                var inflectionClass = Create<IMoInflClassFactory>().Create();
                info.PartOfSpeechRA.InflectionClassesOC.Add(inflectionClass);
                info.InflectionClassRA = inflectionClass;
                Lex(sense).StatusRA = NewItem(Cache.LangProject.StatusOA ??= Create<ICmPossibilityListFactory>().Create());
                Lex(sense).SenseTypeRA = NewItem(Cache.LangProject.LexDbOA.SenseTypesOA ??= Create<ICmPossibilityListFactory>().Create());
                before = NotShown(sense);
            }
        });
        await Reload();

        // As the merge page fills a gap
        await Merge(result => result.Senses.Single(s => s.Id == into.Id).PartOfSpeechId = Noun.Id, (from, into));

        NotShown(into).Should().Equal(before);

        ICmObject[] NotShown(Sense sense) => [Lex(sense).StatusRA, Lex(sense).SenseTypeRA, ((IMoStemMsa)Lex(sense).MorphoSyntaxAnalysisRA).InflectionClassRA];
        ICmPossibility NewItem(ICmPossibilityList list)
        {
            var item = Create<ICmPossibilityFactory>().Create();
            list.PossibilitiesOS.Add(item);
            return item;
        }
    }

    [Fact]
    public async Task CombiningMeanings_LeavesGrammaticalInfoThatAnotherSenseHas()
    {
        var into = await Api.CreateSense(Target.Id, Sense("into", Noun));
        var from = await Api.CreateSense(Target.Id, Sense("from", Verb));
        var other = await Api.CreateSense(Target.Id, Sense("other", Verb));
        IWfiMorphBundle word = null!;
        FwDataApi.Do(() =>
        {
            Lex(from).MorphoSyntaxAnalysisRA = Lex(other).MorphoSyntaxAnalysisRA;
            word = CreateBundle(Lex(other).MorphoSyntaxAnalysisRA);
        });

        await FwDataApi.CombineSenses(from.Id, into.Id, into);

        word.MsaRA.Should().Be(Lex(other).MorphoSyntaxAnalysisRA);
        word.MsaRA.GetPartOfSpeechId().Should().Be(Verb.Id);
    }

    [Fact]
    public async Task HomographNumbers_AreRightAfterTheHeadwordIsSwapped()
    {
        var (before, after) = (await CreateEntry("target"), await CreateEntry("source"));

        await Merge(result => result.LexemeForm["en"] = "source");

        Lex(before).HomographNumber.Should().Be(0);
        new[] { Lex(Target).HomographNumber, Lex(after).HomographNumber }.Should().BeEquivalentTo([1, 2]);
    }

    [Fact]
    public async Task Undo_IsntSupported()
    {
        await Merge();
        await FluentActions.Awaiting(() => Api.UndoMergeEntries(Source.Id)).Should().ThrowAsync<NotSupportedException>();
    }
}
